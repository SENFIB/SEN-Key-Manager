using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace SENKeyManager;

// ───────────────────────── مدل‌ها ─────────────────────────

public class KeyEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProjectName { get; set; } = "";
    public string Alias { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public DateTime ValidToUtc { get; set; }
    public string Subject { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string Sha1 { get; set; } = "";
    public string KeystoreBase64 { get; set; } = "";
    public string StorePassword { get; set; } = "";
    public string KeyPassword { get; set; } = "";

    [JsonIgnore] public string CreatedText => PersianDate.Format(CreatedUtc);
    [JsonIgnore] public string ValidToText => PersianDate.Format(ValidToUtc);
    [JsonIgnore] public string AliasLine => "Alias: " + Alias;
    [JsonIgnore] public string CreatedLine => "تاریخ ساخت: " + CreatedText;
}

public class Database
{
    public int Version { get; set; } = 1;
    public List<KeyEntry> Keys { get; set; } = new();
}

public class AppSettings
{
    public string Theme { get; set; } = "Dark";
    public int ClipboardSeconds { get; set; } = 30;
    public DateTime? LastBackupUtc { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.Settings))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings)) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Dir);
            File.WriteAllText(AppPaths.Settings, JsonSerializer.Serialize(this));
        }
        catch { }
    }
}

public static class AppPaths
{
    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SENKeyManager");
    public static string Db => Path.Combine(Dir, "vault.dat");
    public static string Settings => Path.Combine(Dir, "settings.json");
}

public static class PersianDate
{
    static readonly PersianCalendar Pc = new();

    public static string Format(DateTime utc)
    {
        var d = utc.ToLocalTime();
        return $"{Pc.GetYear(d):0000}/{Pc.GetMonth(d):00}/{Pc.GetDay(d):00}  {d:HH:mm}";
    }
}

public static class ThemeManager
{
    public static void Apply(string theme)
    {
        bool dark = theme != "Light";
        void S(string key, string hex) =>
            Application.Current.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        if (dark)
        {
            S("BgBrush", "#0F1420"); S("SurfaceBrush", "#171E2E"); S("Surface2Brush", "#1F2839");
            S("BorderBrushC", "#2B364B"); S("TextBrush", "#E8ECF4"); S("MutedBrush", "#8C98B0");
            S("AccentBrush", "#4C8DFF"); S("DangerBrush", "#E5484D"); S("SuccessBrush", "#30A46C");
            S("WarnBrush", "#F5A524"); S("WarnBgBrush", "#3A2E12");
        }
        else
        {
            S("BgBrush", "#F3F5F9"); S("SurfaceBrush", "#FFFFFF"); S("Surface2Brush", "#EEF1F7");
            S("BorderBrushC", "#D8DEE9"); S("TextBrush", "#1A2233"); S("MutedBrush", "#5F6B83");
            S("AccentBrush", "#2F6FED"); S("DangerBrush", "#D93036"); S("SuccessBrush", "#218358");
            S("WarnBrush", "#B26B00"); S("WarnBgBrush", "#FFF4D6");
        }
    }
}

// ───────────────────── ساخت و بررسی Keystore ─────────────────────

public record VerifyResult(
    bool Ok, string Message, string? Alias = null, int KeySize = 0,
    string? Sha256 = null, string? Sha1 = null,
    DateTime? NotBeforeUtc = null, DateTime? NotAfterUtc = null, string? Subject = null)
{
    public static VerifyResult Fail(string msg) => new(false, msg);
}

public static class KeyGenerator
{
    public const int ValidityDays = 10000;
    public const int RsaBits = 2048;
    const string FriendlyNameOid = "1.2.840.113549.1.9.20";
    const string LocalKeyIdOid = "1.2.840.113549.1.9.21";

    static string Hex(byte[] h) => string.Join(":", h.Select(b => b.ToString("X2")));

