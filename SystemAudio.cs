using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace AudioCombiner;

/// Вихід, який ми заглушили. Лежить у налаштуваннях, щоб повернути звук навіть після аварійного закриття
public sealed class MutedOutput
{
    public string DeviceId { get; set; } = "";
    public bool WasMuted { get; set; }
}

/// <summary>
/// Джерело «Звук комп'ютера» без віртуального кабелю: бере вихід, на який не ретранслюємо,
/// робить його основним і глушить. Loopback віддає сигнал і з заглушеного виходу.
/// Усі публічні методи викликаються з UI-потоку.
/// </summary>
public sealed class SystemAudio(MMDeviceEnumerator enumerator, AppSettings settings)
{
    volatile MMDevice? held;

    public string? HeldName { get; private set; }

    /// У пристроїв без апаратної гучності вона вже «вшита» в перехоплений сигнал — множник її прибирає
    public float Gain { get; private set; } = 1;

    /// <summary>
    /// Повертає вихід, з якого слід перехоплювати звук, або null, якщо вільного виходу немає.
    /// Можна викликати повторно: якщо нічого не змінилося, нічого й не робить.
    /// </summary>
    public string? Acquire(IReadOnlyCollection<string> targets)
    {
        string? current = DefaultId();
        if (targets.Count == 0)
        {
            // Слухати ніде: хай звук грає як звичайно
            Release();
            return current;
        }

        // Поки тримаємо вихід, а Windows лише перемкнулась на щойно під'єднану гарнітуру, лишаємось на ньому.
        // Якщо ж користувач сам вибрав інший вільний вихід — переходимо на нього.
        var candidates = new[] { current, held?.ID }
            .Concat(enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
                .OrderByDescending(d => IsCable(d.FriendlyName)).Select(d => d.ID))
            .OfType<string>().Distinct().Where(id => !targets.Contains(id));

        foreach (var id in candidates)
        {
            if (id == held?.ID && id == current) return id;
            try
            {
                var dev = id == held?.ID ? held : enumerator.GetDevice(id);
                if (dev.State != DeviceState.Active) continue;
                using (var ac = dev.AudioClient)
                    if (ac.MixFormat.Channels < 2) continue; // моно-вихід зіпсував би стерео

                if (held == null || current == id) settings.OriginalDefaultId = current;
                if (held != dev)
                {
                    RestoreMuted(except: held?.ID); // раптом цей вихід ще заглушений з минулого разу
                    settings.MutedOutputs.Add(new MutedOutput { DeviceId = id, WasMuted = dev.AudioEndpointVolume.Mute });
                    dev.AudioEndpointVolume.OnVolumeNotification += _ => ThreadPool.QueueUserWorkItem(_ => KeepMuted(dev));
                }
                settings.Save(); // до змін, а не після: інакше збій лишив би вихід без звуку назавжди

                var previous = held;
                held = dev;
                HeldName = dev.FriendlyName;
                KeepMuted(dev);
                if (current != id) SetDefault(id);
                if (previous != null && previous != dev) Forget(previous);
                RestoreMuted(except: id);
                return id;
            }
            catch
            {
                Release(); // цей не вдався — повертаємо як було й пробуємо наступний
                current = DefaultId();
            }
        }
        Release();
        return null;
    }

    /// Повертає основний пристрій і звук такими, як були до Acquire
    public void Release()
    {
        var dev = held;
        held = null; // спершу, щоб KeepMuted не заглушив знову
        HeldName = null;
        Gain = 1;
        try
        {
            // Якщо користувач тим часом сам вибрав інший основний пристрій — не чіпаємо
            string? current = DefaultId(), original = settings.OriginalDefaultId;
            if (original != null && original != current && settings.MutedOutputs.Any(m => m.DeviceId == current) &&
                enumerator.GetDevice(original).State == DeviceState.Active)
                SetDefault(original);
        }
        catch { }
        settings.OriginalDefaultId = null;
        if (dev != null) Forget(dev);
        RestoreMuted(except: null); // після зміни основного, щоб динаміки не встигли заграти
    }

    /// Повертає звук виходам, які нам більше не потрібні. Від'єднані лишаються в списку до наступного разу
    public void RestoreMuted(string? except)
    {
        int restored = settings.MutedOutputs.RemoveAll(m =>
        {
            if (m.DeviceId == except) return false;
            try
            {
                var dev = enumerator.GetDevice(m.DeviceId);
                if (dev.State != DeviceState.Active) return false;
                dev.AudioEndpointVolume.Mute = m.WasMuted;
                Forget(dev);
                return true;
            }
            catch { return false; }
        });
        if (restored > 0) settings.Save();
    }

    static void Forget(MMDevice dev)
    {
        try { dev.AudioEndpointVolume.Dispose(); } catch { }
    }

    /// Клавіші гучності знімають «без звуку» — повертаємо, інакше динаміки заграють поверх навушників
    void KeepMuted(MMDevice dev)
    {
        try
        {
            if (held != dev) return;
            var v = dev.AudioEndpointVolume;
            Gain = v.HardwareSupport.HasFlag(EEndpointHardwareSupport.Volume) ? 1 : MathF.Pow(10, -v.MasterVolumeLevel / 20);
            // Віртуальний кабель і так беззвучний, а заглушений він не віддав би звук іншим програмам
            if (!v.Mute && !IsCable(dev.FriendlyName)) v.Mute = true;
        }
        catch { } // пристрій саме від'єднали
    }

    string? DefaultId()
    {
        try { return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID; }
        catch { return null; }
    }

    static bool IsCable(string name) => name.Contains("CABLE In", StringComparison.OrdinalIgnoreCase);

    static void SetDefault(string id)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        policy.SetDefaultEndpoint(id, Role.Console);
        policy.SetDefaultEndpoint(id, Role.Multimedia);
    }

    // Публічного способу змінити основний пристрій Windows не має; цим інтерфейсом користується сама панель «Звук»
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfigClient;

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, Role role);
    }
}
