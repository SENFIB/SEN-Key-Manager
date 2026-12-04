using System.Windows;
using System.Windows.Threading;
using SenKeyManager.Services;

namespace SenKeyManager;

public partial class App : Application
{
    private Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) AppLog.Error("Unhandled", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error("UnobservedTask", args.Exception);
            args.SetObserved();
        };

        try
        {
            // فقط یک نمونه از برنامه: جلوگیری از نوشتن هم‌زمان در فایل کلیدها
            _mutex = new Mutex(true, @"Local\SEN-Key-Manager-SingleInstance-7B1E", out var created);
            if (!created)
            {
                ShowFatal("برنامه‌ی SEN Key Manager از قبل در حال اجراست.");
                _mutex.Dispose();
                _mutex = null;
                Shutdown();
                return;
            }

            SettingsService.Load();
            ThemeService.Initialize();
            KeyRepository.Current.Load();

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            AppLog.Error("Startup", ex);
            ShowFatal("اجرای برنامه با خطا روبه‌رو شد:\n" + ex.Message);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { ClipboardService.ClearPendingNow(); } catch { /* ignore */ }
        try { _mutex?.ReleaseMutex(); } catch { /* ignore */ }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error("UI", e.Exception);
        ShowFatal("خطای پیش‌بینی‌نشده:\n" + e.Exception.Message);
        e.Handled = true;
    }

    private static void ShowFatal(string message)
    {
        MessageBox.Show(
            message, "SEN Key Manager",
            MessageBoxButton.OK, MessageBoxImage.Warning,
            MessageBoxResult.OK,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
    }
}
