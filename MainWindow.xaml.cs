using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SenKeyManager.Models;
using SenKeyManager.Services;
using SenKeyManager.Views;

namespace SenKeyManager;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _toastTimer = new();
    private int _toastVersion;
    private bool _ready;
    private bool _navigating;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeService.ApplyTitleBar(this);

        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            HideToast(_toastVersion);
        };

        UiService.NavigateHandler = Navigate;
        UiService.ToastHandler = ShowToast;
        KeyRepository.Current.Changed += OnDataChanged;
        SettingsService.Changed += OnDataChanged;

        Closed += (_, _) =>
        {
            KeyRepository.Current.Changed -= OnDataChanged;
            SettingsService.Changed -= OnDataChanged;
            UiService.NavigateHandler = null;
            UiService.ToastHandler = null;
            (PageHost.Content as IDisposable)?.Dispose();
        };

        UpdateThemeButton();
        RefreshBanners();
        _ready = true;
        Navigate(NavPage.Dashboard);
    }

    // ───────────────────────── ناوبری ─────────────────────────

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || _navigating) return;
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse<NavPage>(tag, out var page))
            Navigate(page);
    }

    public void Navigate(NavPage page, object? parameter = null)
    {
        _navigating = true;
        try { NavButtonFor(page).IsChecked = true; }
        finally { _navigating = false; }

        (PageHost.Content as IDisposable)?.Dispose();

        UserControl view;
        try
        {
            view = page switch
            {
                NavPage.CreateKey => new CreateKeyPage(),
                NavPage.Projects => new ProjectsPage(),
                NavPage.Backup => new BackupPage(),
                NavPage.Security => new SecurityPage(),
                _ => new DashboardPage()
            };
        }
        catch (Exception ex)
        {
            AppLog.Error("Navigate " + page, ex);
            view = new UserControl
            {
                Content = new TextBlock
                {
                    Text = "خطا در بارگذاری صفحه: " + ex.Message,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = (Brush)FindResource("DangerBrush")
                }
            };
        }

        PageHost.Content = view;
        if (view is INavigationAware aware) aware.OnNavigatedTo(parameter);

        PageHost.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    }

    private RadioButton NavButtonFor(NavPage page) => page switch
    {
        NavPage.CreateKey => NavCreateKey,
        NavPage.Projects => NavProjects,
        NavPage.Backup => NavBackup,
        NavPage.Security => NavSecurity,
        _ => NavDashboard
    };

    // ───────────────────────── بنرها ─────────────────────────

    private void OnDataChanged(object? sender, EventArgs e)
    {
        RefreshBanners();
        UpdateThemeButton();
    }

    private void RefreshBanners()
    {
        var repo = KeyRepository.Current;

        // هشدار حالت فقط‌خواندنی
        ReadOnlyBanner.Visibility = repo.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        ReadOnlyText.Text = repo.LoadError ?? "";

        // یادآوری پشتیبان‌گیری
        var s = SettingsService.Current;
        var show = false;
        var text = "";

        if (!repo.IsReadOnly && repo.Items.Count > 0 && s.BackupReminderDays > 0)
        {
            if (s.LastBackupUtc is null)
            {
                show = true;
                text = "هنوز از کلیدهای خود نسخه‌ی پشتیبان نگرفته‌اید. گم شدن کلید امضا جبران‌ناپذیر است.";
            }
            else
            {
                var last = s.LastBackupUtc.Value;
                var days = (int)(DateTime.UtcNow - last).TotalDays;

                if (repo.Items.Any(k => k.CreatedUtc > last))
                {
                    show = true;
                    text = "بعد از آخرین پشتیبان‌گیری کلید جدیدی ساخته شده است و هنوز پشتیبان ندارد.";
                }
                else if (days >= s.BackupReminderDays)
                {
                    show = true;
                    text = $"آخرین پشتیبان‌گیری {days} روز پیش بوده است. بهتر است نسخه‌ی تازه‌ای تهیه کنید.";
                }
            }
        }

        BackupBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        BackupBannerText.Text = text;
    }

    private void BackupBanner_Click(object sender, RoutedEventArgs e) => Navigate(NavPage.Backup);

    // ───────────────────────── تم ─────────────────────────

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ThemeService.Toggle();
        UpdateThemeButton();
    }

    private void UpdateThemeButton()
    {
        var dark = ThemeService.Applied == AppTheme.Dark;
        ThemeText.Text = dark ? "تم روشن" : "تم تاریک";
        ThemeIcon.Text = dark ? "\uE706" : "\uE708";
    }

    // ───────────────────────── اعلان (Toast) ─────────────────────────

    private void ShowToast(string message, ToastKind kind)
    {
        var (glyph, brushKey) = kind switch
        {
            ToastKind.Success => ("\uE73E", "SuccessBrush"),
            ToastKind.Warning => ("\uE7BA", "WarningBrush"),
            ToastKind.Error => ("\uE783", "DangerBrush"),
            _ => ("\uE946", "AccentBrush")
        };

        ToastIcon.Text = glyph;
        ToastIcon.Foreground = (Brush)FindResource(brushKey);
        ToastText.Text = message;

        _toastVersion++;
        ToastBorder.Visibility = Visibility.Visible;
        ToastBorder.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));

        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(kind == ToastKind.Error ? 7 : 3.8);
        _toastTimer.Start();
    }

    private void HideToast(int version)
    {
        if (version != _toastVersion) return;

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (version == _toastVersion) ToastBorder.Visibility = Visibility.Collapsed;
        };
        ToastBorder.BeginAnimation(OpacityProperty, fade);
    }
}
