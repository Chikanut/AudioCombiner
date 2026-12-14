using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace AudioCombiner;

/// Дві мови інтерфейсу. Переклад стоїть поруч з оригіналом, тож їх видно разом і нема окремих файлів ресурсів
public sealed class L : INotifyPropertyChanged
{
    public static L Instance { get; } = new();

    public static string SystemLanguage => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? "uk" : "en";

    string language = SystemLanguage;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language
    {
        get => language;
        set
        {
            language = value;
            PropertyChanged?.Invoke(this, new(nameof(Language)));
        }
    }

    public static string T(string uk, string en) => Instance.language == "uk" ? uk : en;
}

/// Переклад у XAML: {local:T Uk='…', En='…'}; сам оновлюється при зміні мови
public sealed class T : MarkupExtension, IValueConverter
{
    public string Uk { get; set; } = "";
    public string En { get; set; } = "";

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(L.Language)) { Source = L.Instance, Converter = this, Mode = BindingMode.OneWay }.ProvideValue(services);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => L.T(Uk, En);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
