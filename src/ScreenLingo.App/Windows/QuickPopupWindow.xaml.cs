using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Windows;

public partial class QuickPopupWindow : Window
{
    private readonly DipRect _workArea;
    private readonly Action _onDismissed;
    private readonly Action _onClipboardFallback;
    private readonly DispatcherTimer _feedbackTimer;

    private string _translation = string.Empty;
    private bool _dismissNotified;

    internal QuickPopupWindow(
        ScreenPoint cursorDip,
        DipRect workAreaDip,
        Action onDismissed,
        Action onClipboardFallback)
    {
        InitializeComponent();
        _workArea = workAreaDip;
        _onDismissed = onDismissed;
        _onClipboardFallback = onClipboardFallback;

        var bounds = PopupPositionCalculator.ComputeCursorPopupBounds(cursorDip, workAreaDip, requestedHeight: 168);
        Left = bounds.X;
        Top = bounds.Y;
        Width = bounds.Width;

        _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            FeedbackLabel.Text = string.Empty;
        };

        SizeChanged += (_, _) => ClampVerticalPosition();
        Closed += (_, _) => NotifyDismissed();
    }

    public void ShowLoading(string title, string meta, string message)
    {
        TitleLabel.Text = title;
        MetaLabel.Text = meta;
        LoadingLabel.Text = message;
        LoadingPanel.Visibility = Visibility.Visible;
        ResultPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        CopyButton.Visibility = Visibility.Collapsed;
        ClipboardFallbackButton.Visibility = Visibility.Collapsed;
        _translation = string.Empty;
        ClampVerticalPosition();
    }

    public void ShowResult(string title, string providerLabel, string translation, string sourceText)
    {
        TitleLabel.Text = title;
        MetaLabel.Text = providerLabel;
        _translation = translation;
        TranslationTextBox.Text = translation;

        if (!string.IsNullOrWhiteSpace(sourceText))
        {
            SourceTextBox.Text = sourceText;
            SourceExpander.Visibility = Visibility.Visible;
            SourceExpander.IsExpanded = false;
        }
        else
        {
            SourceExpander.Visibility = Visibility.Collapsed;
        }

        LoadingPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Collapsed;
        ResultPanel.Visibility = Visibility.Visible;
        CopyButton.Visibility = string.IsNullOrWhiteSpace(translation) ? Visibility.Collapsed : Visibility.Visible;
        ClipboardFallbackButton.Visibility = Visibility.Collapsed;
        ClampVerticalPosition();
    }

    public void ShowError(string title, string message, bool allowClipboardFallback)
    {
        TitleLabel.Text = title;
        MetaLabel.Text = "未完成";
        ErrorText.Text = message;
        LoadingPanel.Visibility = Visibility.Collapsed;
        ResultPanel.Visibility = Visibility.Collapsed;
        ErrorPanel.Visibility = Visibility.Visible;
        CopyButton.Visibility = Visibility.Collapsed;
        ClipboardFallbackButton.Visibility = allowClipboardFallback ? Visibility.Visible : Visibility.Collapsed;
        _translation = string.Empty;
        ClampVerticalPosition();
    }

    public void CloseSilently()
    {
        _dismissNotified = true;
        if (IsLoaded)
        {
            Close();
        }
    }

    private void NotifyDismissed()
    {
        if (_dismissNotified) return;
        _dismissNotified = true;
        _feedbackTimer.Stop();
        _onDismissed();
    }

    private void ClampVerticalPosition()
    {
        if (ActualHeight <= 0 || ActualWidth <= 0) return;
        var current = new DipRect(Left, Top, ActualWidth, ActualHeight);
        var clamped = DisplayGeometry.ClampToWorkArea(current, _workArea);
        Left = clamped.X;
        Top = clamped.Y;
    }

    private void CopyTranslation()
    {
        if (string.IsNullOrWhiteSpace(_translation)) return;
        try
        {
            System.Windows.Clipboard.SetText(_translation);
            FeedbackLabel.Text = "已复制译文";
            _feedbackTimer.Stop();
            _feedbackTimer.Start();
        }
        catch
        {
            FeedbackLabel.Text = "剪贴板忙，请重试";
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e) => CopyTranslation();

    private void ClipboardFallbackButton_Click(object sender, RoutedEventArgs e)
    {
        CloseSilently();
        _onClipboardFallback();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }

        if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (string.IsNullOrEmpty(TranslationTextBox.SelectedText) && string.IsNullOrEmpty(SourceTextBox.SelectedText))
            {
                e.Handled = true;
                CopyTranslation();
            }
        }
    }
}
