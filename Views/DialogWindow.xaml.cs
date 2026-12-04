using System.Windows;
using System.Windows.Media;
using SenKeyManager.Services;

namespace SenKeyManager.Views;

public partial class DialogWindow : Window
{
    private readonly DialogOptions _o;
    private string? _resultText;

    private DialogWindow(DialogOptions o)
    {
        _o = o;
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeService.ApplyTitleBar(this);

        Title = string.IsNullOrWhiteSpace(o.Title) ? "SEN Key Manager" : o.Title;
        TitleText.Text = o.Title;
        MessageText.Text = o.Message;
        MessageScroll.Visibility = string.IsNullOrWhiteSpace(o.Message) ? Visibility.Collapsed : Visibility.Visible;

        // رنگ و آیکون بر اساس نوع پیام
        var (glyph, fg, bg) = o.Kind switch
        {
            DialogKind.Success => ("\uE73E", "SuccessBrush", "SuccessSoftBrush"),
            DialogKind.Warning => ("\uE7BA", "WarningBrush", "WarningSoftBrush"),
            DialogKind.Danger => ("\uE783", "DangerBrush", "DangerSoftBrush"),
            DialogKind.Question => ("\uE897", "AccentBrush", "AccentSoftBrush"),
            _ => ("\uE946", "AccentBrush", "AccentSoftBrush")
        };
        IconText.Text = glyph;
        IconText.Foreground = (Brush)FindResource(fg);
        IconBox.Background = (Brush)FindResource(bg);

        // دکمه‌ها
        OkButton.Content = o.OkText;
        if (o.Kind == DialogKind.Danger)
            OkButton.Style = (Style)FindResource("DangerButton");

        if (o.CancelText == null)
        {
            CancelButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            CancelButton.Content = o.CancelText;
        }

        // ورودی
        if (o.Input != InputMode.None)
        {
            InputPanel.Visibility = Visibility.Visible;
            InputLabel.Text = o.InputLabel ?? "";
            InputLabel.Visibility = string.IsNullOrWhiteSpace(o.InputLabel) ? Visibility.Collapsed : Visibility.Visible;

            if (o.Input == InputMode.Password)
            {
                InputText.Visibility = Visibility.Collapsed;
            }
            else
            {
                InputPassword.Visibility = Visibility.Collapsed;
                InputText.FlowDirection = o.Ltr ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
                InputText.Text = o.InitialText ?? "";
            }
        }

        // در پیام‌های خطرناک بدون ورودی، Enter نباید به‌اشتباه تأیید کند
        if (o.Kind == DialogKind.Danger && o.Input == InputMode.None && o.CancelText != null)
        {
            OkButton.IsDefault = false;
            CancelButton.IsDefault = true;
        }

        UpdateOk();

        Loaded += (_, _) =>
        {
            if (_o.Input == InputMode.Password) InputPassword.Focus();
            else if (_o.Input == InputMode.Text) { InputText.Focus(); InputText.SelectAll(); }
            else if (_o.Kind == DialogKind.Danger && _o.CancelText != null) CancelButton.Focus();
            else OkButton.Focus();
        };
    }

    /// <summary>نمایش پنجره‌ی گفتگو. خروجی: تأیید شد یا نه، و متن واردشده (در صورت وجود ورودی).</summary>
    public static (bool Ok, string? Text) Show(DialogOptions options)
    {
        var w = new DialogWindow(options);
        var owner = UiService.Owner;
        if (owner != null && owner.IsVisible && !ReferenceEquals(owner, w))
            w.Owner = owner;
        else
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var ok = w.ShowDialog() == true;
        return (ok, ok ? w._resultText : null);
    }

    private string CurrentInput() =>
        _o.Input == InputMode.Password ? InputPassword.Password : InputText.Text;

    private void UpdateOk()
    {
        var enabled = true;
        if (_o.Input != InputMode.None)
        {
            var text = CurrentInput();
            if (_o.RequiredInput != null)
                enabled = string.Equals(text.Trim(), _o.RequiredInput, StringComparison.Ordinal);
            else if (!_o.AllowEmpty)
                enabled = _o.Input == InputMode.Password ? text.Length > 0 : text.Trim().Length > 0;
        }
        OkButton.IsEnabled = enabled;
    }

    private void Input_Changed(object sender, RoutedEventArgs e) => UpdateOk();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!OkButton.IsEnabled) return;

        if (_o.Input == InputMode.Password) _resultText = InputPassword.Password;
        else if (_o.Input == InputMode.Text) _resultText = InputText.Text.Trim();
        else _resultText = null;

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
