using System.Windows;
using WinForms = System.Windows.Forms;

namespace AudioCombiner;

static class Program
{
    public const string ShowSignalName = "AudioCombiner_Show";

    [STAThread]
    static void Main(string[] args)
    {
        bool Has(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);

        using var mutex = new Mutex(true, "AudioCombiner_SingleInstance", out bool firstInstance);
        if (!firstInstance && Has("--updated"))
        {
            // Після оновлення стара версія ще завершується — чекаємо, поки вона відпустить м'ютекс
            try { firstInstance = mutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { firstInstance = true; }
        }
        if (!firstInstance)
        {
            // Програма вже працює (можливо, у треї) — просимо її показати вікно
            try { EventWaitHandle.OpenExisting(ShowSignalName).Set(); } catch { }
            return;
        }

        Updater.Cleanup();

        WinForms.Application.EnableVisualStyles(); // меню іконки в треї
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            MessageBox.Show(e.Exception.Message, L.T("Audio Combiner — помилка", "Audio Combiner — error"), MessageBoxButton.OK, MessageBoxImage.Error);
        };

        var window = new MainWindow(startRelay: Has("--relay"));
        app.SessionEnding += (_, _) => window.ExitApp();
        if (!Has("--tray")) window.Show();
        app.Run();
    }
}
