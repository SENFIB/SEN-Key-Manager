using System.Text.Json;
using SenKeyManager.Models;

namespace SenKeyManager.Services;

public static class SettingsService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static AppSettings Current { get; private set; } = new();

    /// <summary>بعد از هر ذخیره‌ی تنظیمات (مثلاً تغییر تم) اجرا می‌شود.</summary>
    public static event EventHandler? Changed;

    public static void Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var bytes = File.ReadAllBytes(AppPaths.SettingsFile);
                Current = JsonSerializer.Deserialize<AppSettings>(bytes, Options) ?? new AppSettings();
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Settings load", ex);
            Current = new AppSettings();
        }
        Normalize(Current);
    }

    public static bool Save()
    {
        try
        {
            Normalize(Current);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(Current, Options);
            SecureStorage.WriteAtomic(AppPaths.SettingsFile, bytes, keepBackupCopy: false);
            Changed?.Invoke(null, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("Settings save", ex);
            return false;
        }
    }

    private static void Normalize(AppSettings s)
    {
        s.ClipboardClearSeconds = s.ClipboardClearSeconds <= 0 ? 0 : Math.Clamp(s.ClipboardClearSeconds, 5, 600);
        s.AutoHideSecretsSeconds = s.AutoHideSecretsSeconds <= 0 ? 0 : Math.Clamp(s.AutoHideSecretsSeconds, 5, 600);
        s.BackupReminderDays = s.BackupReminderDays <= 0 ? 0 : Math.Clamp(s.BackupReminderDays, 1, 365);
    }
}
