using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Windows;

public partial class ScreenTranslateOverlayWindow : Window
{
    private readonly bool _isFullscreen;
    private readonly Action _onDismissed;
    private readonly Action _onRecapture;
    private readonly Action _onOpenSettings;
    private readonly DispatcherTimer _toastTimer;

    private IReadOnlyList<TranslatedBlock> _blocks = [];
    private bool _spaceHeld;
    private bool _syncingToggles;
    private bool _dismissNotified;

    internal ScreenTranslateOverlayWindow(
        BitmapSource frozenImage,
        DisplayMonitorInfo monitor,
        bool isFullscreen,
        DipRect? regionBoundsOnScreen,
        Action onDismissed,
        Action onRecapture,
        Action onOpenSettings)
    {
        InitializeComponent();
        _isFullscreen = isFullscreen;
        _onDismissed = onDismissed;
        _onRecapture = onRecapture;
        _onOpenSettings = onOpenSettings;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBadge.Visibility = Visibility.Collapsed;
        };

        CapturedImage.Source = frozenImage;

        if (isFullscreen)
        {
            var bounds = monitor.DipBounds;
            Left = bounds.X;
            Top = bounds.Y;
            Width = bounds.Width;
            Height = bounds.Height;
            FullscreenPillBar.Visibility = Visibility.Visible;
            RegionToolbar.Visibility = Visibility.Collapsed;
            StageBorder.CornerRadius = new CornerRadius(0);
            StageBorder.BorderThickness = new Thickness(0);
        }
        else
        {
            var region = regionBoundsOnScreen ?? monitor.DipBounds;
            var windowRect = PopupPositionCalculator.ComputeRegionOverlayWindowBounds(region, monitor.DipWorkArea);
            Left = windowRect.X;
            Top = windowRect.Y;
            Width = windowRect.Width;
            Height = windowRect.Height;
            RegionToolbar.Visibility = Visibility.Visible;
            FullscreenPillBar.Visibility = Visibility.Collapsed;
            StageBorder.CornerRadius = new CornerRadius(10);
            StageBorder.BorderThickness = new Thickness(1.5);
            StageBorder.Width = region.Width;
            StageBorder.Height = region.Height;
            StageBorder.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            StageBorder.VerticalAlignment = VerticalAlignment.Top;
        }

        Loaded += (_, _) =>
        {
            Activate();
            Focus();
        };

