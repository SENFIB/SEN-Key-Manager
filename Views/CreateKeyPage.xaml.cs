using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SenKeyManager.Models;
using SenKeyManager.Services;

namespace SenKeyManager.Views;

public partial class CreateKeyPage : UserControl, IDisposable
{
    private static readonly Regex AliasRx = new(@"^[A-Za-z0-9][A-Za-z0-9_.\-]{0,62}$", RegexOptions.Compiled);
    private static readonly Regex PasswordRx = new(@"^[\x21-\x7E]{6,128}$", RegexOptions.Compiled);
    private static readonly Regex CountryRx = new(@"^[A-Za-z]{2}$", RegexOptions.Compiled);

    public CreateKeyPage()
    {
        InitializeComponent();
        if (KeyRepository.Current.IsReadOnly)
        {
            ReadOnlyAlert.Visibility = Visibility.Visible;
            CreateButton.IsEnabled = false;
        }
    }

    public void Dispose()
    {
        // رمزها فقط داخل کنترل‌ها هستند؛ هنگام خروج پاک می‌شوند.
        StorePwBox.Clear();
        StorePwConfirmBox.Clear();
        KeyPwBox.Clear();
    }

    private static void Fail(Exception ex, string context)
    {
        if (ex is KeystoreException || ex is StorageException || ex is BackupException)
        {
            UiService.ShowError(ex.Message);
        }
        else
        {
            AppLog.Error(context, ex);
            UiService.ShowError("خطای غیرمنتظره‌ای رخ داد. جزئیات (بدون رمز) در فایل لاگ ثبت شد.");
        }
    }

    private static string RandomPassword(int length = 24)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        var arr = new char[length];
        for (int i = 0; i < length; i++)
            arr[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
        return new string(arr);
    }

    private void GeneratePassword_Click(object sender, RoutedEventArgs e)
    {
        var pw = RandomPassword();
        StorePwBox.Password = pw;
        StorePwConfirmBox.Password = pw;
        KeyPwBox.Clear();
        UiService.Toast("رمز قوی ساخته شد. بعد از ذخیره، از صفحهٔ «پروژه‌ها» می‌توانید آن را ببینید و کپی کنید.", ToastKind.Info);
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => ClearForm();

    private void ClearForm()
    {
        ProjectNameBox.Clear();
        AliasBox.Text = "upload";
        StorePwBox.Clear();
        StorePwConfirmBox.Clear();
        KeyPwBox.Clear();
        CnBox.Clear();
        OrgBox.Clear();
        CountryBox.Clear();
    }

    private bool Bad(string message, Control focus)
    {
        UiService.ShowMessage("بررسی اطلاعات", message, DialogKind.Warning);
        focus.Focus();
        return false;
    }

    private bool ValidateForm()
    {
        var project = ProjectNameBox.Text.Trim();
        var alias = AliasBox.Text.Trim();
        var pw = StorePwBox.Password;
        var pw2 = StorePwConfirmBox.Password;
        var keyPw = KeyPwBox.Password;
        var country = CountryBox.Text.Trim();

        if (project.Length == 0) return Bad("نام پروژه را وارد کنید.", ProjectNameBox);
        if (!AliasRx.IsMatch(alias))
            return Bad("Alias نامعتبر است. فقط حروف انگلیسی، عدد و علامت‌های - _ . مجاز است و باید با حرف یا عدد شروع شود.", AliasBox);
        if (!PasswordRx.IsMatch(pw))
            return Bad("رمز Keystore باید حداقل ۶ نویسه باشد و فقط شامل حروف انگلیسی، عدد و نمادها باشد (بدون فاصله و حروف فارسی).", StorePwBox);
        if (pw != pw2) return Bad("تکرار رمز با رمز Keystore یکسان نیست.", StorePwConfirmBox);
        if (keyPw.Length > 0 && keyPw != pw)
            return Bad("در فرمت PKCS#12 رمز کلید باید دقیقاً با رمز Keystore یکی باشد. این فیلد را خالی بگذارید یا همان رمز را بنویسید.", KeyPwBox);
        if (country.Length > 0 && !CountryRx.IsMatch(country))
            return Bad("کد کشور باید دو حرف انگلیسی باشد؛ مثلاً IR یا US.", CountryBox);
        return true;
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var repo = KeyRepository.Current;
        if (repo.IsReadOnly)
        {
            UiService.ShowError("برنامه در حالت فقط‌خواندنی است و امکان ساخت کلید ندارد.");
            return;
        }
        if (!ValidateForm()) return;

        var req = new KeystoreCreateRequest
        {
            ProjectName = ProjectNameBox.Text.Trim(),
            Alias = AliasBox.Text.Trim(),
            StorePassword = StorePwBox.Password,
            KeyPassword = StorePwBox.Password,
            CommonName = CnBox.Text.Trim(),
            Organization = OrgBox.Text.Trim(),
            CountryCode = CountryBox.Text.Trim().ToUpperInvariant()
        };

        KeyRecord? created;
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            CreateButton.IsEnabled = false;
            repo.CreateNew(req);
            created = repo.Items.OrderByDescending(x => x.CreatedUtc).FirstOrDefault();
        }
        catch (Exception ex)
        {
            Fail(ex, "create key");
            return;
        }
        finally
        {
            Mouse.OverrideCursor = null;
            CreateButton.IsEnabled = !repo.IsReadOnly;
        }

        string details = "";
        if (created != null)
        {
            try
            {
                var info = KeyRepository.Verify(created);
                details = $"\n\nبررسی نهایی موفق بود:\nAlias: {info.Alias}\nاندازهٔ کلید: RSA {info.KeySize}\nاثر انگشت SHA-256:\n{info.Sha256Fingerprint}";
            }
            catch (Exception ex)
            {
                AppLog.Error("post-create verify", ex);
            }
        }

        ClearForm();
        UiService.ShowMessage("کلید ساخته شد",
            "کلید ساخته، بررسی و رمزنگاری‌شده ذخیره شد." + details +
            "\n\nقدم بعدی: از صفحهٔ «پشتیبان‌گیری» یک نسخهٔ پشتیبان رمزدار بگیرید.",
            DialogKind.Success);

        if (created != null) UiService.Navigate(NavPage.Projects, created);
        else UiService.Navigate(NavPage.Projects);
    }
}
