using System.Windows;

namespace SenKeyManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (s, a) =>
        {
            Msg.Error("خطای غیرمنتظره: " + a.Exception.Message);
            a.Handled = true;
        };

        AppConfig.Load();
        ApplyTheme(AppConfig.Current.Theme);
        new MainWindow().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ClipboardHelper.ClearIfOurs();
        base.OnExit(e);
    }

    public static void ApplyTheme(string name)
    {
        if (name != "Light") name = "Dark";
        var dict = new ResourceDictionary { Source = new Uri($"Themes/{name}.xaml", UriKind.Relative) };
        Current.Resources.MergedDictionaries[0] = dict;
    }
}