    static void SetAttrs(Pkcs12SafeBag bag, string alias, byte[] keyId)
    {
        var w1 = new AsnWriter(AsnEncodingRules.DER);
        w1.WriteCharacterString(UniversalTagNumber.BMPString, alias);
        bag.Attributes.Add(new Pkcs9AttributeObject(new Oid(FriendlyNameOid), w1.Encode()));

        var w2 = new AsnWriter(AsnEncodingRules.DER);
        w2.WriteOctetString(keyId);
        bag.Attributes.Add(new Pkcs9AttributeObject(new Oid(LocalKeyIdOid), w2.Encode()));
    }

    static string? GetAlias(Pkcs12SafeBag bag)
    {
        foreach (var attr in bag.Attributes)
        {
            if (attr.Oid?.Value == FriendlyNameOid && attr.Values.Count > 0)
            {
                var raw = attr.Values[0].RawData;
                return new AsnReader(raw, AsnEncodingRules.BER).ReadCharacterString(UniversalTagNumber.BMPString);
            }
        }
        return null;
    }

    /// ساخت کلید RSA-2048 + گواهی خودامضا + ذخیره در قالب PKCS#12 (سازگار با Java/Gradle/apksigner)
    public static KeyEntry Generate(string project, string alias, string storePwd, string keyPwd,
                                    string commonName, string? org, string? country)
    {
        using var rsa = RSA.Create(RsaBits);

        var nb = new X500DistinguishedNameBuilder();
        nb.AddCommonName(commonName);
        if (!string.IsNullOrWhiteSpace(org)) nb.AddOrganizationName(org.Trim());
        if (!string.IsNullOrWhiteSpace(country)) nb.AddCountryOrRegion(country.Trim().ToUpperInvariant());
        var dn = nb.Build();

        var req = new CertificateRequest(dn, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));

        var now = DateTimeOffset.UtcNow;
        using var cert = req.CreateSelfSigned(now.AddDays(-1), now.AddDays(ValidityDays));

        // PBE سازگار با همه نسخه‌های Java (3DES + SHA1)
        var pbe = new PbeParameters(PbeEncryptionAlgorithm.TripleDes3KeyPkcs12, HashAlgorithmName.SHA1, 2048);
        var keyId = SHA1.HashData(cert.RawData);

        var certContents = new Pkcs12SafeContents();
        var certBag = certContents.AddCertificate(cert);
        SetAttrs(certBag, alias, keyId);

        var keyContents = new Pkcs12SafeContents();
        var keyBag = keyContents.AddShroudedKey(rsa, keyPwd, pbe);
        SetAttrs(keyBag, alias, keyId);

        var builder = new Pkcs12Builder();
        builder.AddSafeContentsEncrypted(certContents, storePwd, pbe);
        builder.AddSafeContentsUnencrypted(keyContents);
        builder.SealWithMac(storePwd, HashAlgorithmName.SHA1, 2048);
        var pfx = builder.Encode();

        // بررسی صحت قبل از ذخیره‌سازی
        var vr = Verify(pfx, storePwd, keyPwd, alias);
        if (!vr.Ok) throw new InvalidOperationException("بررسی Keystore ساخته‌شده ناموفق بود: " + vr.Message);

