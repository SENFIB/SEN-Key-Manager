using System.Text;
using SenKeyManager.Models;

namespace SenKeyManager.Services;

public sealed record SecretItem(string Name, string Value, string Description, bool IsSensitive);

public static class GitHubExportService
{
    public const string NameKeystoreBase64 = "ANDROID_KEYSTORE_BASE64";
    public const string NameKeyAlias = "ANDROID_KEY_ALIAS";
    public const string NameStorePassword = "ANDROID_STORE_PASSWORD";
    public const string NameKeyPassword = "ANDROID_KEY_PASSWORD";

    /// <summary>چهار مقداری که باید در GitHub Secrets ثبت شود.</summary>
    public static IReadOnlyList<SecretItem> GetSecrets(KeyRecord r) => new[]
    {
        new SecretItem(NameKeystoreBase64, GetKeystoreBase64(r),
            "فایل Keystore به‌صورت Base64 (در یک خط، بدون فاصله)", true),
        new SecretItem(NameKeyAlias, r.Alias, "نام مستعار کلید (Alias)", false),
        new SecretItem(NameStorePassword, r.StorePassword, "رمز Keystore", true),
        new SecretItem(NameKeyPassword, r.KeyPassword, "رمز کلید", true),
    };

    /// <summary>Base64 دقیق فایل Keystore، بدون خط‌شکنی و بدون هیچ تغییری در محتوا.</summary>
    public static string GetKeystoreBase64(KeyRecord r) => Convert.ToBase64String(r.KeystoreBytes);

    public static string SuggestedKeystoreFileName(KeyRecord r) => SafeFileName(r.ProjectName, "keystore") + ".jks";
    public static string SuggestedGuideFileName(KeyRecord r) => SafeFileName(r.ProjectName, "keystore") + "-github-guide.txt";

    /// <summary>ذخیره‌ی فایل Keystore دقیقاً با همان بایت‌های اصلی و بررسی بعد از نوشتن.</summary>
    public static void SaveKeystoreFile(KeyRecord r, string path)
    {
        File.WriteAllBytes(path, r.KeystoreBytes);
        var written = File.ReadAllBytes(path);
        if (!written.AsSpan().SequenceEqual(r.KeystoreBytes))
            throw new IOException("فایل ذخیره‌شده با Keystore اصلی یکسان نیست.");
    }

    /// <summary>
    /// ذخیره‌ی فایل متنی راهنما. اگر includeValues درست باشد، رمزها هم داخل فایل نوشته می‌شود
    /// (این فایل را بعد از استفاده امن نگه دارید یا پاک کنید).
    /// </summary>
    public static void SaveGuideFile(KeyRecord r, string path, bool includeValues)
    {
        var text = BuildGuideText(r, includeValues);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public static string BuildGuideText(KeyRecord r, bool includeValues)
    {
        var sb = new StringBuilder();
        const string line = "==================================================";

        sb.AppendLine("SEN Key Manager - راهنمای تنظیم Secrets در GitHub");
        sb.AppendLine(line);
        sb.AppendLine();
        sb.AppendLine("نام پروژه: " + r.ProjectName);
        sb.AppendLine("Alias: " + r.Alias);
        sb.AppendLine("تاریخ ساخت: " + r.CreatedPersianText);
        sb.AppendLine("اعتبار تا: " + r.ValidUntilPersianText);
        sb.AppendLine("SHA-256 گواهی:");
        sb.AppendLine(r.Sha256Fingerprint);
        sb.AppendLine();

        sb.AppendLine("مرحله ۱: ساخت Secret ها");
        sb.AppendLine(line);
        sb.AppendLine("در ریپازیتوری GitHub به این مسیر بروید:");
        sb.AppendLine("Settings > Secrets and variables > Actions > New repository secret");
        sb.AppendLine("چهار Secret زیر را با همین نام‌های دقیق (حروف بزرگ) بسازید.");
        sb.AppendLine("برای هر Secret، مقدارِ زیر نام آن را کپی کنید.");
        sb.AppendLine();

        foreach (var s in GetSecrets(r))
        {
            sb.AppendLine("نام Secret:");
            sb.AppendLine(s.Name);
            sb.AppendLine("توضیح: " + s.Description);
            sb.AppendLine("مقدار:");
            sb.AppendLine(includeValues ? s.Value : "<مقدار را از داخل برنامه کپی کنید>");
            sb.AppendLine();
        }

        sb.AppendLine("مرحله ۲: استفاده در Workflow");
        sb.AppendLine(line);
        sb.AppendLine("این دو مرحله را به Workflow ساخت اپلیکیشن اضافه کنید:");
        sb.AppendLine();
        sb.AppendLine(WorkflowSnippet);
        sb.AppendLine();

        sb.AppendLine("مرحله ۳: تنظیم امضا در Gradle (فایل app/build.gradle.kts)");
        sb.AppendLine(line);
        sb.AppendLine(GradleSnippet);
        sb.AppendLine();

        sb.AppendLine("استفاده‌ی مجدد از همین کلید");
        sb.AppendLine(line);
        sb.AppendLine("برای چند Workflow یا چند ریپازیتوری یک اپلیکیشن، همین چهار Secret را عیناً در هر ریپازیتوری");
        sb.AppendLine("بسازید. اپلیکیشن باید همیشه با همین کلید امضا شود، وگرنه امکان آپدیت روی نسخه‌ی قبلی نیست.");
        sb.AppendLine();

        sb.AppendLine("نکات امنیتی مهم");
        sb.AppendLine(line);
        sb.AppendLine("- فایل Keystore را هرگز داخل ریپازیتوری commit نکنید.");
        sb.AppendLine("- این راهنما " + (includeValues ? "شامل رمزهای واقعی است؛ بعد از ثبت Secret ها آن را امن نگه دارید یا پاک کنید." : "رمزی ندارد."));
        sb.AppendLine("- " + BackupService.LostKeyWarning);

        return sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    private const string WorkflowSnippet = """
        - name: Prepare keystore
          shell: bash
          env:
            KEYSTORE_B64: ${{ secrets.ANDROID_KEYSTORE_BASE64 }}
          run: |
            echo "$KEYSTORE_B64" | base64 --decode > "$RUNNER_TEMP/release.keystore"
            echo "KEYSTORE_PATH=$RUNNER_TEMP/release.keystore" >> "$GITHUB_ENV"

        - name: Build signed release
          env:
            ANDROID_KEY_ALIAS: ${{ secrets.ANDROID_KEY_ALIAS }}
            ANDROID_STORE_PASSWORD: ${{ secrets.ANDROID_STORE_PASSWORD }}
            ANDROID_KEY_PASSWORD: ${{ secrets.ANDROID_KEY_PASSWORD }}
          run: ./gradlew assembleRelease
        """;

    private const string GradleSnippet = """
        android {
            signingConfigs {
                create("release") {
                    val ksPath = System.getenv("KEYSTORE_PATH")
                    if (ksPath != null) {
                        storeFile = file(ksPath)
                        storePassword = System.getenv("ANDROID_STORE_PASSWORD")
                        keyAlias = System.getenv("ANDROID_KEY_ALIAS")
                        keyPassword = System.getenv("ANDROID_KEY_PASSWORD")
                    }
                }
            }
            buildTypes {
                release {
                    signingConfig = signingConfigs.getByName("release")
                }
            }
        }
        """;

    private static string SafeFileName(string name, string fallback)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string((name ?? "").Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        cleaned = cleaned.Trim('.', ' ', '_');
        return cleaned.Length == 0 ? fallback : cleaned;
    }
}
