using System.Globalization;
using System.Text.Json.Serialization;

namespace SenKeyManager.Models;

/// <summary>
/// یک کلید ذخیره‌شده. کل این رکورد (شامل رمزها و Keystore) فقط به‌صورت
/// رمزگذاری‌شده با DPAPI روی دیسک ذخیره می‌شود (در بخش ۲).
/// </summary>
public sealed class KeyRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>نام نمایشی پروژه (قابل تغییر)</summary>
    public string ProjectName { get; set; } = "";

    /// <summary>Alias کلید (بعد از ساخت قابل تغییر نیست)</summary>
    public string Alias { get; set; } = "";

    public string StorePassword { get; set; } = "";
    public string KeyPassword { get; set; } = "";

    /// <summary>محتوای دقیق فایل PKCS#12 (بدون هیچ تغییری)</summary>
    public byte[] KeystoreBytes { get; set; } = Array.Empty<byte>();

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ValidUntilUtc { get; set; }

    public string Subject { get; set; } = "";
    public string Sha256Fingerprint { get; set; } = "";
    public int KeySize { get; set; } = 2048;

    /// <summary>نام Workflow ها یا ریپازیتوری‌هایی که از این کلید استفاده می‌کنند (فقط یادداشت)</summary>
    public List<string> LinkedWorkflows { get; set; } = new();

    public string Notes { get; set; } = "";

    [JsonIgnore]
    public string CreatedPersianText => ToPersian(CreatedUtc.ToLocalTime());

    [JsonIgnore]
    public string ValidUntilPersianText => ToPersian(ValidUntilUtc.ToLocalTime());

    private static string ToPersian(DateTime d)
    {
        var pc = new PersianCalendar();
        return string.Create(CultureInfo.InvariantCulture,
            $"{pc.GetYear(d):0000}/{pc.GetMonth(d):00}/{pc.GetDayOfMonth(d):00}  {d:HH:mm}");
    }

    /// <summary>عمداً رمزها را چاپ نمی‌کند تا هیچ‌وقت وارد Log نشوند.</summary>
    public override string ToString() => $"KeyRecord[{Id}] {ProjectName} / {Alias}";
}
