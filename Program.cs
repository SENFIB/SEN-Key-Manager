namespace SenKeyManager;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // حالت تست خودکار (فقط برای GitHub Actions)
        if (args.Length >= 2 && args[0] == "--selftest")
            return SelfTest.Run(args[1]);

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
