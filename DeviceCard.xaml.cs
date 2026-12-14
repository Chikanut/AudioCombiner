using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AudioCombiner;

/// Картка одного пристрою-цілі: тумблер, затримка, гучність, стан
public partial class DeviceCard : UserControl
{
    const double DetailsHeight = 92;

    readonly string kind;
    string? warning;
    string? blockReason;
    (string Brief, string? Details) status = ("", null);

    public string DeviceId { get; }
    public string DeviceName { get; }
    public bool Checked => Toggle.IsChecked == true;
    public bool Blocked => blockReason != null;
    public bool Plugged => Checked && !Blocked;
    public bool Active => status.Details != null;
    public int DelayMs => (int)Delay.Value;
    public int VolumePercent => (int)Volume.Value;

    /// Колір кабелю цього пристрою
    public Color Color
    {
        get => ((SolidColorBrush)FindResource("Accent")).Color;
        set => Resources["Accent"] = new SolidColorBrush(value);
    }

    public event Action<DeviceCard>? SettingsChanged;

    public DeviceCard(string id, string name, TargetSettings ts)
    {
        InitializeComponent();
        DeviceId = id;
        DeviceName = name;

        (Title.Text, kind) = SplitName(name);
        Glyph.Text = DeviceGlyph(name);
        ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(Toggle, name);

        Toggle.IsChecked = ts.Enabled;
        Delay.Value = Math.Clamp(ts.DelayMs, 0, 1000);
        Volume.Value = Math.Clamp(ts.VolumePercent, 0, 150);
        DelayText.Text = DelayMs.ToString();
        VolumeText.Text = $"{VolumePercent} %";

        // Не Click: екранний диктор перемикає тумблер, не «клацаючи» його
        RoutedEventHandler toggled = (_, _) => { Expand(animate: true); UpdateInfo(); SettingsChanged?.Invoke(this); };
        Toggle.Checked += toggled;
        Toggle.Unchecked += toggled;
        Delay.ValueChanged += (_, e) =>
        {
            if (e.NewValue != Math.Round(e.NewValue)) { Delay.Value = Math.Round(e.NewValue); return; }
            DelayText.Text = DelayMs.ToString();
            SettingsChanged?.Invoke(this);
        };
        Volume.ValueChanged += (_, e) =>
        {
            if (e.NewValue != Math.Round(e.NewValue)) { Volume.Value = Math.Round(e.NewValue); return; }
            VolumeText.Text = $"{VolumePercent} %";
            SettingsChanged?.Invoke(this);
        };
        Less.Click += (_, _) => Delay.Value -= 5;
        More.Click += (_, _) => Delay.Value += 5;
        DelayText.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        DelayText.LostKeyboardFocus += (_, _) => CommitDelay();
        DelayText.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) CommitDelay();
            else if (e.Key == Key.Up) Delay.Value += 5;
            else if (e.Key == Key.Down) Delay.Value -= 5;
        };

        Expand(animate: false);
        UpdateInfo();
    }

    void CommitDelay()
    {
        if (int.TryParse(DelayText.Text, out int ms)) Delay.Value = Math.Clamp(ms, 0, 1000);
        DelayText.Text = DelayMs.ToString();
    }

    public void SetBlocked(string? reason)
    {
        blockReason = reason;
        Toggle.IsEnabled = reason == null;
        Expand(animate: false);
        UpdateInfo();
    }

    public void SetWarning(string text)
    {
        warning = text;
        UpdateInfo();
    }

    public void SetStatus((string Brief, string? Details) s)
    {
        if (s == status) return;
        status = s;
        UpdateInfo();
    }

    void Expand(bool animate)
    {
        double to = Plugged ? DetailsHeight : 0;
        Details.IsEnabled = Plugged; // згорнуті повзунки не мають ловити Tab
        Details.BeginAnimation(HeightProperty, animate && SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(to, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }
            : null);
        if (!animate || !SystemParameters.ClientAreaAnimation) Details.Height = to;
    }

    void UpdateInfo()
    {
        Info.Text = blockReason ?? warning ?? (Plugged && status.Brief != "" ? $"{kind} · {status.Brief}" : kind);
        Info.Foreground = blockReason == null && warning != null ? (Brush)FindResource("Warn") : (Brush)FindResource("Muted");
        Info.ToolTip = warning ?? status.Details;
        Root.Opacity = Blocked ? 0.7 : 1;
    }

    /// «Headphones (JBL Tune 720BT)» → «JBL Tune 720BT» / «Headphones»;
    /// якщо в дужках лише назва звукової карти — навпаки
    public static (string Title, string Kind) SplitName(string name)
    {
        var m = Regex.Match(name, @"^(.+?) \((.+)\)$");
        if (!m.Success) return (name, L.T("Пристрій виводу", "Output device"));
        string outer = m.Groups[1].Value, inner = m.Groups[2].Value;
        return inner.Contains("Audio") ? (outer, inner) : (inner, outer);
    }

    public static string DeviceGlyph(string name)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (Has("CABLE")) return "";
        if (Has("Headphone", "Headset", "Earphone", "Навушник", "Гарнітур")) return "";
        if (Has("NVIDIA", "HDMI", "AMD High", "Intel(R) Display")) return "";
        if (Has("Microphone", "Мікрофон")) return "";
        return "";
    }
}
