using System.Text;

namespace SenKeyManager.Services;

/// <summary>
/// Log ساده و محلی. فقط رویدادها و نوع خطا ثبت می‌شود.
/// هیچ‌وقت رمز، کلید خصوصی یا محتوای Keystore وارد Log نمی‌شود.
/// </summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private const long MaxSize = 512 * 1024;

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string context, Exception ex) =>
        Write("ERROR", $"{context}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var path = AppPaths.LogFile;
                if (File.Exists(path) && new FileInfo(path).Length > MaxSize)
                    File.Move(path, path + ".old", true);

                File.AppendAllText(
                    path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // خطا در Log نباید برنامه را از کار بیندازد
        }
    }
}
