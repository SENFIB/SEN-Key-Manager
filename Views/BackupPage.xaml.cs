using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SenKeyManager.Models;
using SenKeyManager.Services;

namespace SenKeyManager.Views;

public partial class BackupPage : UserControl, IDisposable
{
    public BackupPage()
    {
        InitializeComponent();
        WarningText.Text = BackupService.LostKeyWarning;
        if (KeyRepository.Current.IsReadOnly) RestoreButton.IsEnabled = false;
        RefreshStatus();
    }

    public void Dispose()
    {
        BackupPwBox.Clear();
        BackupPwConfirmBox.Clear();
    }

    private static string ToPersian(DateTime utc)
    {
        var l = utc.ToLocalTime();
        var pc = new PersianCalendar();
        return $"{pc.GetYear(l):0000}/{pc.GetMonth(l):00}/{pc.GetDayOfMonth(l):00}  {l:HH:mm}";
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

    private void RefreshStatus()
    {
        int count = KeyRepository.Current.Items.Count();
        DateTime? last = SettingsService.Current.LastBackupUtc;
        bool has = last.HasValue && last.Value.Year > 2000;

        string text = $"تعداد کلیدهای داخل برنامه: {count}\n";
        if (has)
        {
            int days = (int)(DateTime.UtcNow - last!.Value).TotalDays;
            text += $"آخرین پشتیبان: {ToPersian(last.Value)}  ({days} روز پیش)";
        }
        else
        {
            text += "آخرین پشتیبان: هنوز پشتیبانی گرفته نشده است";
        }
        StatusText.Text = text;
    }

    private void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        var items = KeyRepository.Current.Items.ToList();
        if (items.Count == 0)
        {
            UiService.ShowMessage("پشتیبان‌گیری", "هنوز هیچ کلیدی در برنامه نیست که از آن پشتیبان بگیرید.", DialogKind.Info);
            return;
        }

        string pw = BackupPwBox.Password;
        string pw2 = BackupPwConfirmBox.Password;

        if (pw.Length < BackupService.MinPasswordLength)
        {
            UiService.ShowMessage("رمز پشتیبان", $"رمز پشتیبان باید حداقل {BackupService.MinPasswordLength} نویسه باشد.", DialogKind.Warning);
            BackupPwBox.Focus();
            return;
        }
        if (pw != pw2)
        {
            UiService.ShowMessage("رمز پشتیبان", "تکرار رمز با رمز پشتیبان یکسان نیست.", DialogKind.Warning);
            BackupPwConfirmBox.Focus();
            return;
        }

        bool ok = UiService.Confirm("رمز پشتیبان را یادداشت کرده‌اید؟",
            "این رمز هیچ‌جا ذخیره نمی‌شود و قابل بازیابی نیست. اگر آن را فراموش کنید، فایل پشتیبان قابل باز شدن نخواهد بود.\n\nرمز را جایی امن نوشته‌اید؟",
            "بله، ادامه بده", "انصراف", DialogKind.Warning);
        if (!ok) return;

        string suggested = $"SEN-Key-Manager-Backup-{DateTime.Now:yyyyMMdd-HHmm}{BackupService.FileExtension}";
        string? path = UiService.PickSaveFile("ذخیرهٔ فایل پشتیبان", suggested,
            "پشتیبان SEN (*.senbackup)|*.senbackup|همهٔ فایل‌ها (*.*)|*.*", BackupService.FileExtension);
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            CreateBackupButton.IsEnabled = false;
            BackupService.WriteBackupFile(path, items, pw);
        }
        catch (Exception ex)
        {
            Fail(ex, "write backup");
            return;
        }
        finally
        {
            Mouse.OverrideCursor = null;
            CreateBackupButton.IsEnabled = true;
        }

        BackupPwBox.Clear();
        BackupPwConfirmBox.Clear();
        RefreshStatus();

        UiService.ShowMessage("پشتیبان ساخته شد ✔",
            $"{items.Count} کلید در این فایل رمزنگاری و ذخیره شد و فایل پس از ساخت دوباره خوانده و بررسی شد:\n{path}\n\n" +
            "پیشنهاد: یک کپی از این فایل را در جای دیگری (فلش، فضای ابری شخصی) هم نگه دارید و رمز را جدا نگه دارید.",
            DialogKind.Success);
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var repo = KeyRepository.Current;
        if (repo.IsReadOnly)
        {
            UiService.ShowError("برنامه در حالت فقط‌خواندنی است و بازیابی ممکن نیست.");
            return;
        }

        string? path = UiService.PickOpenFile("انتخاب فایل پشتیبان",
            "پشتیبان SEN (*.senbackup)|*.senbackup|همهٔ فایل‌ها (*.*)|*.*");
        if (string.IsNullOrEmpty(path)) return;

        string? pw = UiService.PromptPassword("رمز پشتیبان",
            "رمزی را که هنگام ساخت این پشتیبان انتخاب کرده بودید وارد کنید.", "بازیابی", "رمز پشتیبان");
        if (string.IsNullOrEmpty(pw)) return;

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var res = BackupService.RestoreInto(repo, path, pw);
            Mouse.OverrideCursor = null;

            RefreshStatus();
            UiService.ShowMessage("بازیابی انجام شد",
                $"کلیدهای اضافه‌شده: {res.Added}\n" +
                $"ردشده (از قبل موجود بودند و جایگزین نشدند): {res.Skipped}\n" +
                $"نامعتبر: {res.Invalid}\n\n" +
                "برای اطمینان، در صفحهٔ «پروژه‌ها» دکمهٔ «تست خواندن کلید» را بزنید.",
                DialogKind.Success);
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;
            Fail(ex, "restore backup");
        }
    }
}
