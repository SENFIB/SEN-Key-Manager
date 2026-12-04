using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace SenKeyManager.Services;

public sealed class KeystoreException : Exception
{
    public KeystoreException(string message) : base(message) { }
    public KeystoreException(string message, Exception inner) : base(message, inner) { }
}

public sealed class KeystoreCreateRequest
{
    public string ProjectName { get; init; } = "";
    public string Alias { get; init; } = "";
    public string StorePassword { get; init; } = "";
    /// <summary>اگر خالی باشد برابر رمز Keystore در نظر گرفته می‌شود.</summary>
    public string KeyPassword { get; init; } = "";
    public string? CommonName { get; init; }
    public string? Organization { get; init; }
    public string? CountryCode { get; init; }
}

public sealed class KeystoreInfo
{
    public string Alias { get; init; } = "";
    public string Subject { get; init; } = "";
    public DateTime NotBeforeUtc { get; init; }
    public DateTime NotAfterUtc { get; init; }
    public string Sha256Fingerprint { get; init; } = "";
    public int KeySize { get; init; }
    public string SignatureAlgorithm { get; init; } = "";
}

public sealed class KeystoreBuildResult
{
    public byte[] KeystoreBytes { get; init; } = Array.Empty<byte>();
    public KeystoreInfo Info { get; init; } = new();
}

/// <summary>
/// تولید و بررسی Keystore از نوع PKCS#12 با کتابخانه‌های رمزنگاری رسمی .NET.
/// ساختار خروجی طوری است که Java (keytool)، Android Gradle Plugin و apksigner
/// مستقیماً آن را می‌خوانند:
///  - Alias داخل فایل (Friendly Name) ثبت می‌شود
///  - کلید خصوصی و گواهی با LocalKeyId به هم متصل‌اند
///  - الگوریتم‌های رمزنگاری PBE-SHA1-3DES و MAC با SHA1 (سازگار با همه نسخه‌های JDK)
/// </summary>
public static class KeystoreService
{
    public const int RsaKeySize = 2048;
    public const int ValidityDays = 10000;

    private const string OidFriendlyName = "1.2.840.113549.1.9.20";
    private const string OidLocalKeyId = "1.2.840.113549.1.9.21";
    private const int Pkcs12Iterations = 2048;

    private static readonly Regex AliasRegex =
        new(@"^[A-Za-z0-9][A-Za-z0-9_.\-]{0,62}$", RegexOptions.Compiled);

    // ───────────────────────── اعتبارسنجی ورودی ─────────────────────────

    public static void ValidateAlias(string alias)
    {
        if (string.IsNullOrWhiteSpace(alias))
            throw new KeystoreException("Alias نمی‌تواند خالی باشد.");
        if (!AliasRegex.IsMatch(alias))
            throw new KeystoreException(
                "Alias فقط می‌تواند شامل حروف انگلیسی، عدد و علامت‌های - _ . باشد (حداکثر ۶۳ کاراکتر، بدون فاصله و بدون حروف فارسی).");
    }

    public static void ValidatePassword(string password, string label)
    {
        if (string.IsNullOrEmpty(password))
            throw new KeystoreException($"{label} نمی‌تواند خالی باشد.");
        if (password.Length < 6)
            throw new KeystoreException($"{label} باید حداقل ۶ کاراکتر باشد.");
        foreach (var c in password)
        {
            if (c < 0x21 || c > 0x7E)
                throw new KeystoreException(
                    $"{label} فقط می‌تواند شامل حروف انگلیسی، عدد و علائم استاندارد باشد (بدون فاصله و بدون حروف فارسی). " +
                    "کیبورد را روی انگلیسی بگذارید؛ رمز غیرانگلیسی در گیت‌هاب و Gradle مشکل ایجاد می‌کند.");
        }
    }

    // ───────────────────────── ساخت Keystore ─────────────────────────

