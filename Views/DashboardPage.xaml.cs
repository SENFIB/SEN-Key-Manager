using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SenKeyManager.Models;
using SenKeyManager.Services;

namespace SenKeyManager.Views;

public partial class DashboardPage : UserControl, IDisposable
{
    public DashboardPage()
    {
        InitializeComponent();
        try { Refresh(); }
        catch (Exception ex) { AppLog.Error("Dashboard refresh", ex); }
    }

    public void Dispose() { }

    private static string ToPersian(DateTime utc)
    {
        var l = utc.ToLocalTime();
        var pc = new PersianCalendar();
        return $"{pc.GetYear(l):0000}/{pc.GetMonth(l):00}/{pc.GetDayOfMonth(l):00}  {l:HH:mm}";
    }

    private void Refresh()
    {
        var repo = KeyRepository.Current;
        var items = repo.Items.ToList();

        KeyCountText.Text = items.Count.ToString();
        WorkflowCountText.Text = items.Sum(k => k.LinkedWorkflows?.Count ?? 0).ToString();

        if (repo.IsReadOnly)
        {
            StorageText.Text = "فقط‌خواندنی (مشکل در فایل)";
            ReadOnlyAlert.Visibility = Visibility.Visible;
            var err = repo.LoadError?.ToString();
            ReadOnlyAlertText.Text = "فایل ذخیرهٔ کلیدها خوانده نشد، بنابراین برای جلوگیری از آسیب، برنامه در حالت فقط‌خواندنی است و چیزی تغییر نمی‌کند. "
                                     + (string.IsNullOrWhiteSpace(err) ? "" : "\n" + err);
        }
        else
        {
            StorageText.Text = "فعال و رمزنگاری‌شده (DPAPI)";
        }

        DateTime? last = SettingsService.Current.LastBackupUtc;
        bool hasBackup = last.HasValue && last.Value.Year > 2000;
        LastBackupText.Text = hasBackup ? ToPersian(last!.Value) : "هنوز پشتیبان نگرفته‌اید";

        if (items.Count > 0)
        {
            int reminder = SettingsService.Current.BackupReminderDays;
            if (!hasBackup)
            {
                BackupAlert.Visibility = Visibility.Visible;
                BackupAlertText.Text = "شما کلید دارید ولی هنوز هیچ پشتیبانی نگرفته‌اید! اگر ویندوز را عوض کنید یا فایل‌ها پاک شوند، کلیدها برای همیشه از دست می‌روند. از صفحهٔ «پشتیبان‌گیری» همین الان یک نسخه بگیرید.";
            }
            else if (reminder > 0 && (DateTime.UtcNow - last!.Value).TotalDays >= reminder)
            {
                int days = (int)(DateTime.UtcNow - last.Value).TotalDays;
                BackupAlert.Visibility = Visibility.Visible;
                BackupAlertText.Text = $"آخرین پشتیبان شما {days} روز پیش بوده است. پیشنهاد می‌شود پشتیبان تازه‌ای بگیرید.";
            }
        }

        RecentPanel.Children.Clear();
        var recent = items.OrderByDescending(k => k.CreatedUtc).Take(5).ToList();
        EmptyRecentText.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var k in recent)
        {
            var border = new Border
            {
                Padding = new Thickness(14, 10, 14, 10),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = Cursors.Hand
            };
            border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var sp = new StackPanel();
            var name = new TextBlock { Text = k.ProjectName, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var sub = new TextBlock
            {
                Text = $"{k.Alias}  •  {k.CreatedPersianText}",
                FontSize = 12,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            sp.Children.Add(name);
            sp.Children.Add(sub);

            var open = new TextBlock { Text = "باز کردن", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            open.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            Grid.SetColumn(open, 1);

            grid.Children.Add(sp);
            grid.Children.Add(open);
            border.Child = grid;

            var rec = k;
            border.MouseLeftButtonUp += (_, _) => UiService.Navigate(NavPage.Projects, rec);
            RecentPanel.Children.Add(border);
        }
    }

    private void GoCreate_Click(object sender, RoutedEventArgs e) => UiService.Navigate(NavPage.CreateKey);
    private void GoProjects_Click(object sender, RoutedEventArgs e) => UiService.Navigate(NavPage.Projects);
    private void GoBackup_Click(object sender, RoutedEventArgs e) => UiService.Navigate(NavPage.Backup);
    private void GoSecurity_Click(object sender, RoutedEventArgs e) => UiService.Navigate(NavPage.Security);
}
