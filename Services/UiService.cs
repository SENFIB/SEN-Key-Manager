using System.Windows;
using Microsoft.Win32;
using SenKeyManager.Views;

namespace SenKeyManager.Services;

public enum NavPage { Dashboard, CreateKey, Projects, Backup, Security }
public enum ToastKind { Success, Info, Warning, Error }
public enum DialogKind { Info, Success, Warning, Danger, Question }
public enum InputMode { None, Text, Password }

/// <summary>اگر صفحه‌ای این رابط را پیاده کند، هنگام ورود با پارامتر صدا زده می‌شود.</summary>
public interface INavigationAware
{
    void OnNavigatedTo(object? parameter);
}

public sealed class DialogOptions
{
    public string Title { get; init; } = "";
    public string Message { get; init; } = "";
    public DialogKind Kind { get; init; } = DialogKind.Info;
    public string OkText { get; init; } = "تأیید";
    /// <summary>اگر null باشد دکمه‌ی انصراف نمایش داده نمی‌شود.</summary>
    public string? CancelText { get; init; } = "انصراف";

    public InputMode Input { get; init; } = InputMode.None;
    public string? InputLabel { get; init; }
    public string? InitialText { get; init; }
    /// <summary>فیلد متنی چپ‌چین (برای متن انگلیسی).</summary>
    public bool Ltr { get; init; }
    public bool AllowEmpty { get; init; }
    /// <summary>اگر مقدار داشته باشد، دکمه‌ی تأیید فقط وقتی فعال می‌شود که کاربر دقیقاً همین عبارت را تایپ کند.</summary>
    public string? RequiredInput { get; init; }
}

public static class UiService
{
    internal static Action<NavPage, object?>? NavigateHandler { get; set; }
    internal static Action<string, ToastKind>? ToastHandler { get; set; }

    /// <summary>پنجره‌ای که باید مالک پنجره‌های گفتگو باشد.</summary>
    public static Window? Owner =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible)
        ?? Application.Current?.MainWindow;

    // ───────────── ناوبری و اعلان ─────────────

    public static void Navigate(NavPage page, object? parameter = null) =>
        NavigateHandler?.Invoke(page, parameter);

    public static void Toast(string message, ToastKind kind = ToastKind.Success) =>
        ToastHandler?.Invoke(message, kind);

    // ───────────── پیام و تأیید ─────────────

    public static void ShowMessage(string title, string message, DialogKind kind = DialogKind.Info) =>
        DialogWindow.Show(new DialogOptions
        {
            Title = title, Message = message, Kind = kind, OkText = "متوجه شدم", CancelText = null
        });

    public static void ShowError(string message, string title = "خطا") =>
        ShowMessage(title, message, DialogKind.Danger);

    public static bool Confirm(string title, string message, string okText = "تأیید",
                               string cancelText = "انصراف", DialogKind kind = DialogKind.Question) =>
        DialogWindow.Show(new DialogOptions
        {
            Title = title, Message = message, Kind = kind, OkText = okText, CancelText = cancelText
        }).Ok;

    /// <summary>
    /// تأیید برای کارهای خطرناک (حذف و ...). دکمه‌ی پیش‌فرض «انصراف» است.
    /// اگر requiredPhrase داده شود، کاربر باید آن عبارت را تایپ کند.
    /// </summary>
    public static bool ConfirmDanger(string title, string message, string okText = "حذف دائمی",
                                     string? requiredPhrase = null) =>
        DialogWindow.Show(new DialogOptions
        {
            Title = title,
            Message = message,
            Kind = DialogKind.Danger,
            OkText = okText,
            Input = requiredPhrase == null ? InputMode.None : InputMode.Text,
            InputLabel = requiredPhrase == null ? null : $"برای ادامه عبارت «{requiredPhrase}» را دقیقاً تایپ کنید:",
            Ltr = false,
            RequiredInput = requiredPhrase
        }).Ok;

    /// <summary>دریافت یک متن از کاربر. اگر انصراف دهد null برمی‌گرداند.</summary>
    public static string? PromptText(string title, string message, string initial = "",
                                     string okText = "تأیید", string? label = null, bool ltr = false)
    {
        var r = DialogWindow.Show(new DialogOptions
        {
            Title = title, Message = message, Kind = DialogKind.Question, OkText = okText,
            Input = InputMode.Text, InputLabel = label, InitialText = initial, Ltr = ltr
        });
        return r.Ok ? r.Text : null;
    }

    /// <summary>دریافت رمز از کاربر. اگر انصراف دهد null برمی‌گرداند.</summary>
    public static string? PromptPassword(string title, string message, string okText = "تأیید",
                                         string? label = "رمز:")
    {
        var r = DialogWindow.Show(new DialogOptions
        {
            Title = title, Message = message, Kind = DialogKind.Question, OkText = okText,
            Input = InputMode.Password, InputLabel = label
        });
        return r.Ok ? r.Text : null;
    }

    // ───────────── انتخاب فایل ─────────────

    /// <summary>پنجره‌ی ذخیره‌ی فایل. اگر فایل وجود داشته باشد، ویندوز قبل از جایگزینی از کاربر می‌پرسد.</summary>
    public static string? PickSaveFile(string title, string suggestedName, string filter, string? defaultExt = null)
    {
        var dlg = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedName,
            Filter = filter,
            DefaultExt = defaultExt,
            AddExtension = defaultExt != null,
            OverwritePrompt = true
        };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    public static string? PickOpenFile(string title, string filter)
    {
        var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
            Multiselect = false
        };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    // ───────────── کلیپ‌بورد ─────────────

    /// <summary>کپی امن (با پاک‌شدن خودکار طبق تنظیمات) و نمایش اعلان.</summary>
    public static void CopyToClipboard(string value, string label)
    {
        try
        {
            ClipboardService.CopyText(value);
            var s = SettingsService.Current.ClipboardClearSeconds;
            Toast(s > 0
                ? $"{label} کپی شد (بعد از {s} ثانیه از کلیپ‌بورد پاک می‌شود)"
                : $"{label} کپی شد");
        }
        catch (Exception ex)
        {
            AppLog.Error("Clipboard", ex);
            Toast(ex.Message, ToastKind.Error);
        }
    }
}