        return new KeyEntry
        {
            ProjectName = project,
            Alias = alias,
            CreatedUtc = DateTime.UtcNow,
            ValidToUtc = vr.NotAfterUtc ?? now.UtcDateTime.AddDays(ValidityDays),
            Subject = vr.Subject ?? dn.Name,
            Sha256 = vr.Sha256 ?? "",
            Sha1 = vr.Sha1 ?? "",
            KeystoreBase64 = Convert.ToBase64String(pfx),
            StorePassword = storePwd,
            KeyPassword = keyPwd
        };
    }

    /// خواندن کامل Keystore: MAC، رمز Keystore، رمز کلید، Alias، تطابق کلید خصوصی با گواهی
    public static VerifyResult Verify(byte[] pfx, string storePwd, string keyPwd, string? expectedAlias = null)
    {
        byte[]? pkcs8 = null;
        try
        {
            var info = Pkcs12Info.Decode(pfx, out _, skipCopy: false);
            if (!info.VerifyMac(storePwd))
                return VerifyResult.Fail("رمز Keystore نادرست است یا فایل خراب شده است.");

            byte[]? certRaw = null;
            string? alias = null;

            foreach (var sc in info.AuthenticatedSafe)
            {
                if (sc.ConfidentialityMode == Pkcs12ConfidentialityMode.Password)
                    sc.Decrypt(storePwd);
                else if (sc.ConfidentialityMode != Pkcs12ConfidentialityMode.None)
                    return VerifyResult.Fail("نوع رمزنگاری Keystore پشتیبانی نمی‌شود.");

                foreach (var bag in sc.GetBags())
                {
                    if (bag is Pkcs12CertBag cb)
                    {
                        certRaw ??= cb.GetCertificate().RawData;
                    }
                    else if (bag is Pkcs12ShroudedKeyBag kb)
                    {
                        try
                        {
                            var pk = Pkcs8PrivateKeyInfo.DecryptAndDecode(keyPwd.AsSpan(), kb.EncryptedPkcs8PrivateKey, out _);
                            pkcs8 = pk.Encode();
                        }
                        catch (CryptographicException)
                        {
                            return VerifyResult.Fail("رمز کلید (Key Password) نادرست است.");
                        }
                        alias = GetAlias(bag);
                    }
                }
            }

            if (certRaw == null) return VerifyResult.Fail("گواهی داخل Keystore پیدا نشد.");
            if (pkcs8 == null) return VerifyResult.Fail("کلید خصوصی داخل Keystore پیدا نشد.");
            if (alias == null) return VerifyResult.Fail("Alias داخل Keystore ثبت نشده است.");
            if (expectedAlias != null && !string.Equals(alias, expectedAlias, StringComparison.OrdinalIgnoreCase))
                return VerifyResult.Fail($"Alias داخل فایل ({alias}) با مقدار انتظار رفته ({expectedAlias}) فرق دارد.");

            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(pkcs8, out _);
            using var cert = new X509Certificate2(certRaw);
            using var pub = cert.GetRSAPublicKey();
            if (pub == null) return VerifyResult.Fail("گواهی از نوع RSA نیست.");

            var data = RandomNumberGenerator.GetBytes(32);
            var sig = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            if (!pub.VerifyData(data, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                return VerifyResult.Fail("کلید خصوصی با گواهی مطابقت ندارد.");

            return new VerifyResult(true, "Keystore سالم است و امضا با آن موفق بود.", alias, rsa.KeySize,
                Hex(SHA256.HashData(certRaw)), Hex(SHA1.HashData(certRaw)),
                cert.NotBefore.ToUniversalTime(), cert.NotAfter.ToUniversalTime(), cert.Subject);
        }
        catch (Exception ex)
        {
            return VerifyResult.Fail("خواندن Keystore ناموفق بود: " + ex.Message);
        }
        finally
        {
            if (pkcs8 != null) CryptographicOperations.ZeroMemory(pkcs8);
        }
    }
}

// ───────────────────── ذخیره‌سازی امن (DPAPI) ─────────────────────

public sealed class Vault
{
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("SENDB1");
    static readonly byte[] AppEntropy = Encoding.UTF8.GetBytes("SEN-Key-Manager|v1");
    const int HeaderLen = 23; // 6 magic + 1 flag + 16 salt

    byte[] salt = Array.Empty<byte>();
    byte[]? derived;

    public List<KeyEntry> Keys { get; private set; } = new();
    public bool LockEnabled { get; private set; }

    static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 300_000, HashAlgorithmName.SHA256, 32);

    byte[] Entropy() => derived == null ? AppEntropy : AppEntropy.Concat(derived).ToArray();

    void ParseHeader(byte[] all)
    {
        if (all.Length < HeaderLen || !all.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("فایل ذخیره‌سازی معتبر نیست.");
        LockEnabled = all[Magic.Length] == 1;
        salt = LockEnabled ? all[(Magic.Length + 1)..HeaderLen] : Array.Empty<byte>();
    }

    public void PeekHeader()
    {
        if (!File.Exists(AppPaths.Db)) return;
        ParseHeader(File.ReadAllBytes(AppPaths.Db));
    }

    public void Open(string? password)
    {
        if (!File.Exists(AppPaths.Db)) { Keys = new(); return; }
        var all = File.ReadAllBytes(AppPaths.Db);
        ParseHeader(all);
        if (LockEnabled)
        {
            if (password == null) throw new CryptographicException("رمز برنامه لازم است.");
            derived = Derive(password, salt);
        }
        else derived = null;

        var plain = ProtectedData.Unprotect(all[HeaderLen..], Entropy(), DataProtectionScope.CurrentUser);
        try
        {
            Keys = (JsonSerializer.Deserialize<Database>(plain) ?? new Database()).Keys;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.Dir);
        var json = JsonSerializer.SerializeToUtf8Bytes(new Database { Keys = Keys });
        byte[] blob;
        try { blob = ProtectedData.Protect(json, Entropy(), DataProtectionScope.CurrentUser); }
        finally { CryptographicOperations.ZeroMemory(json); }

        var header = new byte[HeaderLen];
        Magic.CopyTo(header, 0);
        header[Magic.Length] = (byte)(LockEnabled ? 1 : 0);
        if (LockEnabled) salt.CopyTo(header, Magic.Length + 1);

        var all = header.Concat(blob).ToArray();
        var tmp = AppPaths.Db + ".tmp";
        File.WriteAllBytes(tmp, all);
        if (File.Exists(AppPaths.Db)) File.Copy(AppPaths.Db, AppPaths.Db + ".bak", true);
        File.Move(tmp, AppPaths.Db, true);
    }

    static void TryDeleteBak() { try { File.Delete(AppPaths.Db + ".bak"); } catch { } }

    public void Add(KeyEntry e)
    {
        if (Keys.Any(k => string.Equals(k.ProjectName, e.ProjectName, StringComparison.OrdinalIgnoreCase)
                       && string.Equals(k.Alias, e.Alias, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("کلیدی با همین نام پروژه و Alias وجود دارد. برای جلوگیری از جایگزینی تصادفی، عملیات متوقف شد.");
        Keys.Add(e);
        try { Save(); }
        catch { Keys.Remove(e); throw; }
    }

    public void Remove(string id)
    {
        var idx = Keys.FindIndex(k => k.Id == id);
        if (idx < 0) return;
        var item = Keys[idx];
        Keys.RemoveAt(idx);
        try { Save(); }
        catch { Keys.Insert(idx, item); throw; }
    }

    /// ادغام کلیدهای بازیابی‌شده؛ هرگز کلید موجود را جایگزین نمی‌کند.
    public (int added, int skipped) Merge(IEnumerable<KeyEntry> entries)
    {
        int added = 0, skipped = 0;
        var snapshot = Keys.ToList();
        foreach (var e in entries)
        {
            if (Keys.Any(k => k.Id == e.Id || (k.Sha256.Length > 0 && k.Sha256 == e.Sha256))) { skipped++; continue; }
            if (Keys.Any(k => string.Equals(k.ProjectName, e.ProjectName, StringComparison.OrdinalIgnoreCase)
                           && string.Equals(k.Alias, e.Alias, StringComparison.OrdinalIgnoreCase)))
                e.ProjectName += " (بازیابی‌شده)";
            Keys.Add(e);
            added++;
        }
        try { if (added > 0) Save(); }
        catch { Keys = snapshot; throw; }
        return (added, skipped);
    }

    public bool CheckPassword(string password) =>
        LockEnabled && derived != null &&
        CryptographicOperations.FixedTimeEquals(Derive(password, salt), derived);

    public void SetLock(string password)
    {
        var oldLock = LockEnabled; var oldSalt = salt; var oldDerived = derived;
        try
        {
            var s = RandomNumberGenerator.GetBytes(16);
            salt = s; derived = Derive(password, s); LockEnabled = true;
            Save();
            TryDeleteBak();
        }
        catch { LockEnabled = oldLock; salt = oldSalt; derived = oldDerived; throw; }
    }

    public void RemoveLock()
    {
        var oldLock = LockEnabled; var oldSalt = salt; var oldDerived = derived;
        try
        {
            LockEnabled = false; salt = Array.Empty<byte>(); derived = null;
            Save();
            TryDeleteBak();
        }
        catch { LockEnabled = oldLock; salt = oldSalt; derived = oldDerived; throw; }
    }
}

// ───────────────────── پشتیبان‌گیری رمزگذاری‌شده ─────────────────────

public class BackupPayload
{
    public int Version { get; set; } = 1;
    public DateTime CreatedUtc { get; set; }
    public List<KeyEntry> Keys { get; set; } = new();
}

public static class BackupService
{
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("SENBAK01");
    const int Iterations = 600_000;

    public static byte[] Create(IEnumerable<KeyEntry> keys, string password)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(new BackupPayload
        {
            CreatedUtc = DateTime.UtcNow,
            Keys = keys.ToList()
        });
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, 32);
        var cipher = new byte[json.Length];
        var tag = new byte[16];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, json, cipher, tag, Magic);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(json);
            CryptographicOperations.ZeroMemory(key);
        }
        return Magic.Concat(salt).Concat(nonce).Concat(tag).Concat(cipher).ToArray();
    }

    public static List<KeyEntry> Restore(byte[] data, string password)
    {
        int min = Magic.Length + 16 + 12 + 16;
        if (data.Length < min || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("این فایل، نسخه پشتیبان SEN Key Manager نیست.");

        int p = Magic.Length;
        var salt = data[p..(p + 16)]; p += 16;
        var nonce = data[p..(p + 12)]; p += 12;
        var tag = data[p..(p + 16)]; p += 16;
        var cipher = data[p..];

        var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, 32);
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, cipher, tag, plain, Magic);
            var payload = JsonSerializer.Deserialize<BackupPayload>(plain)
                          ?? throw new InvalidDataException("محتوای پشتیبان خراب است.");
            return payload.Keys;
        }
        catch (CryptographicException)
        {
            throw new CryptographicException("رمز پشتیبان نادرست است یا فایل خراب شده است.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            CryptographicOperations.ZeroMemory(key);
        }
    }
}

