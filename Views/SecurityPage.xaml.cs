using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SenKeyManager.Models;
using SenKeyManager.Services;

namespace SenKeyManager.Views;

public partial class SecurityPage : UserControl, IDisposable
{
    private bool _loading = true;

    public SecurityPage()
    {
        InitializeComponent();

        var st = SettingsService.Current;
        Fill(ClipboardCombo, new[] { 10, 15, 30, 60, 120 }, st.ClipboardClearSeconds, v => $"{v} ثانیه");
        Fill(AutoHideCombo, new[] { 15, 30, 60, 120, 300 }, st.AutoHideSecretsSeconds, v => v >= 60 ? $"{v / 60.0:0.#} دقیقه" : $"{v} ثانیه");
        Fill(ReminderCombo, new[] { 7, 14, 30, 60, 90 }, st.BackupReminderDays, v => $"هر {v} روز");
        ThemeCombo.SelectedIndex = st.Theme == AppTheme.Light ? 1 : 0;
        MaskCheck.IsChecked = st.MaskSecretsByDefault;

        PathText.Text = AppPaths.DataDir;

        AddInfo("رمزنگاری با DPAPI ویندوز",
            "همهٔ کلیدها و رمزها با Windows DPAPI (حساب کاربری فعلی ویندوز) رمزنگاری و ذخیره می‌شوند و فقط روی همین کامپیوتر و برای همین کاربر قابل خواندن‌اند. برای انتقال به کامپیوتر دیگر از پشتیبان رمزدار استفاده کنید.");
        AddInfo("کاملاً آفلاین",
            "برنامه هیچ اتصال اینترنتی برقرار نمی‌کند و هیچ داده‌ای ارسال نمی‌شود. چیزی هم خودکار در GitHub منتشر نمی‌شود؛ مقادیر را خودتان کپی می‌کنید.");
        AddInfo("رمز در لاگ ثبت نمی‌شود",
            "فایل گزارش (app.log) فقط رویدادها و خطاهای فنی را نگه می‌دارد؛ هیچ رمز، کلید یا Secret در آن نوشته نمی‌شود.");
        AddInfo("بدون فایل موقت برای کلید خصوصی",
            "کلید خصوصی به‌صورت موقت روی دیسک نوشته نمی‌شود؛ فایل کلید فقط وقتی ساخته می‌شود که خودتان «ذخیره» را بزنید.");
        AddInfo("کلیپ‌بورد امن‌تر",
            "مقادیر کپی‌شده از تاریخچهٔ Win+V و همگام‌سازی ابری کلیپ‌بورد مستثنا می‌شوند و بعد از زمان تعیین‌شده (اگر کلیپ‌بورد تغییر نکرده باشد) پاک می‌شوند.");
        AddInfo("پشتیبان قوی",
            "فایل پشتیبان با AES-256-GCM و کلید مشتق‌شده از رمز شما (PBKDF2-SHA256 با ۶۰۰ هزار تکرار) رمزنگاری می‌شود.");
        AddInfo("جایگزینی بی‌صدا ممکن نیست",
            "کلید موجود هیچ‌وقت بدون اطلاع شما جایگزین نمی‌شود و قبل از حذف، تأیید با تایپ عبارت لازم است.");

        _loading = false;
    }

    public void Dispose() { }

    private static void Fill(ComboBox box, int[] values, int current, Func<int, string> label)
    {
        box.Items.Clear();
        var all = values.ToList();
        if (!all.Contains(current)) { all.Add(current); all.Sort(); }
        foreach (var v in all)
        {
            var item = new ComboBoxItem { Content = label(v), Tag = v };
            box.Items.Add(item);
            if (v == current) box.SelectedItem = item;
        }
    }

    private static bool TryGet(ComboBox box, out int value)
    {
        if ((box.SelectedItem as ComboBoxItem)?.Tag is int v) { value = v; return true; }
        value = 0;
        return false;
    }

    private void AddInfo(string title, string text)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };

        var t = new TextBlock { Text = "✔  " + title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");

        var d = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        d.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

        sp.Children.Add(t);
        sp.Children.Add(d);
        InfoPanel.Children.Add(sp);
    }

    private void Setting_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        ApplyAndSave();
    }

    private void Mask_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ApplyAndSave();
    }

    private void ApplyAndSave()
    {
        try
        {
            var st = SettingsService.Current;

            if (TryGet(ClipboardCombo, out var a)) st.ClipboardClearSeconds = a;
            if (TryGet(AutoHideCombo, out var b)) st.AutoHideSecretsSeconds = b;
            if (TryGet(ReminderCombo, out var c)) st.BackupReminderDays = c;
            st.MaskSecretsByDefault = MaskCheck.IsChecked == true;

            var theme = ThemeCombo.SelectedIndex == 1 ? AppTheme.Light : AppTheme.Dark;
            if (st.Theme != theme)
            {
                st.Theme = theme;
                ThemeService.Apply(theme);
            }

            SettingsService.Save();
        }
        catch (Exception ex)
        {
            AppLog.Error("save settings", ex);
            UiService.ShowError("ذخیرهٔ تنظیمات ناموفق بود.");
        }
    }

    private void ClearClipboard_Click(object sender, RoutedEventArgs e)
    {
        ClipboardService.ClearPendingNow();
        UiService.Toast("کلیپ‌بورد پاک شد (اگر مقدار کپی‌شده از این برنامه بود).", ToastKind.Info);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!Directory.Exists(AppPaths.DataDir)) Directory.CreateDirectory(AppPaths.DataDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Error("open data folder", ex);
            UiService.ShowError("باز کردن پوشه ممکن نشد.");
        }
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(AppPaths.DataDir);
            UiService.Toast("مسیر کپی شد.", ToastKind.Info);
        }
        catch (Exception ex)
        {
            AppLog.Error("copy path", ex);
            UiService.ShowError("کپی مسیر ممکن نشد.");
        }
    }
}
