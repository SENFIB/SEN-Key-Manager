using System.Security.Cryptography;
using System.Windows;

namespace SENKeyManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // حالت تست خودکار (فقط برای GitHub Actions) - بدون هیچ پنجره‌ای
        if (e.Args.Length >= 2 && e.Args[0] == "--selftest")
        {
            Environment.Exit(SelfTest.Run(e.Args[1]));
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, ex) =>
        {
            Dialogs.Error(null, "خطای غیرمنتظره: " + ex.Exception.Message);
            ex.Handled = true;
        };

        var settings = AppSettings.Load();
        ThemeManager.Apply(settings.Theme);

        var vault = new Vault();
        try
        {
            vault.PeekHeader();

            if (vault.LockEnabled)
            {
                while (true)
                {
                    var pwd = Dialogs.PromptPassword(null, "ورود به SEN Key Manager",
                        "رمز برنامه را وارد کنید:", false, 1);
                    if (pwd == null) { Shutdown(); return; }
                    try { vault.Open(pwd); break; }
                    catch (CryptographicException)
                    {
                        Dialogs.Error(null, "رمز اشتباه است.");
                    }
                }
            }
            else
            {
                vault.Open(null);
            }
        }
        catch (Exception ex)
        {
            Dialogs.Error(null,
                "امکان خواندن اطلاعات ذخیره‌شده وجود ندارد.\n\n" +
                "ممکن است فایل متعلق به کاربر دیگری از ویندوز باشد یا خراب شده باشد.\n" +
                "برای جلوگیری از آسیب، برنامه بسته می‌شود و هیچ چیزی بازنویسی نمی‌شود.\n" +
                "مسیر داده‌ها: " + AppPaths.Dir + "\n\n" + ex.Message);
            Shutdown();
            return;
        }

        var win = new MainWindow(vault, settings);
        MainWindow = win;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        win.Show();
    }
}
