using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace SENKeyManager;

/// کادر رمز با دکمه نمایش/مخفی‌کردن
public class SecretBox : Grid
{
    readonly PasswordBox pb = new();
    readonly TextBox tb = new() { Visibility = Visibility.Collapsed };
    readonly ToggleButton eye = new() { Content = "👁", Margin = new Thickness(8, 0, 0, 0) };

    public SecretBox()
    {
        FlowDirection = FlowDirection.LeftToRight;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        pb.Style = (Style)Application.Current.FindResource(typeof(PasswordBox));
        tb.Style = (Style)Application.Current.FindResource(typeof(TextBox));
        eye.Style = (Style)Application.Current.FindResource("EyeToggle");

        SetColumn(pb, 0); SetColumn(tb, 0); SetColumn(eye, 1);
        Children.Add(pb); Children.Add(tb); Children.Add(eye);

        eye.Checked += (_, _) => { tb.Text = pb.Password; tb.Visibility = Visibility.Visible; pb.Visibility = Visibility.Collapsed; };
        eye.Unchecked += (_, _) => { pb.Password = tb.Text; pb.Visibility = Visibility.Visible; tb.Visibility = Visibility.Collapsed; };
    }

    public string Password
    {
        get => tb.Visibility == Visibility.Visible ? tb.Text : pb.Password;
        set { pb.Password = value; tb.Text = value; }
    }

    public void FocusInput()
    {
        if (tb.Visibility == Visibility.Visible) tb.Focus(); else pb.Focus();
    }
}

/// پنجره‌ی ورودی (متن یا رمز) که با کد ساخته می‌شود
public sealed class PromptWindow : Window
{
    public string? Result { get; private set; }

    readonly TextBox? tb;
    readonly SecretBox? s1, s2;
    readonly TextBlock err = new() { Foreground = System.Windows.Media.Brushes.IndianRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    readonly bool isPwd, needConfirm;
    readonly int minLen;

    public PromptWindow(Window? owner, string title, string message, string? initial, bool password, bool confirm, int minLen)
    {
        isPwd = password; needConfirm = confirm; this.minLen = minLen;
        Title = title;
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Tahoma");
        FontSize = 14;
        Width = 500;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        SetResourceReference(BackgroundProperty, "BgBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");

        if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });

        if (password)
        {
            s1 = new SecretBox();
            panel.Children.Add(s1);
            if (confirm)
            {
                panel.Children.Add(new TextBlock { Text = "تکرار رمز:", Margin = new Thickness(0, 12, 0, 6) });
                s2 = new SecretBox();
                panel.Children.Add(s2);
            }
        }
        else
        {
            tb = new TextBox { Text = initial ?? "" };
            panel.Children.Add(tb);
        }
        panel.Children.Add(err);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
        var ok = new Button { Content = "تأیید", IsDefault = true, MinWidth = 100, Margin = new Thickness(0, 0, 0, 0) };
        ok.Style = (Style)FindResource("AccentButton");
        var cancel = new Button { Content = "انصراف", IsCancel = true, MinWidth = 100, Margin = new Thickness(10, 0, 0, 0) };
        ok.Click += OnOk;
        row.Children.Add(ok); row.Children.Add(cancel);
        panel.Children.Add(row);
        Content = panel;

        Loaded += (_, _) => { if (tb != null) { tb.Focus(); tb.SelectAll(); } else s1?.FocusInput(); };
    }

    void OnOk(object sender, RoutedEventArgs e)
    {
        if (isPwd)
        {
            var p = s1!.Password;
            if (p.Length < minLen) { err.Text = $"رمز باید حداقل {minLen} کاراکتر باشد."; return; }
            if (needConfirm && p != s2!.Password) { err.Text = "تکرار رمز با رمز اول یکی نیست."; return; }
            Result = p;
        }
        else Result = tb!.Text;
        DialogResult = true;
    }
}

public static class Dialogs
{
    static MessageBoxResult Show(Window? owner, string msg, string title, MessageBoxButton b, MessageBoxImage i, MessageBoxResult def)
    {
        var o = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;
        owner ??= Application.Current?.MainWindow;
        if (owner != null && owner.IsVisible) return MessageBox.Show(owner, msg, title, b, i, def, o);
        return MessageBox.Show(msg, title, b, i, def, o);
    }

    public static void Info(Window? owner, string msg) =>
        Show(owner, msg, "SEN Key Manager", MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK);

    public static void Warn(Window? owner, string msg) =>
        Show(owner, msg, "SEN Key Manager", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);

    public static void Error(Window? owner, string msg) =>
        Show(owner, msg, "SEN Key Manager", MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK);

    public static bool Confirm(Window? owner, string msg) =>
        Show(owner, msg, "SEN Key Manager", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static MessageBoxResult YesNoCancel(Window? owner, string msg) =>
        Show(owner, msg, "SEN Key Manager", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);

    public static string? PromptText(Window? owner, string title, string message, string? initial)
    {
        var w = new PromptWindow(owner, title, message, initial, false, false, 0);
        return w.ShowDialog() == true ? w.Result : null;
    }

    public static string? PromptPassword(Window? owner, string title, string message, bool confirm, int minLen)
    {
        var w = new PromptWindow(owner, title, message, null, true, confirm, minLen);
        return w.ShowDialog() == true ? w.Result : null;
    }
}
