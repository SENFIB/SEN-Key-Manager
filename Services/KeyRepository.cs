using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SenKeyManager.Models;

namespace SenKeyManager.Services;

public sealed class StorageException : Exception
{
    public StorageException(string message) : base(message) { }
    public StorageException(string message, Exception inner) : base(message, inner) { }
}

public sealed class ImportResult
{
    public int Added { get; set; }
    /// <summary>کلیدهایی که از قبل وجود داشتند و عمداً جایگزین نشدند.</summary>
    public List<string> Skipped { get; } = new();
    /// <summary>کلیدهای خراب یا نامعتبر داخل فایل پشتیبان.</summary>
    public List<string> Invalid { get; } = new();
}

/// <summary>
/// مخزن کلیدها. کل اطلاعات (کلیدها، رمزها و Keystore) در یک فایل با رمزگذاری DPAPI ذخیره می‌شود.
/// قوانین ایمنی:
///  - هیچ کلید موجودی هرگز بی‌صدا جایگزین نمی‌شود
///  - اگر فایل ذخیره‌شده قابل خواندن نباشد، برنامه در حالت فقط‌خواندنی می‌ماند
///    و فایل را با یک لیست خالی بازنویسی نمی‌کند
///  - هر ذخیره‌سازی بلافاصله دوباره خوانده و بررسی می‌شود
/// </summary>
public sealed class KeyRepository
{
    private const int MaxProjectNameLength = 100;
    private static readonly byte[] FileMagic = Encoding.ASCII.GetBytes("SENKM-DP1");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private sealed class StoreFile
    {
        public int Version { get; set; } = 1;
        public List<KeyRecord> Keys { get; set; } = new();
    }

    public static KeyRepository Current { get; } = new();

    private readonly List<KeyRecord> _items = new();

    public IReadOnlyList<KeyRecord> Items => _items;

    /// <summary>اگر پر باشد یعنی فایل کلیدها خوانده نشد و هیچ تغییری مجاز نیست.</summary>
    public string? LoadError { get; private set; }
    public bool IsReadOnly => LoadError != null;

    public event EventHandler? Changed;

    // ───────────────────────── بارگذاری ─────────────────────────

    public void Load()
    {
        _items.Clear();
        LoadError = null;

        var candidates = new[] { AppPaths.KeysFile, AppPaths.KeysBackupFile };
        if (!candidates.Any(File.Exists))
        {
            RaiseChanged();
            return;
        }

        foreach (var path in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var list = ReadFile(path);
                _items.AddRange(list);
                if (path == AppPaths.KeysBackupFile)
                    AppLog.Info("keys.dat could not be read; loaded previous copy (keys.dat.bak).");
                RaiseChanged();
                return;
            }
            catch (Exception ex)
            {
                AppLog.Error("Load " + Path.GetFileName(path), ex);
            }
        }

