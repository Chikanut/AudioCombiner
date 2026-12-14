using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using WinForms = System.Windows.Forms;

namespace AudioCombiner;

sealed class DeviceItem
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public bool IsLoopback { get; init; }
    public bool Missing { get; init; }

    /// Джерело без віртуального кабелю, див. SystemAudio
    public const string SystemId = "system";
    public bool IsSystem => Id == SystemId;

    public string Title => IsSystem ? Name : DeviceCard.SplitName(Name).Title;
    public string Kind => IsSystem ? L.T("Усе, що грає на ПК · без додаткових програм", "Everything playing on this PC · nothing to install") : (Missing ? L.T("Не підключено · ", "Not connected · ") : "") + (IsLoopback ? L.T("Перехоплення виходу", "Output capture") : L.T("Вхід", "Input")) + " · " + DeviceCard.SplitName(Name).Kind;
    public string Glyph => IsSystem ? "\uE977" : DeviceCard.DeviceGlyph(Name);
    public override string ToString() => Title; // назва для екранного диктора
}

public partial class MainWindow : Window
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValue = "AudioCombiner";

    static readonly TimeSpan VisibleTick = TimeSpan.FromMilliseconds(33), HiddenTick = TimeSpan.FromMilliseconds(500);

    readonly MMDeviceEnumerator enumerator = new();
    readonly DeviceWatcher watcher = new();
    readonly AudioEngine engine;
    readonly SystemAudio systemAudio;
    readonly AppSettings settings = AppSettings.Load();
    readonly List<DeviceCard> cards = new();

    readonly WinForms.NotifyIcon tray;
    readonly WinForms.ToolStripMenuItem trayToggle, trayUpdate;
    readonly System.Drawing.Icon iconIdle, iconActive;
    readonly DispatcherTimer uiTimer, deviceDebounce, updateTimer;
    readonly EventWaitHandle showSignal;
    readonly Stopwatch clock = Stopwatch.StartNew();

    bool reallyClose, loadingUi, settingsDirty, balloonShown, updateBusy, cablesDirty = true;
    UpdateInfo? update;
    TaskCompletionSource<bool>? dialogResult;
    float levelDisplay;
    double lastTick, lastMaintain;

    public MainWindow(bool startRelay)
    {
        InitializeComponent();
        engine = new AudioEngine(enumerator);
        systemAudio = new SystemAudio(enumerator, settings);
        systemAudio.Release(); // якщо минулого разу програма закрилась аварійно
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 20);

        iconIdle = LoadIcon("idle");
        iconActive = LoadIcon("app");
        Logo.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.MaxBy(f => f.PixelWidth);

        AutoRelay.IsChecked = settings.AutoStartRelay;
        Autostart.IsChecked = IsAutostartEnabled();
        Updates.IsChecked = settings.CheckUpdates;

        // --- Трей ---
        var menu = new WinForms.ContextMenuStrip();
        var trayOpen = menu.Items.Add("", null, (_, _) => ShowFromTray());
        trayToggle = new WinForms.ToolStripMenuItem("", null, (_, _) => ToggleRelay());
        menu.Items.Add(trayToggle);
        trayUpdate = new WinForms.ToolStripMenuItem("", null, (_, _) => _ = OnUpdateClicked()) { Visible = false };
        menu.Items.Add(trayUpdate);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        var trayExit = menu.Items.Add("", null, (_, _) => ExitApp());
        tray = new WinForms.NotifyIcon { Icon = iconIdle, Text = "Audio Combiner", Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) ShowFromTray(); };

        // --- Мова ---
        L.Instance.Language = settings.Language ?? L.SystemLanguage;
        (L.Instance.Language == "uk" ? LangUk : LangEn).IsChecked = true;
        void ApplyLanguage()
        {
            trayOpen.Text = L.T("Відкрити", "Open");
            trayExit.Text = L.T("Вийти", "Quit");
            SetUpdateText();
        }
        void SetLanguage(string language)
        {
            settings.Language = L.Instance.Language = language;
            settingsDirty = true;
            ApplyLanguage();
            RefreshDevices(); // назви й стани на картках складаються в коді
            UpdateRunningUi();
        }
        ApplyLanguage();
        LangUk.Checked += (_, _) => SetLanguage("uk");
        LangEn.Checked += (_, _) => SetLanguage("en");

        // --- Події ---
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();
        SettingsButton.Click += (_, _) => ShowSettings();
        SettingsClose.Click += (_, _) => HideOverlay();
        Scrim.MouseLeftButtonDown += (_, _) => HideOverlay();
        DialogYes.Click += (_, _) => HideOverlay(true);
        DialogNo.Click += (_, _) => HideOverlay();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && Overlay.IsVisible) { HideOverlay(); e.Handled = true; } };

        SourceBox.SelectionChanged += (_, _) => OnSourceChanged();
        RefreshButton.Click += (_, _) => { RefreshDevices(); PushTargets(); };
        SoundButton.Click += (_, _) => OpenShell("mmsys.cpl");
        HintLink.Click += (_, _) => OpenShell("mmsys.cpl");
        StartButton.Click += (_, _) => ToggleRelay();
        OnToggle(Metronome, on => engine.Metronome = on);
        OnToggle(AutoRelay, on => { settings.AutoStartRelay = on; settingsDirty = true; });
        OnToggle(Autostart, SetAutostart);
        OnToggle(Updates, on =>
        {
            settings.CheckUpdates = on;
            settingsDirty = true;
            if (on) _ = CheckForUpdates(manual: false);
        });
        UpdateButton.Click += (_, _) => _ = OnUpdateClicked();
        UpdateBarButton.Click += (_, _) => _ = OnUpdateClicked();

        // У спокої кабелі перемальовуються, лише коли щось зрушило
        List.ScrollChanged += (_, _) => cablesDirty = true;
        Cards.SizeChanged += (_, _) => cablesDirty = true;

        uiTimer = new DispatcherTimer { Interval = HiddenTick };
        uiTimer.Tick += (_, _) => OnUiTick();
        IsVisibleChanged += (_, _) => uiTimer.Interval = IsVisible ? VisibleTick : HiddenTick;

        deviceDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        deviceDebounce.Tick += (_, _) =>
        {
            deviceDebounce.Stop();
            RefreshDevices();
            systemAudio.RestoreMuted(except: engine.Running ? engine.SourceId : null);
            SyncSystemAudio(recheck: true);
            PushTargets();
        };
        watcher.Changed += () => Dispatcher.BeginInvoke(() => { deviceDebounce.Stop(); deviceDebounce.Start(); });
        watcher.DefaultChanged += () => Dispatcher.BeginInvoke(() =>
        {
            SyncSystemAudio(recheck: true); // Windows сама перемикається на щойно під'єднану гарнітуру
            UpdateHint(SourceBox.SelectedItem as DeviceItem);
        });
        try { enumerator.RegisterEndpointNotificationCallback(watcher); } catch { }

        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSignalName);
        new Thread(() =>
        {
            while (showSignal.WaitOne())
            {
                if (reallyClose) return;
                Dispatcher.BeginInvoke(ShowFromTray);
            }
        }) { IsBackground = true }.Start();

        // Перша перевірка — за кілька секунд після запуску, далі раз на 6 годин
        updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        updateTimer.Tick += (_, _) =>
        {
            updateTimer.Interval = TimeSpan.FromHours(6);
            if (settings.CheckUpdates) _ = CheckForUpdates(manual: false);
        };

        RefreshDevices();
        uiTimer.Start();
        updateTimer.Start();
        UpdateRunningUi();

        if ((startRelay || settings.AutoStartRelay) && SourceBox.SelectedItem is DeviceItem)
            StartRelay();
    }

    /// Не Click: екранний диктор перемикає тумблер, не «клацаючи» його
    static void OnToggle(ToggleButton button, Action<bool> changed)
    {
        button.Checked += (_, _) => changed(true);
        button.Unchecked += (_, _) => changed(false);
    }

    // ---------- Пристрої ----------

    void RefreshDevices()
    {
        loadingUi = true;
        try
        {
            // FriendlyName щоразу йде в системне сховище властивостей (~25 мс), тому читаємо його один раз
            List<DeviceItem> Devices(DataFlow flow) => enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
                .Select(d => new DeviceItem { Id = d.ID, Name = d.FriendlyName, IsLoopback = flow == DataFlow.Render }).ToList();
            var renders = Devices(DataFlow.Render);

            // VB-Cable — одразу після вбудованого варіанта
            var items = Devices(DataFlow.Capture).Concat(renders).OrderByDescending(i => !i.IsLoopback && IsCableOutput(i.Name)).ToList();
            items.Insert(0, new DeviceItem { Id = DeviceItem.SystemId, Name = L.T("Звук комп'ютера", "Computer sound"), IsLoopback = true });

            DeviceItem? selected;
            if (settings.SourceId != null)
            {
                selected = items.FirstOrDefault(i => i.Id == settings.SourceId && i.IsLoopback == settings.SourceIsLoopback);
                if (selected == null)
                {
                    selected = new DeviceItem { Id = settings.SourceId, Name = settings.SourceName, IsLoopback = settings.SourceIsLoopback, Missing = true };
                    items.Insert(0, selected);
                }
            }
            else
            {
                selected = items[0];
                RememberSource(selected);
            }

            SourceBox.ItemsSource = items;
            SourceBox.SelectedItem = selected;

            cards.Clear();
            Cards.Children.Clear();
            // Увімкнені — зверху, щоб не шукати свої навушники серед моніторів
            foreach (var d in renders.OrderByDescending(d => settings.GetTarget(d.Id, d.Name).Enabled))
            {
                var card = new DeviceCard(d.Id, d.Name, settings.GetTarget(d.Id, d.Name));
                if (card.Checked) card.Color = FreeColor(card);
                card.SettingsChanged += OnCardChanged;
                cards.Add(card);
                Cards.Children.Add(card);
                _ = WarnIfHandsFree(card);
            }
            if (cards.Count == 0)
                Cards.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = L.T("Немає активних пристроїв виводу. Підключіть навушники, і вони з'являться тут.", "No active output devices. Connect your headphones and they will show up here."),
                    Style = (Style)FindResource("Note"),
                });
        }
        finally
        {
            loadingUi = false;
        }
        UpdateAvailability();
    }

    /// Перший колір, якого ще немає на жодному іншому ввімкненому пристрої
    Color FreeColor(DeviceCard card)
    {
        var used = cards.Where(c => c != card && c.Checked).Select(c => c.Color).ToHashSet();
        return CableLayer.Palette.FirstOrDefault(c => !used.Contains(c), CableLayer.Palette[used.Count % CableLayer.Palette.Length]);
    }

    static bool IsCableOutput(string name) => name.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase);
    // «CABLE Input» і «CABLE In 16ch» — два входи того самого кабелю
    static bool IsCableInput(string name) => name.Contains("CABLE In", StringComparison.OrdinalIgnoreCase);

    /// Питати пристрій про частоту довго (сотні мс), тому робимо це у фоні, а попередження додаємо потім
    static async Task WarnIfHandsFree(DeviceCard card)
    {
        bool handsFree = card.DeviceName.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase) || await Task.Run(() =>
        {
            try
            {
                using var e = new MMDeviceEnumerator();
                using var d = e.GetDevice(card.DeviceId);
                using var ac = d.AudioClient;
                return ac.MixFormat.SampleRate <= 16000;
            }
            catch { return false; }
        });
        if (handsFree) card.SetWarning(L.T("Телефонна якість (Hands-Free) — краще вибрати стерео-пристрій цієї ж гарнітури", "Phone-call quality (Hands-Free) — pick this headset's stereo device instead"));
    }

    void UpdateAvailability()
    {
        var src = SourceBox.SelectedItem as DeviceItem;
        foreach (var c in cards)
        {
            string? reason = null;
            if (src != null && src.IsLoopback && c.DeviceId == src.Id)
                reason = L.T("Це джерело, звук тут і так грає", "This is the source, it already plays here");
            else if (src != null && !src.IsLoopback && IsCableOutput(src.Name) && IsCableInput(c.DeviceName))
                reason = L.T("Вхід віртуального кабелю, вийшла б петля", "Virtual cable input, this would cause a loop");
            c.SetBlocked(reason);
        }
        UpdateHint(src);
        UpdateStatuses();
    }

    /// Підказка з'являється лише тоді, коли є що зробити
    void UpdateHint(DeviceItem? src)
    {
        bool needed = src is { IsLoopback: false, Missing: false } && IsCableOutput(src.Name) && !DefaultIsCable();
        Hint.Visibility = needed ? Visibility.Visible : Visibility.Collapsed;
    }

    bool DefaultIsCable()
    {
        try { return IsCableInput(enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).FriendlyName); }
        catch { return true; } // не знаємо — не турбуємо
    }

    void RememberSource(DeviceItem src)
    {
        settings.SourceId = src.Id;
        settings.SourceName = src.Name;
        settings.SourceIsLoopback = src.IsLoopback;
        settingsDirty = true;
    }

    void OnSourceChanged()
    {
        if (loadingUi) return;
        if (SourceBox.SelectedItem is not DeviceItem src) return;
        RememberSource(src);
        UpdateAvailability();
        if (engine.Running) StartRelay(); // перезапуск з новим джерелом
    }

    void OnCardChanged(DeviceCard card)
    {
        var ts = settings.GetTarget(card.DeviceId, card.DeviceName);
        if (card.Checked && !ts.Enabled) card.Color = FreeColor(card);
        ts.Enabled = card.Checked;
        ts.DelayMs = card.DelayMs;
        ts.VolumePercent = card.VolumePercent;
        settingsDirty = true;
        PushTargets();
        UpdateStatuses();
    }

    void PushTargets()
    {
        SyncSystemAudio(); // до розсилки: увімкнули саме той вихід, з якого перехоплюємо, — беремо інший
        engine.SetTargets(cards
            .Where(c => c.Plugged)
            .Select(c => new TargetConfig { Id = c.DeviceId, Name = c.DeviceName, DelayMs = c.DelayMs, Volume = c.VolumePercent / 100f }));
    }

    // ---------- Старт / стоп ----------

    void ToggleRelay()
    {
        if (engine.Running) StopRelay();
        else StartRelay();
    }

    void StartRelay()
    {
        if (SourceBox.SelectedItem is not DeviceItem src)
        {
            ShowFromTray();
            SourceBox.Focus();
            SourceBox.IsDropDownOpen = true;
            return;
        }
        string? id = src.Id;
        if (src.IsSystem) id = AcquireSystemAudio();
        else systemAudio.Release();
        if (id == null) return;
        engine.Start(id, src.IsLoopback);
        engine.Metronome = Metronome.IsChecked == true;
        PushTargets();
        UpdateRunningUi();
    }

    void StopRelay()
    {
        engine.Stop();
        systemAudio.Release();
        UpdateRunningUi();
    }

    string? AcquireSystemAudio()
    {
        string? id = systemAudio.Acquire(cards.Where(c => c.Plugged).Select(c => c.DeviceId).ToList());
        if (id == null)
        {
            StopRelay();
            ShowFromTray();
            _ = Ask(L.T("Немає вільного виходу", "No spare output"),
                L.T("Щоб перехопити звук комп'ютера, потрібен ще один пристрій виводу, на якому ви не слухаєте: динаміки, монітор тощо.\n\n" +
                    "Вимкніть один із пристроїв у списку або виберіть інше джерело.",
                    "To capture the computer's sound, the app needs one more output you're not listening to: speakers, a monitor and so on.\n\n" +
                    "Turn off one of the devices in the list or pick another source."), L.T("Гаразд", "OK"));
        }
        return id;
    }

    /// Тримає «Звук комп'ютера» на вільному виході, коли змінюються цілі або основний пристрій Windows
    void SyncSystemAudio(bool recheck = false)
    {
        if (!engine.Running || SourceBox.SelectedItem is not DeviceItem { IsSystem: true }) return;
        // Повзунки смикають це десятки разів на секунду, тому без потреби Windows не питаємо
        if (!recheck && !cards.Any(c => c.Plugged && c.DeviceId == engine.SourceId) && systemAudio.HeldName != null && cards.Any(c => c.Plugged)) return;
        if (AcquireSystemAudio() is string id && id != engine.SourceId) engine.Start(id, true);
    }

    void UpdateRunningUi()
    {
        bool on = engine.Running;
        StartText.Text = on ? L.T("Стоп", "Stop") : L.T("Старт", "Start");
        StartGlyph.Text = on ? "" : "";
        StartButton.Style = (Style)FindResource(on ? "OutlineButton" : "SolidButton");
        trayToggle.Text = on ? L.T("Зупинити ретрансляцію", "Stop relaying") : L.T("Почати ретрансляцію", "Start relaying");
        tray.Icon = on ? iconActive : iconIdle;
        UpdateStatuses();
    }

    void OnUiTick()
    {
        double now = clock.Elapsed.TotalSeconds;
        engine.SourceGain = systemAudio.Gain;
        if (IsVisible)
        {
            levelDisplay = Math.Max(engine.TakePeak(), levelDisplay * 0.8f);
            float level = (float)Math.Clamp(Math.Sqrt(levelDisplay), 0, 1);
            bool moving = engine.Running || level > 0.02f;
            if (moving) Wave.Push(level);
            if (moving || cablesDirty) Cables.Update(cards, List, level, now - lastTick);
            cablesDirty = false;
            Beat.Opacity = Metronome.IsChecked == true && engine.Running ? Math.Max(0.35, 1 - now % 1 * 2) : 0.35;
        }
        lastTick = now;

        if (now - lastMaintain < 0.5) return;
        lastMaintain = now;

        engine.Maintain();
        UpdateStatuses();

        if (settingsDirty)
        {
            settingsDirty = false;
            settings.Save();
        }
    }

    void UpdateStatuses()
    {
        foreach (var c in cards) c.SetStatus(engine.GetTargetStatus(c.DeviceId));
        cablesDirty = true;

        int plugged = cards.Count(c => c.Plugged);
        CountText.Text = cards.Count == 0 ? "" : L.T($"{plugged} з {cards.Count}", $"{plugged} of {cards.Count}");

        bool system = SourceBox.SelectedItem is DeviceItem { IsSystem: true };
        string status;
        if (!engine.Running)
        {
            SourceStatus.Text = system
                ? L.T("Після «Старту» звук піде лише на ввімкнені пристрої", "After you press Start, sound goes only to the devices you turned on")
                : L.T("Тут буде видно сигнал, коли натиснете «Старт»", "The signal shows up here once you press Start");
            status = plugged == 0 ? L.T("Увімкніть пристрої, на яких має грати звук", "Turn on the devices that should play") : L.T("Готово до старту", "Ready to start");
        }
        else
        {
            SourceStatus.Text = engine.SourceActive
                ? systemAudio.HeldName is string name ? L.T($"Працює. «{DeviceCard.SplitName(name).Title}» тимчасово без звуку", $"Working. “{DeviceCard.SplitName(name).Title}” is muted for now") : L.T("Джерело працює", "The source is working")
                : L.T("Джерело: ", "Source: ") + (engine.SourceError ?? L.T("підключаю…", "connecting…"));
            status = engine.ConfiguredCount == 0
                ? L.T("Увімкніть хоча б один пристрій", "Turn on at least one device")
                : L.T($"Звук іде на {engine.ActiveCount} з {engine.ConfiguredCount} пристроїв", $"Playing on {engine.ActiveCount} of {engine.ConfiguredCount} devices");
        }
        StatusText.Text = status;
        string tip = "Audio Combiner — " + status;
        tray.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    // ---------- Налаштування й діалоги ----------

    void ShowSettings()
    {
        Dialog.Visibility = Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Visible;
        Overlay.Visibility = Visibility.Visible;
        if (SystemParameters.ClientAreaAnimation)
            SettingsShift.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(320, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        AutoRelay.Focus();
    }

    void HideOverlay(bool result = false)
    {
        Overlay.Visibility = Visibility.Collapsed;
        dialogResult?.TrySetResult(result);
        dialogResult = null;
    }

    Task<bool> Ask(string title, string text, string yes, string? no = null)
    {
        HideOverlay(); // попередній діалог, якщо був, вважаємо скасованим
        DialogTitle.Text = title;
        DialogText.Text = text;
        DialogYes.Content = yes;
        DialogNo.Content = no;
        DialogNo.Visibility = no == null ? Visibility.Collapsed : Visibility.Visible;
        SettingsPanel.Visibility = Visibility.Collapsed;
        Dialog.Visibility = Visibility.Visible;
        Overlay.Visibility = Visibility.Visible;
        DialogYes.Focus();
        dialogResult = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return dialogResult.Task;
    }

    // ---------- Оновлення ----------

    void SetUpdateText(string? progress = null)
    {
        VersionText.Text = L.T($"Версія {Updater.CurrentVersion.ToString(3)}", $"Version {Updater.CurrentVersion.ToString(3)}");
        UpdateButton.Content = progress ?? (update != null ? L.T($"Оновити до {update.Version.ToString(3)}", $"Update to {update.Version.ToString(3)}") : L.T("Перевірити оновлення", "Check for updates"));
        UpdateButton.IsEnabled = UpdateBarButton.IsEnabled = progress == null;
        UpdateBar.Visibility = update != null ? Visibility.Visible : Visibility.Collapsed;
        UpdateBarText.Text = progress ?? L.T($"Доступна версія {update?.Version.ToString(3)}", $"Version {update?.Version.ToString(3)} is available");
        trayUpdate.Text = update != null ? L.T($"Оновити до версії {update.Version.ToString(3)}", $"Update to version {update.Version.ToString(3)}") : "";
        trayUpdate.Visible = update != null;
    }

    async Task CheckForUpdates(bool manual)
    {
        if (updateBusy) return;
        updateBusy = true;
        if (manual) SetUpdateText(L.T("Перевіряю…", "Checking…"));
        try
        {
            var found = await Updater.CheckAsync();
            bool isNew = found != null && found.Version != update?.Version;
            update = found;
            SetUpdateText();
            if (manual && found == null)
                await Ask(L.T("Оновлень немає", "You're up to date"), L.T($"У вас остання версія, {Updater.CurrentVersion.ToString(3)}.", $"You have the latest version, {Updater.CurrentVersion.ToString(3)}."), L.T("Гаразд", "OK"));
            else if (!manual && isNew)
                tray.ShowBalloonTip(5000, "Audio Combiner", L.T($"Доступна версія {found!.Version.ToString(3)}. Натисніть «Оновити» у меню іконки або у вікні програми.", $"Version {found!.Version.ToString(3)} is available. Choose Update in the tray menu or in the app window."), WinForms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            SetUpdateText();
            if (manual) await Ask(L.T("Не вдалося перевірити оновлення", "Couldn't check for updates"), ex.Message, L.T("Гаразд", "OK"));
        }
        finally
        {
            updateBusy = false;
        }
    }

    async Task OnUpdateClicked()
    {
        if (updateBusy) return;
        if (update == null)
        {
            await CheckForUpdates(manual: true);
            if (update == null) return;
        }

        bool wasHidden = !IsVisible;
        ShowFromTray();

        var info = update;
        string notes = info.Notes.Trim();
        if (notes.Length > 1500) notes = notes[..1500] + "…";
        string text = (notes.Length > 0 ? notes + "\n\n" : "") +
                      (info.DownloadUrl != null
                          ? L.T("Програма завантажить оновлення й перезапуститься, а звук піде далі.", "The app will download the update and restart, then keep playing.")
                          : L.T("Файл оновлення треба завантажити зі сторінки релізу.", "The update has to be downloaded from the release page."));
        if (!await Ask(L.T($"Доступна версія {info.Version.ToString(3)}", $"Version {info.Version.ToString(3)} is available"), text, info.DownloadUrl != null ? L.T("Оновити", "Update") : L.T("Відкрити сторінку", "Open page"), L.T("Пізніше", "Later")))
            return;

        if (info.DownloadUrl == null)
        {
            OpenShell(info.PageUrl);
            return;
        }

        if (updateBusy) return;
        updateBusy = true;
        try
        {
            SetUpdateText(L.T("Завантажую…", "Downloading…"));
            await Updater.InstallAsync(info, new Progress<int>(p => { if (updateBusy) SetUpdateText(L.T($"Завантажую… {p}%", $"Downloading… {p}%")); }));
            Updater.Restart(hidden: wasHidden, relay: engine.Running);
            ExitApp();
        }
        catch (Exception ex)
        {
            updateBusy = false;
            SetUpdateText();
            if (await Ask(L.T("Не вдалося встановити оновлення", "Couldn't install the update"), ex.Message + "\n\n" + L.T("Можна завантажити його вручну зі сторінки релізу.", "You can download it manually from the release page."), L.T("Відкрити сторінку", "Open page"), L.T("Закрити", "Close")))
                OpenShell(info.PageUrl);
        }
    }

    // ---------- Трей, автозапуск, закриття ----------

    void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        // Розгорнуте вікно без рамки виходить за край екрана на товщину рамки
        Root.Margin = new Thickness(WindowState == WindowState.Maximized ? 8 : 0);
        if (WindowState == WindowState.Minimized) Hide();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!reallyClose)
        {
            e.Cancel = true;
            Hide();
            if (!balloonShown)
            {
                balloonShown = true;
                tray.ShowBalloonTip(3000, "Audio Combiner", L.T("Програма працює у треї. Вийти — через меню іконки.", "The app keeps running in the tray. Quit from the icon's menu."), WinForms.ToolTipIcon.Info);
            }
            return;
        }
        base.OnClosing(e);
    }

    public void ExitApp()
    {
        if (reallyClose) return;
        reallyClose = true;
        uiTimer.Stop();
        updateTimer.Stop();
        try { enumerator.UnregisterEndpointNotificationCallback(watcher); } catch { }
        engine.Dispose();
        systemAudio.Release();
        settings.Save();
        tray.Visible = false;
        tray.Dispose();
        showSignal.Set(); // розбудити й завершити потік очікування
        Application.Current.Shutdown();
    }

    static bool IsAutostartEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(RunValue) != null;
    }

    static void SetAutostart(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(RunValue, $"\"{Environment.ProcessPath}\" --tray");
        else k.DeleteValue(RunValue, false);
    }

    static void OpenShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    static System.Drawing.Icon LoadIcon(string name)
    {
        using var s = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/{name}.ico")).Stream;
        return new System.Drawing.Icon(s, WinForms.SystemInformation.SmallIconSize);
    }
}
