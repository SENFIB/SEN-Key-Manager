using System.Text.Json.Serialization;

namespace SenKeyManager.Models;

public enum AppTheme
{
    Dark,
    Light
}

/// <summary>تنظیمات برنامه. هیچ رمز یا اطلاعات حساسی اینجا ذخیره نمی‌شود.</summary>
public sealed class AppSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>پاک شدن خودکار کلیپ‌بورد بعد از کپی (ثانیه). صفر یعنی غیرفعال.</summary>
    public int ClipboardClearSeconds { get; set; } = 30;

    /// <summary>رمزها به‌صورت پیش‌فرض مخفی (●●●●) نمایش داده شوند.</summary>
    public bool MaskSecretsByDefault { get; set; } = true;

    /// <summary>مخفی شدن خودکار رمزهای نمایش‌داده‌شده (ثانیه). صفر یعنی غیرفعال.</summary>
    public int AutoHideSecretsSeconds { get; set; } = 60;

    /// <summary>یادآوری پشتیبان‌گیری بعد از این تعداد روز. صفر یعنی غیرفعال.</summary>
    public int BackupReminderDays { get; set; } = 30;

    public DateTime? LastBackupUtc { get; set; }
}
