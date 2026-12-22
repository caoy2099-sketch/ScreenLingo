using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Windows;

internal enum CaptureOutcomeKind
{
    Cancelled,
    RegionSelected,
    FullscreenRequested
}

internal sealed record CaptureOutcome(CaptureOutcomeKind Kind, DipRect ViewportRect = default);

public partial class CaptureSelectionWindow : Window
{
    private readonly DisplayMonitorInfo _monitor;
    private readonly TaskCompletionSource<CaptureOutcome> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private System.Windows.Point? _dragStart;
    private DipRect? _keyboardRect;
    private bool _completed;

    internal CaptureSelectionWindow(BitmapSource frozenImage, DisplayMonitorInfo monitor)
    {
        InitializeComponent();
        _monitor = monitor;

        var dipBounds = monitor.DipBounds;
        Left = dipBounds.X;
        Top = dipBounds.Y;
        Width = dipBounds.Width;
        Height = dipBounds.Height;

        ScreenImage.Source = frozenImage;
        FullScreenRectGeometry.Rect = new Rect(0, 0, dipBounds.Width, dipBounds.Height);

        Loaded += (_, _) =>
        {
            Activate();
            Focus();
        };

        Closed += (_, _) => Finish(new CaptureOutcome(CaptureOutcomeKind.Cancelled));
    }

    internal Task<CaptureOutcome> WaitForSelectionAsync() => _completion.Task;

    public void CancelCapture()
    {
        Finish(new CaptureOutcome(CaptureOutcomeKind.Cancelled));
        if (IsLoaded)
        {
            Close();
        }
    }

    private void Finish(CaptureOutcome outcome)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _completion.TrySetResult(outcome);
    }

    private void UpdateSelectionVisual(DipRect rect)
    {
        SelectionCutoutGeometry.Rect = new Rect(rect.X, rect.Y, rect.Width, rect.Height);
        SelectionBox.Visibility = Visibility.Visible;
        Canvas.SetLeft(SelectionBox, rect.X);
        Canvas.SetTop(SelectionBox, rect.Y);
        SelectionBox.Width = rect.Width;
        SelectionBox.Height = rect.Height;

        SizeBadge.Visibility = Visibility.Visible;
        SizeLabel.Text = $"{Math.Round(rect.Width)} × {Math.Round(rect.Height)}";
        double badgeX = Math.Clamp(rect.X, 6, Math.Max(6, ActualWidth - 110));
        double badgeY = rect.Y >= 32 ? rect.Y - 28 : Math.Min(ActualHeight - 28, rect.Bottom + 6);
        Canvas.SetLeft(SizeBadge, badgeX);
        Canvas.SetTop(SizeBadge, badgeY);
    }

    private void HideGuides()
    {
        GuideHorizontal.Visibility = Visibility.Collapsed;
        GuideVertical.Visibility = Visibility.Collapsed;
    }

    private void RootCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _keyboardRect = null;
        _dragStart = e.GetPosition(RootCanvas);
        RootCanvas.CaptureMouse();
        HideGuides();
        UpdateSelectionVisual(new DipRect(_dragStart.Value.X, _dragStart.Value.Y, 0, 0));
    }

    private void RootCanvas_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        var pt = e.GetPosition(RootCanvas);
        double clampedX = Math.Clamp(pt.X, 0, ActualWidth);
        double clampedY = Math.Clamp(pt.Y, 0, ActualHeight);

        if (_dragStart.HasValue)
        {
            double x = Math.Min(_dragStart.Value.X, clampedX);
            double y = Math.Min(_dragStart.Value.Y, clampedY);
            double w = Math.Abs(clampedX - _dragStart.Value.X);
            double h = Math.Abs(clampedY - _dragStart.Value.Y);
            UpdateSelectionVisual(new DipRect(x, y, w, h));
            return;
        }

        GuideHorizontal.Visibility = Visibility.Visible;
        GuideVertical.Visibility = Visibility.Visible;
        GuideHorizontal.X1 = 0;
        GuideHorizontal.X2 = ActualWidth;
        GuideHorizontal.Y1 = clampedY;
        GuideHorizontal.Y2 = clampedY;

        GuideVertical.Y1 = 0;
        GuideVertical.Y2 = ActualHeight;
        GuideVertical.X1 = clampedX;
        GuideVertical.X2 = clampedX;
    }

    private void RootCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragStart.HasValue)
        {
            return;
        }

        var start = _dragStart.Value;
        _dragStart = null;
        RootCanvas.ReleaseMouseCapture();

        var end = e.GetPosition(RootCanvas);
        TryCompleteRect(start.X, start.Y, end.X - start.X, end.Y - start.Y);
    }

    private void RootCanvas_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        CancelCapture();
    }

    private void HintBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
    }

    private void FullscreenButton_Click(object sender, RoutedEventArgs e)
    {
        Finish(new CaptureOutcome(CaptureOutcomeKind.FullscreenRequested));
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        CancelCapture();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelCapture();
            return;
        }

        if (e.Key == Key.Space)
        {
            e.Handled = true;
            Finish(new CaptureOutcome(CaptureOutcomeKind.FullscreenRequested));
            Close();
            return;
        }

        if (e.Key == Key.K)
        {
            e.Handled = true;
            double w = Math.Min(ActualWidth, Math.Max(140, ActualWidth * 0.45));
            double h = Math.Min(ActualHeight, Math.Max(90, ActualHeight * 0.32));
            _keyboardRect = new DipRect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
            HideGuides();
            UpdateSelectionVisual(_keyboardRect.Value);
            return;
        }

        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            e.Handled = true;
            if (!_keyboardRect.HasValue)
            {
                double w = Math.Min(ActualWidth, Math.Max(140, ActualWidth * 0.45));
                double h = Math.Min(ActualHeight, Math.Max(90, ActualHeight * 0.32));
                _keyboardRect = new DipRect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
            }

            var rect = _keyboardRect.Value;
            double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 1 : 12;
            bool resize = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            double dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0;
            double dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0;

            rect = resize
                ? rect with
                {
                    Width = Math.Clamp(rect.Width + dx, DisplayGeometry.MinSelectionDipSize, ActualWidth - rect.X),
                    Height = Math.Clamp(rect.Height + dy, DisplayGeometry.MinSelectionDipSize, ActualHeight - rect.Y)
                }
                : rect with
                {
                    X = Math.Clamp(rect.X + dx, 0, ActualWidth - rect.Width),
                    Y = Math.Clamp(rect.Y + dy, 0, ActualHeight - rect.Height)
                };

            _keyboardRect = rect;
            HideGuides();
            UpdateSelectionVisual(rect);
            return;
        }

        if (e.Key == Key.Enter && _keyboardRect.HasValue)
        {
            e.Handled = true;
            var r = _keyboardRect.Value;
            TryCompleteRect(r.X, r.Y, r.Width, r.Height);
        }
    }

    private void TryCompleteRect(double x, double y, double width, double height)
    {
        try
        {
            var normalized = DisplayGeometry.NormalizeViewportSelection(x, y, width, height, ActualWidth, ActualHeight);
            Finish(new CaptureOutcome(CaptureOutcomeKind.RegionSelected, normalized));
            Close();
        }
        catch (ArgumentOutOfRangeException)
        {
            // Ignore accidental tiny clicks; keep selection mode open so user can drag cleanly.
            SelectionBox.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            SelectionCutoutGeometry.Rect = new Rect(0, 0, 0, 0);
        }
    }
}
