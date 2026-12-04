namespace SenKeyManager.Services;

public static class AppPaths
{
    /// <summary>پوشه‌ی داده‌ها: %LOCALAPPDATA%\SEN-Key-Manager</summary>
    public static string DataDir { get; } = Initialize();

    public static string KeysFile => Path.Combine(DataDir, "keys.dat");
    public static string KeysBackupFile => Path.Combine(DataDir, "keys.dat.bak");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string LogFile => Path.Combine(DataDir, "app.log");

    private static string Initialize()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SEN-Key-Manager");
        Directory.CreateDirectory(dir);
        return dir;
    }
}