// ───────────────────── فایل راهنمای GitHub ─────────────────────

public static class GuideBuilder
{
    public static string Build(KeyEntry k, bool includeSecrets)
    {
        const string ph = "<مقدار را از داخل برنامه با دکمه کپی بردارید>";
        var l = new List<string>
        {
            "=====================================================",
            " SEN Key Manager - راهنمای GitHub Secrets",
            "=====================================================",
            "پروژه        : " + k.ProjectName,
            "Alias        : " + k.Alias,
            "تاریخ ساخت   : " + k.CreatedText,
            "اعتبار تا    : " + k.ValidToText,
            "SHA-256      : " + k.Sha256,
            ""
        };

        if (includeSecrets)
        {
            l.Add("!!! هشدار: این فایل شامل رمزها و کلید خصوصی است. در ایمیل/چت/گیت‌هاب منتشرش نکنید.");
            l.Add("!!! بعد از استفاده، این فایل را امن نگه دارید یا پاک کنید.");
            l.Add("");
        }

        l.Add("--- مرحله ۱: ساخت Secret ها ---");
        l.Add("در گیت‌هاب: ریپازیتوری ← Settings ← Secrets and variables ← Actions ← New repository secret");
        l.Add("چهار Secret زیر را دقیقاً با همین نام‌ها بسازید:");
        l.Add("");
        l.Add("ANDROID_KEYSTORE_BASE64");
        l.Add(includeSecrets ? k.KeystoreBase64 : ph);
        l.Add("");
        l.Add("ANDROID_KEY_ALIAS");
        l.Add(includeSecrets ? k.Alias : ph);
        l.Add("");
        l.Add("ANDROID_STORE_PASSWORD");
        l.Add(includeSecrets ? k.StorePassword : ph);
        l.Add("");
        l.Add("ANDROID_KEY_PASSWORD");
        l.Add(includeSecrets ? k.KeyPassword : ph);
        l.Add("");
        l.Add("--- مرحله ۲: استفاده در Workflow (نمونه) ---");
        l.Add("");
        l.Add("      - name: Decode keystore");
        l.Add("        shell: bash");
        l.Add("        run: echo \"${{ secrets.ANDROID_KEYSTORE_BASE64 }}\" | base64 -d > \"$RUNNER_TEMP/release.keystore\"");
        l.Add("");
        l.Add("      - name: Build release");
        l.Add("        env:");
        l.Add("          ANDROID_KEYSTORE_PATH: ${{ runner.temp }}/release.keystore");
        l.Add("          ANDROID_KEY_ALIAS: ${{ secrets.ANDROID_KEY_ALIAS }}");
        l.Add("          ANDROID_STORE_PASSWORD: ${{ secrets.ANDROID_STORE_PASSWORD }}");
        l.Add("          ANDROID_KEY_PASSWORD: ${{ secrets.ANDROID_KEY_PASSWORD }}");
        l.Add("        run: ./gradlew assembleRelease");
        l.Add("");
        l.Add("--- مرحله ۳: نمونه تنظیم در build.gradle (Groovy) ---");
        l.Add("");
        l.Add("android {");
        l.Add("    signingConfigs {");
        l.Add("        release {");
        l.Add("            storeFile file(System.getenv(\"ANDROID_KEYSTORE_PATH\"))");
        l.Add("            storeType \"pkcs12\"");
        l.Add("            storePassword System.getenv(\"ANDROID_STORE_PASSWORD\")");
        l.Add("            keyAlias System.getenv(\"ANDROID_KEY_ALIAS\")");
        l.Add("            keyPassword System.getenv(\"ANDROID_KEY_PASSWORD\")");
        l.Add("        }");
        l.Add("    }");
        l.Add("    buildTypes { release { signingConfig signingConfigs.release } }");
        l.Add("}");
        l.Add("");
        l.Add("نکته: از JDK 11 یا بالاتر (مثلاً setup-java با Java 17) استفاده کنید.");
        l.Add("");
        l.Add("--- هشدار جدی ---");
        l.Add("اگر این کلید یا رمزهایش گم شود، دیگر نمی‌توانید به‌روزرسانی همین اپلیکیشن را با همان امضا منتشر کنید");
        l.Add("(مثلاً در Google Play یا برای کاربرانی که قبلاً نصب کرده‌اند). حتماً از صفحه «پشتیبان‌گیری» نسخه‌ی پشتیبان بگیرید.");
        return string.Join("\r\n", l);
    }
}

