using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SenKeyManager.Models;

namespace SenKeyManager.Services;

public sealed class BackupException : Exception
{
    public BackupException(string message) : base(message) { }
    public BackupException(string message, Exception inner) : base(message, inner) { }
}

public sealed class BackupContent
{
    public DateTime CreatedUtc { get; init; }
    public List<KeyRecord> Keys { get; init; } = new();
}

public static class BackupService
{
    public const string FileExtension = ".senbackup";
    public const int MinPasswordLength = 8;

    /// <summary>متن هشدار برای نمایش در صفحه‌ی پشتیبان‌گیری و قبل از حذف.</summary>
    public const string LostKeyWarning =
        "⚠ هشدار جدی: اگر کلید امضای اپلیکیشن را گم کنید، دیگر نمی‌توانید نسخه‌ی جدید همان اپلیکیشن را " +
        "با همان امضا منتشر یا آپدیت کنید و این مشکل قابل جبران نیست. " +
        "حتماً حداقل دو نسخه‌ی پشتیبان در دو مکان جداگانه (مثلاً فلش و یک حافظه‌ی امن دیگر) نگه دارید " +
        "و رمز پشتیبان را فراموش نکنید؛ رمز پشتیبان قابل بازیابی نیست.";

    private const string FormatName = "SEN-Key-Manager-Backup";
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("SENKBAK1"); // 8 بایت
    private const int SaltSize = 16;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int AesKeySize = 32;
    private const int Iterations = 600_000;
    private const int MinIterations = 100_000;
    private const int MaxIterations = 5_000_000;
    private const int HeaderSize = 8 + 4 + SaltSize + NonceSize;
    private const long MaxFileSize = 50L * 1024 * 1024;

    private sealed class BackupPayload
    {
        public string Format { get; set; } = FormatName;
        public int Version { get; set; } = 1;
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
        public List<KeyRecord> Keys { get; set; } = new();
    }

    public static void ValidateBackupPassword(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new BackupException($"رمز پشتیبان باید حداقل {MinPasswordLength} کاراکتر باشد.");
    }

    // ───────────────────────── ساخت پشتیبان ─────────────────────────

    public static byte[] CreateBackupBytes(IReadOnlyCollection<KeyRecord> records, string password)
    {
        ValidateBackupPassword(password);
        if (records.Count == 0)
            throw new BackupException("هیچ کلیدی برای پشتیبان‌گیری وجود ندارد.");

        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new BackupPayload { Keys = records.ToList(), CreatedUtc = DateTime.UtcNow });

        byte[]? key = null;
        try
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            key = DeriveKey(password, salt, Iterations);

            var header = new byte[HeaderSize];
            Buffer.BlockCopy(Magic, 0, header, 0, Magic.Length);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8, 4), Iterations);
            salt.CopyTo(header.AsSpan(12));
            nonce.CopyTo(header.AsSpan(12 + SaltSize));

            var output = new byte[HeaderSize + payload.Length + TagSize];
            header.CopyTo(output, 0);

            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(
                nonce,
                payload,
                output.AsSpan(HeaderSize, payload.Length),
                output.AsSpan(HeaderSize + payload.Length, TagSize),
                header);

            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
            if (key != null) CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// فایل پشتیبان را می‌نویسد و بلافاصله دوباره می‌خواند و رمزگشایی می‌کند
    /// تا از سالم بودن آن مطمئن شود.
    /// </summary>
    public static void WriteBackupFile(string path, IReadOnlyCollection<KeyRecord> records, string password)
    {
        var bytes = CreateBackupBytes(records, password);
        SecureStorage.WriteAtomic(path, bytes, keepBackupCopy: false);

        try
        {
            var check = ReadBackupBytes(File.ReadAllBytes(path), password);
            if (check.Keys.Count != records.Count)
                throw new BackupException("بررسی فایل پشتیبان ناموفق بود (تعداد کلیدها برابر نیست).");
        }
        catch (BackupException)
        {
            try { File.Delete(path); } catch { /* ignore */ }
            throw;
        }

        SettingsService.Current.LastBackupUtc = DateTime.UtcNow;
        SettingsService.Save();
        AppLog.Info($"Backup file created with {records.Count} key(s).");
    }

    // ───────────────────────── خواندن پشتیبان ─────────────────────────

    public static BackupContent ReadBackupFile(string path, string password)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) throw new BackupException("فایل پشتیبان پیدا نشد.");
        if (fi.Length > MaxFileSize) throw new BackupException("حجم فایل بیش از حد مجاز است.");
        return ReadBackupBytes(File.ReadAllBytes(path), password);
    }

    public static BackupContent ReadBackupBytes(byte[] data, string password)
    {
        if (data.Length < HeaderSize + TagSize + 2 || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new BackupException("این فایل، پشتیبان معتبر SEN Key Manager نیست.");

        var iterations = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8, 4));
        if (iterations < MinIterations || iterations > MaxIterations)
            throw new BackupException("پارامترهای فایل پشتیبان نامعتبر است.");

        var salt = data.AsSpan(12, SaltSize).ToArray();
        var nonce = data.AsSpan(12 + SaltSize, NonceSize).ToArray();
        var header = data.AsSpan(0, HeaderSize).ToArray();
        var cipherLength = data.Length - HeaderSize - TagSize;
        var plain = new byte[cipherLength];
        byte[]? key = null;

        try
        {
            key = DeriveKey(password ?? "", salt, iterations);

            try
            {
                using var aes = new AesGcm(key, TagSize);
                aes.Decrypt(
                    nonce,
                    data.AsSpan(HeaderSize, cipherLength),
                    data.AsSpan(HeaderSize + cipherLength, TagSize),
                    plain,
                    header);
            }
            catch (CryptographicException)
            {
                throw new BackupException("رمز پشتیبان اشتباه است یا فایل آسیب دیده است.");
            }

            BackupPayload? payload;
            try { payload = JsonSerializer.Deserialize<BackupPayload>(plain); }
            catch (JsonException ex) { throw new BackupException("محتوای فایل پشتیبان آسیب دیده است.", ex); }

            if (payload == null || payload.Format != FormatName)
                throw new BackupException("قالب فایل پشتیبان ناشناخته است.");
            if (payload.Version != 1)
                throw new BackupException("این پشتیبان با نسخه‌ی جدیدتری از برنامه ساخته شده است. برنامه را به‌روزرسانی کنید.");

            return new BackupContent { CreatedUtc = payload.CreatedUtc, Keys = payload.Keys ?? new() };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (key != null) CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>بازیابی کلیدهای فایل پشتیبان داخل مخزن (بدون جایگزینی کلیدهای موجود).</summary>
    public static ImportResult RestoreInto(KeyRepository repo, string path, string password)
    {
        var content = ReadBackupFile(path, password);
        return repo.Import(content.Keys);
    }

    // ───────────────────────── کمکی ─────────────────────────

    private static byte[] DeriveKey(string password, byte[] salt, int iterations)
    {
        var pw = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(pw, salt, iterations, HashAlgorithmName.SHA256, AesKeySize);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pw);
        }
    }
}
