using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SenKeyManager.Models;
using SenKeyManager.Services;

namespace SenKeyManager.Views;

public partial class ProjectsPage : UserControl, INavigationAware, IDisposable
{
    private KeyRecord? _selected;
    private bool _revealed;
    private DateTime _hideAtUtc;
    private readonly DispatcherTimer _timer;

    public ProjectsPage()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += Timer_Tick;
        try { RefreshAll(); }
        catch (Exception ex) { AppLog.Error("Projects refresh", ex); }
    }

    public void OnNavigatedTo(object? parameter)
    {
        KeyRecord? target = parameter as KeyRecord;
        if (target == null && parameter is string s)
            target = KeyRepository.Current.Items.FirstOrDefault(k => Convert.ToString(k.Id) == s);

        if (target != null)
        {
            _selected = KeyRepository.Current.Find(target.Id) ?? target;
            ResetReveal();
            RefreshAll();
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= Timer_Tick;
    }

    // ---------- کمکی‌ها ----------

    private static string ToPersian(DateTime utc)
    {
        var l = utc.ToLocalTime();
        var pc = new PersianCalendar();
        return $"{pc.GetYear(l):0000}/{pc.GetMonth(l):00}/{pc.GetDayOfMonth(l):00}";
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

    private void GoCreate_Click(object sender, RoutedEventArgs e) => UiService.Navigate(NavPage.CreateKey);
    private void GoBackup_Click(object sender, RoutedEventArgs e) => UiService.Navigate(NavPage.Backup);

    // ---------- نمایش ----------

    private void RefreshAll()
    {
        var repo = KeyRepository.Current;
        var items = repo.Items.ToList();

        ReadOnlyAlert.Visibility = repo.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;

        if (_selected != null) _selected = repo.Find(_selected.Id);
        if (_selected == null && items.Count > 0)
        {
            _selected = items.OrderByDescending(x => x.CreatedUtc).First();
            ResetReveal();
        }

        bool any = items.Count > 0;
        EmptyCard.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        MainGrid.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

        RenderList(items);
        RenderDetail();
    }

    private void RenderList(List<KeyRecord> items)
    {
        ListPanel.Children.Clear();
        foreach (var k in items.OrderByDescending(x => x.CreatedUtc))
        {
            bool sel = _selected != null && Convert.ToString(_selected.Id) == Convert.ToString(k.Id);

            var b = new Border
            {
                Padding = new Thickness(14, 10, 14, 10),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = Cursors.Hand
            };
            b.SetResourceReference(Border.BackgroundProperty, sel ? "AccentSoftBrush" : "SurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, sel ? "AccentBrush" : "LineBrush");

            var sp = new StackPanel();

            var t1 = new TextBlock { Text = k.ProjectName, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            t1.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            sp.Children.Add(t1);

            var t2 = new TextBlock { Text = k.Alias, FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            t2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(t2);

            var t3 = new TextBlock { Text = k.CreatedPersianText, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
            t3.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(t3);

            b.Child = sp;
            var rec = k;
            b.MouseLeftButtonUp += (_, _) => SelectRecord(rec);
            ListPanel.Children.Add(b);
        }
    }

    private void SelectRecord(KeyRecord k)
    {
        if (_selected != null && Convert.ToString(_selected.Id) == Convert.ToString(k.Id)) return;
        _selected = k;
        ResetReveal();
        RefreshAll();
    }

    private void RenderDetail()
    {
        var r = _selected;
        DetailPanel.Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
        if (r == null)
        {
            _timer.Stop();
            return;
        }

        NameText.Text = r.ProjectName;
        AliasText.Text = r.Alias;
        CreatedText.Text = r.CreatedPersianText;
        ValidText.Text = r.ValidUntilPersianText;
        AlgText.Text = $"RSA {r.KeySize}  —  PKCS#12";
        SubjectText.Text = r.Subject;
        FingerprintText.Text = r.Sha256Fingerprint;
        WorkflowsBox.Text = string.Join(Environment.NewLine, r.LinkedWorkflows ?? new List<string>());
        NotesBox.Text = r.Notes ?? "";

        RenderSecrets();
        UpdateRevealUi();
    }

    // ---------- Secret ها ----------

    private void RenderSecrets()
    {
        SecretsPanel.Children.Clear();
        var r = _selected;
        if (r == null) return;

        foreach (var s in GitHubExportService.GetSecrets(r))
        {
            var item = s;
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var sp = new StackPanel();

            var name = new TextBlock { Text = item.Name, FontFamily = new System.Windows.Media.FontFamily("Consolas"), FontWeight = FontWeights.SemiBold, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left };
            name.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            sp.Children.Add(name);

            var desc = new TextBlock { Text = item.Description, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };
            desc.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(desc);

            string shown;
            if (item.IsSensitive && !_revealed)
            {
                shown = "••••••••••••••••••••";
            }
            else
            {
                shown = item.Value ?? "";
                if (shown.Length > 100) shown = shown.Substring(0, 100) + " …";
            }

            var valueBorder = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 7, 10, 7), BorderThickness = new Thickness(1) };
            valueBorder.SetResourceReference(Border.BackgroundProperty, "InputBrush");
            valueBorder.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            var value = new TextBlock
            {
                Text = shown,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FlowDirection = FlowDirection.LeftToRight,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            valueBorder.Child = value;
            sp.Children.Add(valueBorder);

            var copy = new Button
            {
                Content = "کپی",
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Bottom,
                MinWidth = 70
            };
            copy.Click += (_, _) => UiService.CopyToClipboard(item.Value ?? "", item.Name);
            Grid.SetColumn(copy, 1);

            grid.Children.Add(sp);
            grid.Children.Add(copy);
            SecretsPanel.Children.Add(grid);
        }
    }

    private void ResetReveal()
    {
        _revealed = !SettingsService.Current.MaskSecretsByDefault;
        ArmTimer();
    }

    private void ArmTimer()
    {
        int seconds = SettingsService.Current.AutoHideSecretsSeconds;
        if (_revealed && seconds > 0)
        {
            _hideAtUtc = DateTime.UtcNow.AddSeconds(seconds);
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
        UpdateRevealUi();
    }

    private void UpdateRevealUi()
    {
        ToggleSecretsButton.Content = _revealed ? "پنهان کردن مقادیر" : "نمایش مقادیر";
        if (_revealed && _timer.IsEnabled)
        {
            int left = Math.Max(0, (int)Math.Ceiling((_hideAtUtc - DateTime.UtcNow).TotalSeconds));
            AutoHideText.Text = $"پنهان‌سازی خودکار تا {left} ثانیهٔ دیگر";
        }
        else
        {
            AutoHideText.Text = "";
        }
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if ((_hideAtUtc - DateTime.UtcNow).TotalSeconds <= 0)
        {
            _revealed = false;
            _timer.Stop();
            RenderSecrets();
        }
        UpdateRevealUi();
    }

    private void ToggleSecrets_Click(object sender, RoutedEventArgs e)
    {
        _revealed = !_revealed;
        ArmTimer();
        RenderSecrets();
    }

    // ---------- عملیات ----------

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;

        string? name = UiService.PromptText(
            "تغییر نام نمایشی",
            "نام جدید پروژه را وارد کنید. فقط نام نمایشی عوض می‌شود؛ Alias و فایل کلید دست‌نخورده می‌مانند.",
            r.ProjectName, "ذخیره", "نام پروژه", false);

        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            KeyRepository.Current.Rename(r.Id, name.Trim());
            UiService.Toast("نام پروژه تغییر کرد.");
            RefreshAll();
        }
        catch (Exception ex) { Fail(ex, "rename"); }
    }

    private void TestKey_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;
        try
        {
            var info = KeyRepository.Verify(r);
            UiService.ShowMessage("تست موفق بود ✔",
                "فایل کلید سالم است، با رمز ذخیره‌شده باز شد و Alias درست است.\n\n" +
                $"Alias: {info.Alias}\n" +
                $"نوع: RSA {info.KeySize}  ({info.SignatureAlgorithm})\n" +
                $"اعتبار تا: {ToPersian(info.NotAfterUtc)}\n" +
                $"SHA-256:\n{info.Sha256Fingerprint}",
                DialogKind.Success);
        }
        catch (Exception ex)
        {
            AppLog.Error("test key", ex);
            string msg = ex is KeystoreException ? ex.Message : "خواندن کلید ناموفق بود.";
            UiService.ShowMessage("تست ناموفق ✖", msg, DialogKind.Danger);
        }
    }

    private void TestPassword_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;

        string? pw = UiService.PromptPassword(
            "تست رمز",
            "رمز Keystore را وارد کنید تا با فایل کلید آزمایش شود. رمز در هیچ‌جا ذخیره یا ثبت نمی‌شود.",
            "آزمایش", "رمز Keystore");
        if (string.IsNullOrEmpty(pw)) return;

        try
        {
            var info = KeystoreService.Inspect(r.KeystoreBytes, pw, pw, r.Alias);
            UiService.ShowMessage("رمز درست است ✔",
                $"این رمز فایل کلید را با موفقیت باز کرد.\nAlias: {info.Alias}", DialogKind.Success);
        }
        catch (Exception ex)
        {
            string msg = ex is KeystoreException
                ? "رمز اشتباه است یا فایل کلید با این رمز باز نمی‌شود.\n\n" + ex.Message
                : "آزمایش رمز ناموفق بود.";
            if (ex is not KeystoreException) AppLog.Error("test password", ex);
            UiService.ShowMessage("رمز نادرست ✖", msg, DialogKind.Danger);
        }
    }

    private void SaveMeta_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;

        var lines = WorkflowsBox.Text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        try
        {
            KeyRepository.Current.UpdateLinkedWorkflows(r.Id, lines);
            KeyRepository.Current.UpdateNotes(r.Id, NotesBox.Text.Trim());
            UiService.Toast("ذخیره شد.");
            RefreshAll();
        }
        catch (Exception ex) { Fail(ex, "save meta"); }
    }

    private void SaveKeystore_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;
        try
        {
            string? path = UiService.PickSaveFile("ذخیرهٔ فایل کلید (Keystore)",
                GitHubExportService.SuggestedKeystoreFileName(r),
                "Android Keystore (*.jks)|*.jks|همهٔ فایل‌ها (*.*)|*.*", ".jks");
            if (string.IsNullOrEmpty(path)) return;

            GitHubExportService.SaveKeystoreFile(r, path);
            UiService.ShowMessage("ذخیره شد",
                "فایل کلید ذخیره شد و بایت‌به‌بایت با نسخهٔ داخل برنامه مقایسه شد:\n" + path +
                "\n\nاین فایل کلید خصوصی شماست؛ آن را در مخزن عمومی نگذارید و با کسی به اشتراک نگذارید.",
                DialogKind.Success);
        }
        catch (Exception ex) { Fail(ex, "save keystore"); }
    }

    private void SaveBase64_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;
        try
        {
            string suggested = Path.GetFileNameWithoutExtension(GitHubExportService.SuggestedKeystoreFileName(r)) + "-base64.txt";
            string? path = UiService.PickSaveFile("ذخیرهٔ Base64 کلید", suggested,
                "فایل متنی (*.txt)|*.txt|همهٔ فایل‌ها (*.*)|*.*", ".txt");
            if (string.IsNullOrEmpty(path)) return;

            File.WriteAllText(path, GitHubExportService.GetKeystoreBase64(r), new UTF8Encoding(false));
            UiService.ShowMessage("ذخیره شد",
                "Base64 در این فایل ذخیره شد:\n" + path +
                "\n\nمحتوای این فایل معادل خود کلید خصوصی است؛ بعد از استفاده آن را پاک کنید یا امن نگه دارید.",
                DialogKind.Success);
        }
        catch (Exception ex) { Fail(ex, "save base64"); }
    }

    private void SaveGuide_Click(object sender, RoutedEventArgs e) => ExportGuide(false);

    private void SaveGuideWithValues_Click(object sender, RoutedEventArgs e)
    {
        bool ok = UiService.Confirm("فایل راهنما همراه رمزها",
            "این فایل شامل رمزها و Base64 کلید خواهد بود، یعنی هر کسی آن را ببیند می‌تواند با کلید شما برنامه امضا کند.\n\nفقط اگر لازم است ادامه دهید و فایل را امن نگه دارید.",
            "می‌دانم، ذخیره کن", "انصراف", DialogKind.Warning);
        if (ok) ExportGuide(true);
    }

    private void ExportGuide(bool includeValues)
    {
        var r = _selected;
        if (r == null) return;
        try
        {
            string? path = UiService.PickSaveFile("ذخیرهٔ فایل راهنما",
                GitHubExportService.SuggestedGuideFileName(r),
                "فایل متنی (*.txt)|*.txt|همهٔ فایل‌ها (*.*)|*.*", ".txt");
            if (string.IsNullOrEmpty(path)) return;

            GitHubExportService.SaveGuideFile(r, path, includeValues);
            UiService.Toast(includeValues ? "راهنما همراه مقادیر ذخیره شد (امن نگه دارید)." : "فایل راهنما ذخیره شد.",
                includeValues ? ToastKind.Warning : ToastKind.Success);
        }
        catch (Exception ex) { Fail(ex, "save guide"); }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var r = _selected;
        if (r == null) return;

        DateTime? last = SettingsService.Current.LastBackupUtc;
        bool hasBackup = last.HasValue && last.Value.Year > 2000;

        string msg = $"کلید «{r.ProjectName}» برای همیشه حذف می‌شود.\n\n" +
                     "اگر از آن پشتیبان یا فایل خروجی ندارید، دیگر نمی‌توانید نسخهٔ جدید همان برنامه را با همان امضا منتشر کنید و به‌روزرسانی برای کاربران ممکن نخواهد بود.\n" +
                     (hasBackup ? "" : "\nتوجه: شما هنوز هیچ پشتیبانی نگرفته‌اید!\n") +
                     "\nبرای تأیید، نام پروژه را دقیقاً تایپ کنید.";

        if (!UiService.ConfirmDanger("حذف دائمی کلید", msg, "حذف دائمی", r.ProjectName)) return;

        try
        {
            KeyRepository.Current.Delete(r.Id, true);
            _selected = null;
            UiService.Toast("کلید حذف شد.", ToastKind.Warning);
            RefreshAll();
        }
        catch (Exception ex) { Fail(ex, "delete key"); }
    }
}