// ───────────────────── تست خودکار (برای GitHub Actions) ─────────────────────

public static class SelfTest
{
    public static int Run(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);

            var a = KeyGenerator.Generate("SelfTest", "selftestalias", "SenTest123456", "SenTest123456", "SEN Self Test", "SEN", "IR");
            File.WriteAllBytes(Path.Combine(dir, "test.keystore"), Convert.FromBase64String(a.KeystoreBase64));

            var b = KeyGenerator.Generate("SelfTest2", "selftestalias", "SenStorePass111", "SenKeyPass22222", "SEN Self Test 2", null, null);
            File.WriteAllBytes(Path.Combine(dir, "test2.keystore"), Convert.FromBase64String(b.KeystoreBase64));

            var v = KeyGenerator.Verify(Convert.FromBase64String(a.KeystoreBase64), a.StorePassword, a.KeyPassword, a.Alias);
            if (!v.Ok) { File.WriteAllText(Path.Combine(dir, "error.txt"), v.Message); return 2; }

            var bad = KeyGenerator.Verify(Convert.FromBase64String(a.KeystoreBase64), "wrong-password", a.KeyPassword, a.Alias);
            if (bad.Ok) { File.WriteAllText(Path.Combine(dir, "error.txt"), "wrong store password accepted"); return 3; }

            var bak = BackupService.Create(new[] { a, b }, "BackupPass12345");
            var back = BackupService.Restore(bak, "BackupPass12345");
            if (back.Count != 2 || back[0].KeystoreBase64 != a.KeystoreBase64)
            { File.WriteAllText(Path.Combine(dir, "error.txt"), "backup round-trip failed"); return 4; }

            try
            {
                BackupService.Restore(bak, "wrong-password");
                File.WriteAllText(Path.Combine(dir, "error.txt"), "wrong backup password accepted");
                return 5;
            }
            catch (CryptographicException) { }

            return 0;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); } catch { }
            return 1;
        }
    }
}
