using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace SenKeyManager;

public class VerifyResult
{
    public bool Ok;
    public string Message = "";
    public string Alias = "";
    public string Subject = "";
    public DateTime NotBeforeUtc;
    public DateTime NotAfterUtc;
    public string Sha256 = "";
    public string Sha1 = "";
    public int KeySize;
}

public static class KeystoreService
{
    const string OidFriendlyName = "1.2.840.113549.1.9.20";
    const string OidLocalKeyId = "1.2.840.113549.1.9.21";
    const int Iterations = 10000;
    public const int ValidityDays = 10000;

    static string Hex(byte[] b) => string.Join(":", b.Select(x => x.ToString("X2")));

    /// ساخت Keystore استاندارد PKCS#12 (سازگار با Java/keytool/Gradle/apksigner)
    /// از الگوریتم‌های کلاسیک PKCS#12 (3DES + SHA1) استفاده می‌شود تا روی همه نسخه‌های JDK خوانده شود.
    public static byte[] Generate(string cn, string org, string country, string alias, string storePass, string keyPass)
    {
        using var rsa = RSA.Create(2048);

        var dnb = new X500DistinguishedNameBuilder();
        dnb.AddCommonName(cn);
        if (!string.IsNullOrWhiteSpace(org)) dnb.AddOrganizationName(org);
        if (!string.IsNullOrWhiteSpace(country)) dnb.AddCountryOrRegion(country.ToUpperInvariant());

        var req = new CertificateRequest(dnb.Build(), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));

        var now = DateTimeOffset.UtcNow;
        using var cert = req.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(ValidityDays));

        byte[] keyId = SHA1.HashData(cert.RawData);
        var pbe = new PbeParameters(PbeEncryptionAlgorithm.TripleDes3KeyPkcs12, HashAlgorithmName.SHA1, Iterations);

        var certContents = new Pkcs12SafeContents();
        var certBag = certContents.AddCertificate(cert);
        AddAttributes(certBag, alias, keyId);

        var keyContents = new Pkcs12SafeContents();
        var keyBag = keyContents.AddShroudedKey(rsa, keyPass, pbe);
        AddAttributes(keyBag, alias, keyId);

        var builder = new Pkcs12Builder();
        builder.AddSafeContentsEncrypted(certContents, storePass, pbe);
        builder.AddSafeContentsUnencrypted(keyContents);
        builder.SealWithMac(storePass, HashAlgorithmName.SHA1, Iterations);
        return builder.Encode();
    }

    static void AddAttributes(Pkcs12SafeBag bag, string alias, byte[] keyId)
    {
        var w1 = new AsnWriter(AsnEncodingRules.DER);
        w1.WriteCharacterString(UniversalTagNumber.BMPString, alias);
        bag.Attributes.Add(new AsnEncodedData(new Oid(OidFriendlyName), w1.Encode()));

        var w2 = new AsnWriter(AsnEncodingRules.DER);
        w2.WriteOctetString(keyId);
        bag.Attributes.Add(new AsnEncodedData(new Oid(OidLocalKeyId), w2.Encode()));
    }

    static string GetFriendlyName(Pkcs12SafeBag bag)
    {
        foreach (var attr in bag.Attributes)
        {
            if (attr.Oid?.Value == OidFriendlyName && attr.Values.Count > 0)
            {
                try
                {
                    return new AsnReader(attr.Values[0].RawData, AsnEncodingRules.BER)
                        .ReadCharacterString(UniversalTagNumber.BMPString);
                }
                catch { }
            }
        }
        return "";
    }

    /// بررسی کامل: خواندن فایل، رمز Keystore، وجود Alias، رمز کلید، و تطابق کلید خصوصی با گواهی
    public static VerifyResult Verify(byte[] data, string alias, string storePass, string keyPass)
    {
        VerifyResult Fail(string m) => new VerifyResult { Ok = false, Message = m };

        try
        {
            if (data == null || data.Length < 16) return Fail("فایل خالی یا نامعتبر است.");
            if (data[0] == 0xFE && data[1] == 0xED && data[2] == 0xFE && data[3] == 0xED)
                return Fail("این فایل از نوع JKS است. برنامه فقط PKCS#12 را پشتیبانی می‌کند. " +
                            "با keytool 