        LoadError =
            "فایل کلیدهای ذخیره‌شده قابل خواندن نیست. ممکن است با کاربر دیگری وارد ویندوز شده باشید، " +
            "ویندوز عوض شده باشد یا فایل آسیب دیده باشد. برای حفظ اطلاعات، تغییرات غیرفعال شد. " +
            "اگر نسخه‌ی پشتیبان دارید از صفحه‌ی پشتیبان‌گیری آن را بازیابی کنید (ابتدا فایل keys.dat را از پوشه‌ی " +
            AppPaths.DataDir + " به جای امن منتقل کنید).";
        RaiseChanged();
    }

    private static List<KeyRecord> ReadFile(string path)
    {
        var raw = File.ReadAllBytes(path);
        if (raw.Length <= FileMagic.Length || !raw.AsSpan(0, FileMagic.Length).SequenceEqual(FileMagic))
            throw new StorageException("قالب فایل ناشناخته است.");

        byte[]? plain = null;
        try
        {
            plain = SecureStorage.Unprotect(raw.AsSpan(FileMagic.Length).ToArray());
            var store = JsonSerializer.Deserialize<StoreFile>(plain, Json)
                        ?? throw new StorageException("محتوای فایل خالی است.");
            return store.Keys ?? new List<KeyRecord>();
        }
        catch (CryptographicException ex)
        {
            throw new StorageException("رمزگشایی DPAPI ناموفق بود.", ex);
        }
        catch (JsonException ex)
        {
            throw new StorageException("ساختار فایل آسیب دیده است.", ex);
        }
        finally
        {
            if (plain != null) CryptographicOperations.ZeroMemory(plain);
        }
    }

    // ───────────────────────── ذخیره‌سازی ─────────────────────────

    private static void Persist(IReadOnlyList<KeyRecord> list, bool purgeOldCopy)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(new StoreFile { Keys = list.ToList() }, Json);
        try
        {
            var blob = SecureStorage.Protect(plain);
            var file = new byte[FileMagic.Length + blob.Length];
            Buffer.BlockCopy(FileMagic, 0, file, 0, FileMagic.Length);
            Buffer.BlockCopy(blob, 0, file, FileMagic.Length, blob.Length);

            SecureStorage.WriteAtomic(AppPaths.KeysFile, file, keepBackupCopy: !purgeOldCopy);

            // بعد از ذخیره، فایل را دوباره می‌خوانیم تا مطمئن شویم سالم نوشته شده
            var check = ReadFile(AppPaths.KeysFile);
            if (check.Count != list.Count)
                throw new StorageException("بررسی بعد از ذخیره‌سازی ناموفق بود.");

            if (purgeOldCopy)
            {
                try { File.Delete(AppPaths.KeysBackupFile); } catch { /* ignore */ }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private void EnsureWritable()
    {
        if (IsReadOnly)
            throw new StorageException("برنامه در حالت فقط‌خواندنی است: " + LoadError);
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    // ───────────────────────── جستجو ─────────────────────────

    public KeyRecord? Find(Guid id) => _items.FirstOrDefault(x => x.Id == id);

    private KeyRecord Get(Guid id) =>
        Find(id) ?? throw new StorageException("کلید موردنظر پیدا نشد.");

    // ───────────────────────── ساخت و افزودن ─────────────────────────

    /// <summary>ساخت کلید جدید، بررسی کامل و ذخیره‌ی امن.</summary>
    public KeyRecord CreateNew(KeystoreCreateRequest req)
    {
        EnsureWritable();
        var name = NormalizeProjectName(req.ProjectName);
        KeystoreService.ValidateAlias(req.Alias);
        EnsureNameFree(name, req.Alias, null);

        var build = KeystoreService.Create(req);
        var keyPassword = string.IsNullOrEmpty(req.KeyPassword) ? req.StorePassword : req.KeyPassword;

        var record = new KeyRecord
        {
            ProjectName = name,
            Alias = build.Info.Alias,
            StorePassword = req.StorePassword,
            KeyPassword = keyPassword,
            KeystoreBytes = build.KeystoreBytes,
            CreatedUtc = DateTime.UtcNow,
            ValidUntilUtc = build.Info.NotAfterUtc,
            Subject = build.Info.Subject,
            Sha256Fingerprint = build.Info.Sha256Fingerprint,
            KeySize = build.Info.KeySize
        };

        Add(record);
        AppLog.Info($"Key created: {record.ProjectName} / {record.Alias}");
        return record;
    }

    public KeyRecord Add(KeyRecord record)
    {
        EnsureWritable();
        record.ProjectName = NormalizeProjectName(record.ProjectName);
        EnsureNameFree(record.ProjectName, record.Alias, null);

        if (_items.Any(x => x.Id == record.Id ||
                            string.Equals(x.Sha256Fingerprint, record.Sha256Fingerprint, StringComparison.Ordinal)))
            throw new StorageException("این کلید قبلاً ذخیره شده است و جایگزین نمی‌شود.");

        var candidate = new List<KeyRecord>(_items) { record };
        Persist(candidate, purgeOldCopy: false);
        _items.Add(record);
        RaiseChanged();
        return record;
    }

    // ───────────────────────── ویرایش ─────────────────────────

    public void Rename(Guid id, string newProjectName)
    {
        EnsureWritable();
        var rec = Get(id);
        var name = NormalizeProjectName(newProjectName);
        if (string.Equals(name, rec.ProjectName, StringComparison.Ordinal)) return;

        EnsureNameFree(name, rec.Alias, rec.Id);

        var old = rec.ProjectName;
        rec.ProjectName = name;
        try { Persist(_items, purgeOldCopy: false); }
        catch { rec.ProjectName = old; throw; }
        RaiseChanged();
    }

    public void UpdateLinkedWorkflows(Guid id, IEnumerable<string> workflows)
    {
        EnsureWritable();
        var rec = Get(id);

        var cleaned = workflows
            .Select(w => (w ?? "").Trim())
            .Where(w => w.Length > 0)
            .Select(w => w.Length > 200 ? w[..200] : w)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .ToList();

        var old = rec.LinkedWorkflows;
        rec.LinkedWorkflows = cleaned;
        try { Persist(_items, purgeOldCopy: false); }
        catch { rec.LinkedWorkflows = old; throw; }
        RaiseChanged();
    }

    public void UpdateNotes(Guid id, string notes)
    {
        EnsureWritable();
        var rec = Get(id);
        var old = rec.Notes;
        rec.Notes = (notes ?? "").Trim();
        try { Persist(_items, purgeOldCopy: false); }
        catch { rec.Notes = old; throw; }
        RaiseChanged();
    }

    // ───────────────────────── حذف ─────────────────────────

    /// <summary>
    /// حذف دائمی. بدون تأیید صریح کاربر (confirmed = true) اجرا نمی‌شود.
    /// بعد از حذف، نسخه‌ی قبلی (.bak) هم پاک می‌شود. فقط فایل پشتیبان می‌تواند کلید را برگرداند.
    /// </summary>
    public void Delete(Guid id, bool confirmed)
    {
        if (!confirmed)
            throw new StorageException("حذف بدون تأیید کاربر مجاز نیست.");

        EnsureWritable();
        var rec = Get(id);
        var candidate = _items.Where(x => x.Id != id).ToList();
        Persist(candidate, purgeOldCopy: true);
        _items.Remove(rec);
        AppLog.Info($"Key deleted: {rec.ProjectName} / {rec.Alias}");
        RaiseChanged();
    }

    // ───────────────────────── بررسی و تست ─────────────────────────

    /// <summary>خواندن کامل Keystore ذخیره‌شده، بررسی رمزها، تطابق کلید و گواهی و تست امضا.</summary>
    public static KeystoreInfo Verify(KeyRecord record) =>
        KeystoreService.Inspect(record.KeystoreBytes, record.StorePassword, record.KeyPassword, record.Alias);

    /// <summary>بررسی می‌کند رمزی که کاربر تایپ کرده با Keystore این کلید می‌خواند یا نه.</summary>
    public static bool TestStorePassword(KeyRecord record, string typedPassword) =>
        KeystoreService.CheckStorePassword(record.KeystoreBytes, typedPassword);

    // ───────────────────────── بازیابی از پشتیبان ─────────────────────────

    /// <summary>
    /// افزودن کلیدهای فایل پشتیبان. هر Keystore قبل از افزوده شدن کامل بررسی می‌شود.
    /// کلیدی که از قبل وجود دارد هرگز جایگزین نمی‌شود و فقط رد می‌شود.
    /// </summary>
    public ImportResult Import(IEnumerable<KeyRecord> incoming)
    {
        EnsureWritable();
        var result = new ImportResult();
        var candidate = new List<KeyRecord>(_items);

        foreach (var r in incoming)
        {
            var label = $"{r.ProjectName} / {r.Alias}";

            KeystoreInfo info;
            try
            {
                info = KeystoreService.Inspect(r.KeystoreBytes, r.StorePassword, r.KeyPassword, r.Alias);
            }
            catch (KeystoreException ex)
            {
                result.Invalid.Add($"{label}: {ex.Message}");
                continue;
            }

            string name;
            try { name = NormalizeProjectName(r.ProjectName); }
            catch (StorageException ex)
            {
                result.Invalid.Add($"{label}: {ex.Message}");
                continue;
            }

            r.ProjectName = name;
            r.Alias = info.Alias;
            r.Sha256Fingerprint = info.Sha256Fingerprint;
            r.ValidUntilUtc = info.NotAfterUtc;
            r.Subject = info.Subject;
            r.KeySize = info.KeySize;

            if (candidate.Any(x => x.Id == r.Id ||
                                   string.Equals(x.Sha256Fingerprint, r.Sha256Fingerprint, StringComparison.Ordinal)))
            {
                result.Skipped.Add($"{label} (از قبل وجود دارد)");
                continue;
            }

            if (candidate.Any(x =>
                    string.Equals(x.ProjectName, r.ProjectName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Alias, r.Alias, StringComparison.OrdinalIgnoreCase)))
            {
                result.Skipped.Add($"{label} (نام پروژه و Alias تکراری است؛ جایگزین نمی‌شود)");
                continue;
            }

            candidate.Add(r);
            result.Added++;
        }

        if (result.Added > 0)
        {
            Persist(candidate, purgeOldCopy: false);
            _items.Clear();
            _items.AddRange(candidate);
            AppLog.Info($"Backup restored: {result.Added} added, {result.Skipped.Count} skipped, {result.Invalid.Count} invalid.");
            RaiseChanged();
        }

        return result;
    }

    // ───────────────────────── کمکی ─────────────────────────

    private static string NormalizeProjectName(string? name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0)
            throw new StorageException("نام پروژه نمی‌تواند خالی باشد.");
        if (n.Length > MaxProjectNameLength)
            throw new StorageException($"نام پروژه نباید بیشتر از {MaxProjectNameLength} کاراکتر باشد.");
        if (n.Any(char.IsControl))
            throw new StorageException("نام پروژه نباید شامل کاراکتر کنترلی باشد.");
        return n;
    }

    private void EnsureNameFree(string project, string alias, Guid? exceptId)
    {
        var exists = _items.Any(x =>
            x.Id != exceptId &&
            string.Equals(x.ProjectName, project, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Alias, alias, StringComparison.OrdinalIgnoreCase));

        if (exists)
            throw new StorageException(
                "کلیدی با همین نام پروژه و Alias از قبل وجود دارد. برای جلوگیری از جایگزینی تصادفی، " +
                "ساخت کلید جدید با همین مشخصات مجاز نیست. اگر می‌خواهید از همان کلید استفاده کنید، آن را از صفحه‌ی مدیریت پروژه‌ها بردارید.");
    }
}
