using System.Security.Cryptography;
using System.Text;

namespace SenKeyManager.Services;

/// <summary>
/// رمزگذاری با Windows DPAPI (فقط برای همین کاربر ویندوز روی همین کامپیوتر قابل باز شدن است)
/// و نوشتن اتمیک فایل‌ها تا در صورت قطع برق یا کرش، فایل خراب نشود.
/// </summary>
public static class SecureStorage
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SEN-Key-Manager::storage::v1");

    public static byte[] Protect(byte[] plain) =>
        ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);

    public static byte[] Unprotect(byte[] blob) =>
        ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);

    /// <summary>
    /// ابتدا در فایل .tmp می‌نویسد (محتوا از قبل رمزگذاری‌شده است) و بعد جایگزین می‌کند.
    /// اگر keepBackupCopy درست باشد، نسخه‌ی قبلی به‌صورت .bak نگه داشته می‌شود.
    /// </summary>
    public static void WriteAtomic(string path, byte[] data, bool keepBackupCopy)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, data);
        try
        {
            if (File.Exists(path))
            {
                if (keepBackupCopy) File.Replace(tmp, path, path + ".bak", true);
                else File.Move(tmp, path, true);
            }
            else
            {
                File.Move(tmp, path);
            }
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
            throw;
        }
    }
}
