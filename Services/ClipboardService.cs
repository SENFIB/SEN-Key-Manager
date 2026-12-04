using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace SenKeyManager.Services;

public static class ClipboardService
{
    private static DispatcherTimer? _timer;
    private static byte[]? _pendingHash;

    /// <summary>کپی متن. اگر clearAfterSeconds داده نشود، از تنظیمات امنیتی خوانده می‌شود.</summary>
    public static void CopyText(string text, int? clearAfterSeconds = null)
    {
        var seconds = clearAfterSeconds ?? SettingsService.Current.ClipboardClearSeconds;

        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        // جلوگیری از ثبت در تاریخچه‌ی کلیپ‌بورد ویندوز و همگام‌سازی ابری
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(1)));
        data.SetData("CanIncludeClipboardContentInHistory", new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));

        SetWithRetry(data);

        CancelTimer();
        if (seconds > 0)
        {
            _pendingHash = HashOf(text);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            _timer.Tick += (_, _) => ClearPendingNow();
            _timer.Start();
        }
        else
        {
            _pendingHash = null;
        }
    }

    /// <summary>اگر هنوز مقدار کپی‌شده در کلیپ‌بورد باشد پاکش می‌کند. هنگام بستن برنامه هم صدا بزنید.</summary>
    public static void ClearPendingNow()
    {
        CancelTimer();
        var hash = _pendingHash;
        _pendingHash = null;
        if (hash == null) return;

        try
        {
            if (Clipboard.ContainsText() &&
                HashOf(Clipboard.GetText()).AsSpan().SequenceEqual(hash))
            {
                Clipboard.Clear();
            }
        }
        catch (ExternalException)
        {
            // کلیپ‌بورد در دسترس نبود؛ مشکلی نیست
        }
    }

    private static void SetWithRetry(DataObject data)
    {
        ExternalException? last = null;
        for (var i = 0; i < 6; i++)
        {
            try
            {
                Clipboard.SetDataObject(data, true);
                return;
            }
            catch (ExternalException ex)
            {
                last = ex;
                Thread.Sleep(80);
            }
        }
        throw new InvalidOperationException("دسترسی به کلیپ‌بورد ممکن نشد. دوباره تلاش کنید.", last);
    }

    private static void CancelTimer()
    {
        if (_timer != null)
        {
            _timer.Stop();
            _timer = null;
        }
    }

    private static byte[] HashOf(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));
}
