using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SenKeyManager.Models;

namespace SenKeyManager.Services;

/// <summary>تعویض تم تاریک/روشن و هماهنگ‌کردن نوار عنوان ویندوز با تم.</summary>
public static class ThemeService
{
    private const int ThemeDictionaryIndex = 0; // اولین دیکشنری در App.xaml
    private static AppTheme? _applied;
    private static bool _hooked;

    public static AppTheme Applied => _applied ?? AppTheme.Dark;

    public static void Initialize()
    {
        if (!_hooked)
        {
            SettingsService.Changed += (_, _) => Apply(SettingsService.Current.Theme);
            _hooked = true;
        }
        Apply(SettingsService.Current.Theme);
    }

    public static void Apply(AppTheme theme)
    {
        if (_applied == theme) return;
        var app = Application.Current;
        if (app == null) return;

        var source = theme == AppTheme.Dark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml";
        app.Resources.MergedDictionaries[ThemeDictionaryIndex] =
            new ResourceDictionary { Source = new Uri(source, UriKind.Relative) };
        _applied = theme;

        foreach (Window w in app.Windows) ApplyTitleBar(w);
    }

    /// <summary>تغییر تم و ذخیره‌ی انتخاب کاربر.</summary>
    public static void Toggle()
    {
        SettingsService.Current.Theme = Applied == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        SettingsService.Save();
        Apply(SettingsService.Current.Theme);
    }

    /// <summary>نوار عنوان تیره/روشن (Windows 10 نسخه‌ی 1903 به بعد و Windows 11).</summary>
    public static void ApplyTitleBar(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            var dark = Applied == AppTheme.Dark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
        }
        catch
        {
            // اگر ویندوز پشتیبانی نکند، فقط ظاهر نوار عنوان عوض نمی‌شود
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