    public static KeystoreBuildResult Create(KeystoreCreateRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ProjectName))
            throw new KeystoreException("نام پروژه نمی‌تواند خالی باشد.");

        ValidateAlias(req.Alias);
        ValidatePassword(req.StorePassword, "رمز Keystore");

        var storePassword = req.StorePassword;
        var keyPassword = string.IsNullOrEmpty(req.KeyPassword) ? storePassword : req.KeyPassword;
        ValidatePassword(keyPassword, "رمز کلید");

        // در فرمت PKCS#12 استاندارد، رمز کلید و رمز Keystore باید یکسان باشند.
        // keytool هم رمز متفاوت را نادیده می‌گیرد. برای جلوگیری از Keystore ای که
        // در Gradle یا apksigner خطا بدهد، رمز متفاوت را رد می‌کنیم.
        if (!string.Equals(storePassword, keyPassword, StringComparison.Ordinal))
            throw new KeystoreException(
                "در فرمت PKCS#12 رمز کلید باید دقیقاً با رمز Keystore یکسان باشد " +
                "(برای سازگاری کامل با Android Gradle و apksigner).");

        var commonName = string.IsNullOrWhiteSpace(req.CommonName) ? req.Alias : req.CommonName.Trim();
        if (commonName.Length > 64)
            throw new KeystoreException("نام (CN) نباید بیشتر از ۶۴ کاراکتر باشد.");

        var dnBuilder = new X500DistinguishedNameBuilder();
        dnBuilder.AddCommonName(commonName);
        if (!string.IsNullOrWhiteSpace(req.Organization))
            dnBuilder.AddOrganizationName(req.Organization.Trim());
        if (!string.IsNullOrWhiteSpace(req.CountryCode))
        {
            var cc = req.CountryCode.Trim().ToUpperInvariant();
            if (cc.Length != 2 || !cc.All(char.IsAsciiLetterUpper))
                throw new KeystoreException("کد کشور باید دو حرف انگلیسی باشد (مثلاً IR).");
            dnBuilder.AddCountryOrRegion(cc);
        }

        byte[] pfx;
        using (var rsa = RSA.Create(RsaKeySize))
        {
            var csr = new CertificateRequest(
                dnBuilder.Build(), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            csr.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            csr.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
            csr.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(csr.PublicKey, false));

            var now = DateTimeOffset.UtcNow;
            using var cert = csr.CreateSelfSigned(now.AddDays(-1), now.AddDays(ValidityDays));

            pfx = BuildPkcs12(rsa, cert, req.Alias, storePassword);
        }

        // بررسی کامل قبل از ذخیره‌سازی: خواندن مجدد فایل، رمزها، تطابق کلید و گواهی، تست امضا
        var info = Inspect(pfx, storePassword, keyPassword, req.Alias);

        return new KeystoreBuildResult { KeystoreBytes = pfx, Info = info };
    }

    private static byte[] BuildPkcs12(RSA rsa, X509Certificate2 cert, string alias, string password)
    {
        var pbe = new PbeParameters(
            PbeEncryptionAlgorithm.TripleDes3KeyPkcs12,
            HashAlgorithmName.SHA1,
            Pkcs12Iterations);

        var keyId = cert.GetCertHash(); // SHA-1 گواهی، به‌عنوان LocalKeyId

        // کلید خصوصی (رمزگذاری‌شده با رمز)
        var keyContents = new Pkcs12SafeContents();
        var keyBag = keyContents.AddShroudedKey(rsa, password, pbe);
        AddIdentityAttributes(keyBag, alias, keyId);

        // گواهی (رمزگذاری‌شده با رمز)
        var certContents = new Pkcs12SafeContents();
        var certBag = certContents.AddCertificate(cert);
        AddIdentityAttributes(certBag, alias, keyId);

        var builder = new Pkcs12Builder();
        builder.AddSafeContentsUnencrypted(keyContents);
        builder.AddSafeContentsEncrypted(certContents, password, pbe);
        builder.SealWithMac(password, HashAlgorithmName.SHA1, Pkcs12Iterations);

        return builder.Encode();
    }

    private static void AddIdentityAttributes(Pkcs12SafeBag bag, string alias, byte[] keyId)
    {
        bag.Attributes.Add(new AsnEncodedData(new Oid(OidFriendlyName), EncodeBmpString(alias)));
        bag.Attributes.Add(new AsnEncodedData(new Oid(OidLocalKeyId), EncodeOctetString(keyId)));
    }

    // ───────────────────────── بررسی و تست Keystore ─────────────────────────

    /// <summary>
    /// Keystore را کامل می‌خواند و اعتبارسنجی می‌کند. اگر مشکلی باشد KeystoreException می‌دهد.
    /// کلید خصوصی فقط در حافظه باز می‌شود و هیچ فایل موقتی ساخته نمی‌شود.
    /// </summary>
    public static KeystoreInfo Inspect(
        byte[] pfx, string storePassword, string? keyPassword = null, string? expectedAlias = null)
    {
        keyPassword = string.IsNullOrEmpty(keyPassword) ? storePassword : keyPassword;

        Pkcs12Info info;
        try
        {
            info = Pkcs12Info.Decode(pfx, out _, skipCopy: false);
        }
        catch (Exception ex) when (ex is CryptographicException or AsnContentException)
        {
            throw new KeystoreException("فایل Keystore معتبر نیست یا آسیب دیده است.", ex);
        }

        bool macOk;
        try { macOk = info.VerifyMac(storePassword); }
        catch (CryptographicException ex)
        {
            throw new KeystoreException("بررسی یکپارچگی فایل ممکن نشد.", ex);
        }
        if (!macOk)
            throw new KeystoreException("رمز Keystore اشتباه است (یا فایل آسیب دیده است).");

        var certs = new List<X509Certificate2>();
        Pkcs12ShroudedKeyBag? keyBag = null;
        string? keyAlias = null;
        byte[]? keyLocalId = null;

        try
        {
            foreach (var safe in info.AuthenticatedSafe)
            {
                if (safe.ConfidentialityMode == Pkcs12ConfidentialityMode.Password)
                    safe.Decrypt(storePassword);
                else if (safe.ConfidentialityMode != Pkcs12ConfidentialityMode.None)
                    throw new KeystoreException("نوع رمزگذاری این Keystore پشتیبانی نمی‌شود.");

                foreach (var bag in safe.GetBags())
                {
                    switch (bag)
                    {
                        case Pkcs12CertBag cb when cb.IsX509Certificate:
                            certs.Add(cb.GetCertificate());
                            break;

                        case Pkcs12ShroudedKeyBag sk:
                            if (keyBag != null)
                                throw new KeystoreException("این Keystore بیش از یک کلید دارد؛ فقط Keystore تک‌کلیدی پشتیبانی می‌شود.");
                            keyBag = sk;
                            keyAlias = ReadFriendlyName(sk);
                            keyLocalId = ReadLocalKeyId(sk);
                            break;

                        case Pkcs12KeyBag:
                            throw new KeystoreException("کلید خصوصی در این فایل بدون رمزگذاری ذخیره شده و قابل قبول نیست.");
                    }
                }
            }

            if (keyBag == null)
                throw new KeystoreException("هیچ کلید خصوصی‌ای در Keystore پیدا نشد.");
            if (certs.Count == 0)
                throw new KeystoreException("هیچ گواهی‌ای در Keystore پیدا نشد.");
            if (string.IsNullOrEmpty(keyAlias))
                throw new KeystoreException("Alias داخل Keystore ثبت نشده است (برای Gradle قابل استفاده نیست).");
            if (expectedAlias != null &&
                !string.Equals(keyAlias, expectedAlias, StringComparison.OrdinalIgnoreCase))
                throw new KeystoreException($"Alias داخل فایل ({keyAlias}) با Alias مورد انتظار ({expectedAlias}) یکسان نیست.");

            using var rsa = RSA.Create();
            try
            {
                rsa.ImportEncryptedPkcs8PrivateKey(keyPassword, keyBag.EncryptedPkcs8PrivateKey.Span, out _);
            }
            catch (CryptographicException ex)
            {
                throw new KeystoreException("رمز کلید اشتباه است.", ex);
            }

            // پیدا کردن گواهی متصل به این کلید
            X509Certificate2? cert = null;
            if (keyLocalId != null)
            {
                cert = certs.FirstOrDefault(c => c.GetCertHash().AsSpan().SequenceEqual(keyLocalId));
            }
            cert ??= certs[0];

            using var certRsa = cert.GetRSAPublicKey()
                ?? throw new KeystoreException("گواهی از نوع RSA نیست.");

            if (!certRsa.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(rsa.ExportSubjectPublicKeyInfo()))
                throw new KeystoreException("کلید خصوصی با گواهی داخل Keystore مطابقت ندارد.");

            // تست عملی امضا و تأیید
            var probe = RandomNumberGenerator.GetBytes(32);
            var sig = rsa.SignData(probe, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            if (!certRsa.VerifyData(probe, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new KeystoreException("تست امضا با این کلید ناموفق بود.");

            return new KeystoreInfo
            {
                Alias = keyAlias,
                Subject = cert.Subject,
                NotBeforeUtc = cert.NotBefore.ToUniversalTime(),
                NotAfterUtc = cert.NotAfter.ToUniversalTime(),
                Sha256Fingerprint = FormatFingerprint(cert.GetCertHash(HashAlgorithmName.SHA256)),
                KeySize = rsa.KeySize,
                SignatureAlgorithm = cert.SignatureAlgorithm.FriendlyName ?? cert.SignatureAlgorithm.Value ?? ""
            };
        }
        catch (CryptographicException ex)
        {
            throw new KeystoreException("خواندن Keystore ناموفق بود.", ex);
        }
        finally
        {
            foreach (var c in certs) c.Dispose();
        }
    }

    /// <summary>فقط بررسی می‌کند رمز Keystore درست است یا نه (بدون باز کردن کلید).</summary>
    public static bool CheckStorePassword(byte[] pfx, string storePassword)
    {
        try
        {
            var info = Pkcs12Info.Decode(pfx, out _, skipCopy: false);
            return info.VerifyMac(storePassword);
        }
        catch
        {
            return false;
        }
    }

    // ───────────────────────── توابع کمکی ─────────────────────────

    private static string? ReadFriendlyName(Pkcs12SafeBag bag)
    {
        foreach (var attr in bag.Attributes)
        {
            if (attr.Oid?.Value == OidFriendlyName && attr.Values.Count > 0)
            {
                var reader = new AsnReader(attr.Values[0].RawData, AsnEncodingRules.BER);
                return reader.ReadCharacterString(UniversalTagNumber.BMPString);
            }
        }
        return null;
    }

    private static byte[]? ReadLocalKeyId(Pkcs12SafeBag bag)
    {
        foreach (var attr in bag.Attributes)
        {
            if (attr.Oid?.Value == OidLocalKeyId && attr.Values.Count > 0)
            {
                var reader = new AsnReader(attr.Values[0].RawData, AsnEncodingRules.BER);
                return reader.ReadOctetString();
            }
        }
        return null;
    }

    private static byte[] EncodeBmpString(string value)
    {
        var w = new AsnWriter(AsnEncodingRules.DER);
        w.WriteCharacterString(UniversalTagNumber.BMPString, value);
        return w.Encode();
    }

    private static byte[] EncodeOctetString(byte[] value)
    {
        var w = new AsnWriter(AsnEncodingRules.DER);
        w.WriteOctetString(value);
        return w.Encode();
    }

    public static string FormatFingerprint(byte[] hash) =>
        string.Join(":", hash.Select(b => b.ToString("X2")));
}