        Closed += (_, _) => NotifyDismissed();
    }

    public double StageWidthDip => _isFullscreen ? Width : StageBorder.Width;
    public double StageHeightDip => _isFullscreen ? Height : StageBorder.Height;

    public void ShowLoading(string message)
    {
        ErrorCard.Visibility = Visibility.Collapsed;
        ScanningOverlay.Visibility = Visibility.Visible;
        SetStatus(message, "本地 OCR");
        StartScanAnimation();
    }

    public void ShowResults(IReadOnlyList<TranslatedBlock> blocks, string providerLabel)
    {
        _blocks = blocks;
        StopScanAnimation();
        ScanningOverlay.Visibility = Visibility.Collapsed;
        ErrorCard.Visibility = Visibility.Collapsed;

        SetStatus($"已原位翻译 {blocks.Count} 处文本", $"{providerLabel} · 单击译文块可复制");
        RenderInPlaceBlocks(blocks);
        BilingualListControl.ItemsSource = blocks;
    }

    public void ShowError(string title, string message)
    {
        StopScanAnimation();
        ScanningOverlay.Visibility = Visibility.Collapsed;
        ErrorTitleText.Text = title;
        ErrorBodyText.Text = message;
        ErrorCard.Visibility = Visibility.Visible;
        SetStatus(title, "按 Esc 关闭");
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
        if (_dismissNotified)
        {
            return;
        }

        _dismissNotified = true;
        _toastTimer.Stop();
        StopScanAnimation();
        _onDismissed();
    }

    private void SetStatus(string status, string meta)
    {
        if (_isFullscreen)
        {
            FullscreenStatusLabel.Text = status;
            FullscreenMetaLabel.Text = meta;
        }
        else
        {
            RegionStatusLabel.Text = status;
            RegionMetaLabel.Text = meta;
        }
    }

    private void RenderInPlaceBlocks(IReadOnlyList<TranslatedBlock> blocks)
    {
        TranslationCanvas.Children.Clear();

        foreach (var block in blocks)
        {
            var bgColor = System.Windows.Media.Color.FromArgb(245, block.BackgroundColor.R, block.BackgroundColor.G, block.BackgroundColor.B);
            var fgColor = System.Windows.Media.Color.FromRgb(block.ForegroundColor.R, block.ForegroundColor.G, block.ForegroundColor.B);
            var subtleBorder = System.Windows.Media.Color.FromArgb(48, block.ForegroundColor.R, block.ForegroundColor.G, block.ForegroundColor.B);

            var bgBrush = new SolidColorBrush(bgColor);
            var fgBrush = new SolidColorBrush(fgColor);
            var borderBrush = new SolidColorBrush(subtleBorder);
            bgBrush.Freeze();
            fgBrush.Freeze();
            borderBrush.Freeze();

            var hoverBorder = new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 211, 238));
            hoverBorder.Freeze();

            var textBlock = new TextBlock
            {
                Text = block.TranslatedText,
                Foreground = fgBrush,
                FontSize = block.FontSize,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI, Segoe UI"),
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = block.FontSize * 1.24,
                VerticalAlignment = block.IsSingleLine ? VerticalAlignment.Center : VerticalAlignment.Top
            };

            var patch = new Border
            {
                Width = block.OverlayBounds.Width,
                Height = block.OverlayBounds.Height,
                Background = bgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(0.75),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(4, 1.5, 4, 1.5),
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = textBlock,
                ToolTip = $"原文：{block.SourceText}\n\n左键点击复制译文 · 右键点击复制原文"
            };

            patch.MouseEnter += (_, _) =>
            {
                patch.BorderBrush = hoverBorder;
                patch.BorderThickness = new Thickness(1.5);
            };
            patch.MouseLeave += (_, _) =>
            {
                patch.BorderBrush = borderBrush;
                patch.BorderThickness = new Thickness(0.75);
            };
            patch.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                CopyToClipboardSafe(block.TranslatedText, "已复制该段译文");
            };
            patch.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                CopyToClipboardSafe(block.SourceText, "已复制该段原文");
            };

            Canvas.SetLeft(patch, block.OverlayBounds.X);
            Canvas.SetTop(patch, block.OverlayBounds.Y);
            TranslationCanvas.Children.Add(patch);
        }
    }

    private void StartScanAnimation()
    {
        double travel = Math.Max(120, StageHeightDip);
        var anim = new DoubleAnimation
        {
            From = 0,
            To = travel,
            Duration = TimeSpan.FromSeconds(1.35),
            RepeatBehavior = RepeatBehavior.Forever,
            AutoReverse = true,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        ScanBeamTransform.BeginAnimation(TranslateTransform.YProperty, anim);
    }

    private void StopScanAnimation()
    {
        ScanBeamTransform.BeginAnimation(TranslateTransform.YProperty, null);
    }

    private void ApplyPeekVisual()
    {
        bool peek = _spaceHeld || FullscreenPeekToggle.IsChecked == true || RegionPeekToggle.IsChecked == true;
        TranslationCanvas.Opacity = peek ? 0.0 : 1.0;
        TranslationCanvas.IsHitTestVisible = !peek;
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBadge.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void CopyToClipboardSafe(string text, string successLabel)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowToast("没有可复制的内容");
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(text);
            ShowToast(successLabel);
        }
        catch
        {
            ShowToast("剪贴板被占用，请重试");
        }
    }

    private void PeekToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingToggles) return;
        _syncingToggles = true;
        bool isChecked = (sender as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked == true;
        FullscreenPeekToggle.IsChecked = isChecked;
        RegionPeekToggle.IsChecked = isChecked;
        _syncingToggles = false;
        ApplyPeekVisual();
    }

    private void ListToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingToggles) return;
        _syncingToggles = true;
        bool isChecked = (sender as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked == true;
        FullscreenListToggle.IsChecked = isChecked;
        RegionListToggle.IsChecked = isChecked;
        _syncingToggles = false;
        BilingualListOverlay.Visibility = isChecked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CopyAllTranslation_Click(object sender, RoutedEventArgs e)
    {
        string all = string.Join(Environment.NewLine, _blocks.Select(static b => b.TranslatedText));
        CopyToClipboardSafe(all, "已复制全部译文");
    }

    private void CopyAllSource_Click(object sender, RoutedEventArgs e)
    {
        string all = string.Join(Environment.NewLine, _blocks.Select(static b => b.SourceText));
        CopyToClipboardSafe(all, "已复制全部原文");
    }

    private void Recapture_Click(object sender, RoutedEventArgs e)
    {
        CloseSilently();
        _onRecapture();
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        CloseSilently();
        _onOpenSettings();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void RegionToolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void StageGrid_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        Close();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }

        if (e.Key == Key.Space && !_spaceHeld)
        {
            e.Handled = true;
            _spaceHeld = true;
            ApplyPeekVisual();
            return;
        }

        if (e.Key == Key.C && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            string all = string.Join(Environment.NewLine, _blocks.Select(static b => b.TranslatedText));
            CopyToClipboardSafe(all, "已复制全部译文");
        }
    }

    private void Window_PreviewKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Space && _spaceHeld)
        {
            e.Handled = true;
            _spaceHeld = false;
            ApplyPeekVisual();
        }
    }
}
