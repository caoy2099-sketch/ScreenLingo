using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using ScreenLingo.App.Interop;
using ScreenLingo.App.Windows;
using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;
using ScreenLingo.Core.Settings;
using ScreenLingo.Core.System;
using ScreenLingo.Core.Translation;

namespace ScreenLingo.App.Services;

internal sealed class AppController : IDisposable
{
    private readonly SettingsStore _settingsStore;
    private readonly AppHttpClientFactory _httpClientFactory;
    private readonly TranslationRouter _translationRouter;
    private readonly BatchTranslationCoordinator _batchCoordinator;
    private readonly ScreenCaptureService _captureService;
    private readonly WindowsOcrService _ocrService;
    private readonly UiAutomationSelectionService _selectionService;
    private readonly WindowsShellIntegrationService _shellIntegration;
    private readonly GlobalHotkeyManager _hotkeyManager;
    private readonly TrayIconService _trayIcon;
    private readonly WorkflowCoordinator _workflow = new();

    private CaptureSelectionWindow? _activeCaptureWindow;
    private ScreenTranslateOverlayWindow? _activeOverlayWindow;
    private QuickPopupWindow? _activeQuickPopup;
    private SettingsWindow? _settingsWindow;
    private bool _disposed;

    public AppController(QuickActionKind initialAction)
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ScreenLingo");
        string settingsPath = Path.Combine(appDataDir, "settings.json");

        _settingsStore = new SettingsStore(settingsPath, new DpapiSecretProtector());
        _httpClientFactory = new AppHttpClientFactory();

        var bing = new BingTranslationProvider(settings => _httpClientFactory.GetClient(settings));
        var google = new GoogleTranslationProvider(settings => _httpClientFactory.GetClient(settings));
        var openAI = new OpenAICompatibleProvider((settings, uri) => _httpClientFactory.GetClient(settings, uri));
        _translationRouter = new TranslationRouter(bing, google, openAI);
        _batchCoordinator = new BatchTranslationCoordinator(_translationRouter);

        _captureService = new ScreenCaptureService();
        _ocrService = new WindowsOcrService();
        _selectionService = new UiAutomationSelectionService();
        _shellIntegration = new WindowsShellIntegrationService();
        _hotkeyManager = new GlobalHotkeyManager();

        var resolved = _settingsStore.GetCurrent();
        ThemeService.ApplyToApplication(resolved.Settings.Theme);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        _trayIcon = new TrayIconService(
            onFullscreen: () => DispatchAction(QuickActionKind.Fullscreen),
            onCapture: () => DispatchAction(QuickActionKind.Capture),
            onSelection: () => DispatchAction(QuickActionKind.Selection),
            onClipboard: () => DispatchAction(QuickActionKind.Clipboard),
            onSettings: () => DispatchAction(QuickActionKind.Settings),
            onExit: ExitApplication);
        _trayIcon.UpdateShortcutLabels(resolved.Settings);

        var shellResult = _shellIntegration.Apply(resolved.Settings.ShellIntegrationEnabled);
        if (!string.IsNullOrEmpty(shellResult.ErrorMessage))
        {
            _trayIcon.ShowBalloon("Windows 右键菜单提示", shellResult.ErrorMessage, ToolTipIcon.Warning);
        }

        try
        {
            RegisterHotkeys(resolved.Settings);
        }
        catch (Exception ex)
        {
            _trayIcon.ShowBalloon("快捷键冲突", ex.Message, ToolTipIcon.Warning);
        }

        if (initialAction != QuickActionKind.None)
        {
            DispatchAction(initialAction);
        }
        else
        {
            _trayIcon.ShowBalloon(
                "截译已就绪（托盘运行中）",
                $"按 {resolved.Settings.FullscreenHotkey} 全屏沉浸译屏，{resolved.Settings.CaptureHotkey} 框选翻译，右键托盘可打开设置。");
        }
    }

    public void DispatchAction(QuickActionKind action)
    {
        if (_disposed) return;

        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            switch (action)
            {
                case QuickActionKind.Fullscreen:
                    _ = RunFullscreenTranslateAsync();
                    break;
                case QuickActionKind.Capture:
                    _ = RunCaptureTranslateAsync();
                    break;
                case QuickActionKind.Selection:
                    _ = RunSelectionTranslateAsync();
                    break;
                case QuickActionKind.Clipboard:
                    _ = RunClipboardTranslateAsync();
                    break;
                case QuickActionKind.Settings:
                    OpenSettings();
                    break;
            }
        });
    }

    private async Task RunFullscreenTranslateAsync()
    {
        var lease = _workflow.BeginNew();
        bool hadOverlay = DismissActiveWindows();
        if (hadOverlay)
        {
            await Task.Delay(70, lease.Token).ConfigureAwait(true);
        }

        if (!_workflow.IsCurrent(lease)) return;

        CapturedScreen? captured = null;
        try
        {
            captured = _captureService.CaptureActiveMonitor();
            await ExecuteInPlaceOverlayAsync(
                bitmap: captured.Bitmap,
                monitor: captured.Monitor,
                isFullscreen: true,
                regionBoundsOnScreen: null,
                lease: lease).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // User cancelled cleanly.
        }
        catch (Exception ex)
        {
            if (_workflow.IsCurrent(lease))
            {
                _trayIcon.ShowBalloon("全屏翻译失败", ex.Message, ToolTipIcon.Error);
            }
        }
        finally
        {
            captured?.Dispose();
        }
    }

    private async Task RunCaptureTranslateAsync()
    {
        var lease = _workflow.BeginNew();
        bool hadOverlay = DismissActiveWindows();
        if (hadOverlay)
        {
            await Task.Delay(70, lease.Token).ConfigureAwait(true);
        }

        if (!_workflow.IsCurrent(lease)) return;

        CapturedScreen? captured = null;
        Bitmap? cropped = null;
        try
        {
            captured = _captureService.CaptureActiveMonitor();
            var frozenFull = ScreenCaptureService.ToFrozenBitmapSource(captured.Bitmap);

            var captureWin = new CaptureSelectionWindow(frozenFull, captured.Monitor);
            _activeCaptureWindow = captureWin;
            captureWin.Show();

            var outcome = await captureWin.WaitForSelectionAsync().ConfigureAwait(true);
            if (_activeCaptureWindow == captureWin)
            {
                _activeCaptureWindow = null;
            }

            if (!_workflow.IsCurrent(lease) || outcome.Kind == CaptureOutcomeKind.Cancelled)
            {
                return;
            }

            if (outcome.Kind == CaptureOutcomeKind.FullscreenRequested)
            {
                await ExecuteInPlaceOverlayAsync(
                    bitmap: captured.Bitmap,
                    monitor: captured.Monitor,
                    isFullscreen: true,
                    regionBoundsOnScreen: null,
                    lease: lease).ConfigureAwait(true);
                return;
            }

            var dipBounds = captured.Monitor.DipBounds;
            var pixelCrop = DisplayGeometry.ViewportSelectionToPixelCrop(
                outcome.ViewportRect,
                dipBounds.Width,
                dipBounds.Height,
                captured.Bitmap.Width,
                captured.Bitmap.Height);

            cropped = captured.Crop(pixelCrop);
            var regionOnScreen = new DipRect(
                dipBounds.X + outcome.ViewportRect.X,
                dipBounds.Y + outcome.ViewportRect.Y,
                outcome.ViewportRect.Width,
                outcome.ViewportRect.Height);

            await ExecuteInPlaceOverlayAsync(
                bitmap: cropped,
                monitor: captured.Monitor,
                isFullscreen: false,
                regionBoundsOnScreen: regionOnScreen,
                lease: lease).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Clean user cancel.
        }
        catch (Exception ex)
        {
            if (_workflow.IsCurrent(lease))
            {
                _trayIcon.ShowBalloon("截屏翻译失败", ex.Message, ToolTipIcon.Error);
            }
        }
        finally
        {
            cropped?.Dispose();
            captured?.Dispose();
        }
    }

    private async Task ExecuteInPlaceOverlayAsync(
        Bitmap bitmap,
        DisplayMonitorInfo monitor,
        bool isFullscreen,
        DipRect? regionBoundsOnScreen,
        WorkflowLease lease)
    {
        var frozenImage = ScreenCaptureService.ToFrozenBitmapSource(bitmap);
        var overlay = new ScreenTranslateOverlayWindow(
            frozenImage: frozenImage,
            monitor: monitor,
            isFullscreen: isFullscreen,
            regionBoundsOnScreen: regionBoundsOnScreen,
            onDismissed: () =>
            {
                if (_activeOverlayWindow == null) return;
                _activeOverlayWindow = null;
                _workflow.CancelCurrent();
            },
            onRecapture: () => DispatchAction(QuickActionKind.Capture),
            onOpenSettings: () => DispatchAction(QuickActionKind.Settings));

        _activeOverlayWindow = overlay;
        overlay.Show();
        overlay.ShowLoading("正在本地识别屏幕文字…");

        var resolved = _settingsStore.GetCurrent();
        var settings = resolved.Settings;

        try
        {
            // Step 1: Local Windows WinRT OCR with bounding boxes.
            var allBlocks = await Task.Run(
                () => _ocrService.RecognizeBlocksAsync(bitmap, settings.OcrLanguage, lease.Token),
                lease.Token).ConfigureAwait(true);

            if (!_workflow.IsCurrent(lease)) return;

            if (allBlocks.Count == 0)
            {
                overlay.ShowError("未识别到文字", "当前画面中没有检测到可识别的文字，可尝试框选更清晰的区域或在设置中切换 Windows OCR 语言包。");
                return;
            }

            // Filter out clocks/pure numbers/already-target blocks in fullscreen mode; keep user's explicit region blocks if all were filtered.
            var filtered = allBlocks
                .Where(b => TranslationTextFilter.ShouldTranslate(b.SourceText, settings.TargetLanguage))
                .ToList();
            var targetBlocks = filtered.Count > 0 || isFullscreen ? filtered : allBlocks.ToList();

            if (targetBlocks.Count == 0)
            {
                overlay.ShowError("没有需要翻译的文本", "识别到的内容似乎已是目标语言或纯数字/符号。若需强制翻译特定文字，请使用框选翻译。");
                return;
            }

            // Step 2: Sample local perimeter background colors in background (< 1ms).
            overlay.ShowLoading($"已识别 {targetBlocks.Count} 处文本，正在翻译…");
            var colorTask = Task.Run(() => BitmapColorSampler.SampleBlockColors(bitmap, targetBlocks), lease.Token);

            // Step 3: Batch-translate all blocks in minimal requests.
            var batchItems = targetBlocks.Select(static b => new BatchTranslationItem(b.Index, b.SourceText)).ToList();
            var batchResult = await _batchCoordinator.TranslateBlocksAsync(
                batchItems,
                settings,
                resolved.ApiKey,
                settings.TargetLanguage,
                timeout: TimeSpan.FromSeconds(35),
                cancellationToken: lease.Token).ConfigureAwait(true);

            var blockColors = await colorTask.ConfigureAwait(true);
            if (!_workflow.IsCurrent(lease)) return;

            // Step 4: Compute XiaoAi-style in-place overlay coordinates and auto-fitted font sizes.
            double stageW = overlay.StageWidthDip;
            double stageH = overlay.StageHeightDip;
            double scaleX = bitmap.Width / Math.Max(1.0, stageW);
            double scaleY = bitmap.Height / Math.Max(1.0, stageH);

            var translatedBlocks = new List<TranslatedBlock>(targetBlocks.Count);
            foreach (var block in targetBlocks)
            {
                if (!batchResult.Translations.TryGetValue(block.Index, out string? translated) || string.IsNullOrWhiteSpace(translated))
                {
                    continue;
                }

                var (bg, fg) = blockColors.TryGetValue(block.Index, out var pair)
                    ? pair
                    : (ColorContrastEstimator.FallbackBackground, ColorContrastEstimator.LightText);

                var (dipBox, fontSize, isSingleLine) = OverlayLayoutCalculator.ComputeBlockLayout(
                    block,
                    translated,
                    scaleX,
                    scaleY,
                    stageW,
                    stageH);

                translatedBlocks.Add(new TranslatedBlock(
                    block.Index,
                    block.SourceText,
                    translated,
                    block.Bounds,
                    dipBox,
                    fontSize,
                    isSingleLine,
                    bg,
                    fg));
            }

            if (translatedBlocks.Count == 0)
            {
                overlay.ShowError("翻译结果为空", "翻译服务未返回有效译文，请重试或切换翻译引擎。");
                return;
            }

            overlay.ShowResults(translatedBlocks, batchResult.ProviderLabel);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by user or superseded by a newer task.
        }
        catch (TranslationException ex) when (ex.Code == "ABORTED")
        {
            // Cancelled cleanly.
        }
        catch (Exception ex)
        {
            if (_workflow.IsCurrent(lease))
            {
                overlay.ShowError("屏幕翻译失败", ex.Message);
            }
        }
    }

    private async Task RunSelectionTranslateAsync()
    {
        var lease = _workflow.BeginNew();
        DismissActiveWindows();

        var cursor = _captureService.GetCursorDipPoint(out var monitor);
        var popup = OpenQuickPopup(cursor, monitor.DipWorkArea);
        popup.ShowLoading("选中文本翻译", "Windows UI Automation", "正在读取当前选中文本…");

        try
        {
            var selection = await _selectionService.ReadSelectedTextAsync(lease.Token).ConfigureAwait(true);
            if (!_workflow.IsCurrent(lease)) return;

            if (!selection.Ok)
            {
                popup.ShowError("选中文本翻译", selection.ErrorMessage, allowClipboardFallback: !selection.IsPasswordBlocked);
                return;
            }

            await TranslateIntoPopupAsync(popup, "选中文本翻译", selection.Text, allowClipboardFallback: true, lease).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Cancelled cleanly.
        }
        catch (Exception ex)
        {
            if (_workflow.IsCurrent(lease))
            {
                popup.ShowError("选中文本翻译", ex.Message, allowClipboardFallback: true);
            }
        }
    }

    private async Task RunClipboardTranslateAsync()
    {
        var lease = _workflow.BeginNew();
        DismissActiveWindows();

        var cursor = _captureService.GetCursorDipPoint(out var monitor);
        var popup = OpenQuickPopup(cursor, monitor.DipWorkArea);

        string text;
        try
        {
            text = System.Windows.Clipboard.ContainsText() ? (System.Windows.Clipboard.GetText() ?? string.Empty).Trim() : string.Empty;
        }
        catch
        {
            text = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            popup.ShowError("剪贴板翻译", "剪贴板里没有文字。请先复制需要翻译的内容，再触发剪贴板翻译。", allowClipboardFallback: false);
            return;
        }

        if (text.Length > TextChunker.MaxTextLength)
        {
            popup.ShowError("内容过长", $"剪贴板文字超过最大支持长度（{TextChunker.MaxTextLength} 字符）。", allowClipboardFallback: false);
            return;
        }

        await TranslateIntoPopupAsync(popup, "剪贴板翻译", text, allowClipboardFallback: false, lease).ConfigureAwait(true);
    }

    private async Task TranslateIntoPopupAsync(
        QuickPopupWindow popup,
        string title,
        string sourceText,
        bool allowClipboardFallback,
        WorkflowLease lease)
    {
        var resolved = _settingsStore.GetCurrent();
        string providerLabel = LanguageCatalog.ProviderDisplayName(resolved.Settings.Provider);
        popup.ShowLoading(title, providerLabel, "正在翻译…");

        try
        {
            string translation = await _translationRouter.TranslateAsync(
                new TranslationRequest(sourceText, "auto", resolved.Settings.TargetLanguage, resolved.Settings, resolved.ApiKey),
                lease.Token).ConfigureAwait(true);

            if (!_workflow.IsCurrent(lease)) return;

            popup.ShowResult(title, providerLabel, translation.Trim(), sourceText);
        }
        catch (OperationCanceledException)
        {
            // Cancelled cleanly.
        }
        catch (TranslationException ex) when (ex.Code == "ABORTED")
        {
            // Cancelled cleanly.
        }
        catch (Exception ex)
        {
            if (_workflow.IsCurrent(lease))
            {
                popup.ShowError(title, ex.Message, allowClipboardFallback);
            }
        }
    }

    private QuickPopupWindow OpenQuickPopup(ScreenPoint cursorDip, DipRect workAreaDip)
    {
        var popup = new QuickPopupWindow(
            cursorDip,
            workAreaDip,
            onDismissed: () =>
            {
                if (_activeQuickPopup is null) return;
                _activeQuickPopup = null;
                _workflow.CancelCurrent();
            },
            onClipboardFallback: () => DispatchAction(QuickActionKind.Clipboard));

        _activeQuickPopup = popup;
        popup.Show();
        return popup;
    }

    public void OpenSettings()
    {
        if (_settingsWindow is not null && _settingsWindow.IsLoaded)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            _settingsWindow.Activate();
            return;
        }

        var win = new SettingsWindow(
            _settingsStore.GetCurrent(),
            _shellIntegration.GetStatus(),
            _ocrService.GetAvailableLanguages(),
            SaveSettings);

        _settingsWindow = win;
        win.Closed += (_, _) =>
        {
            if (_settingsWindow == win)
            {
                _settingsWindow = null;
            }
        };
        win.Show();
        win.Activate();
    }

    private (bool Ok, string? Error) SaveSettings(SettingsSaveRequest request)
    {
        var previous = _settingsStore.GetCurrent();
        bool shellChanged = false;

        try
        {
            // 1. Validate first before mutating hotkeys or registry.
            var validated = SettingsValidator.ValidateStrict(request.Settings);

            // 2. Apply hotkeys atomically (rolls back internally on failure).
            RegisterHotkeys(validated);

            // 3. Apply HKCU shell integration if toggled.
            if (validated.ShellIntegrationEnabled != previous.Settings.ShellIntegrationEnabled)
            {
                var status = _shellIntegration.Apply(validated.ShellIntegrationEnabled);
                if (!string.IsNullOrEmpty(status.ErrorMessage))
                {
                    throw new InvalidOperationException(status.ErrorMessage);
                }

                shellChanged = true;
            }

            // 4. Persist settings + DPAPI-encrypted API key atomically.
            var saved = _settingsStore.Save(validated, request.NewApiKey, request.ClearApiKey);
            ThemeService.ApplyToApplication(saved.Settings.Theme);
            _trayIcon.UpdateShortcutLabels(saved.Settings);
            return (true, null);
        }
        catch (Exception ex)
        {
            if (shellChanged)
            {
                _shellIntegration.Apply(previous.Settings.ShellIntegrationEnabled);
            }

            try
            {
                RegisterHotkeys(previous.Settings);
            }
            catch
            {
                // Preserve original error.
            }

            return (false, ex.Message);
        }
    }

    private void RegisterHotkeys(AppSettings settings)
    {
        _hotkeyManager.ApplyBindings(
        [
            ("全屏屏幕翻译", settings.FullscreenHotkey, () => DispatchAction(QuickActionKind.Fullscreen)),
            ("框选截屏翻译", settings.CaptureHotkey, () => DispatchAction(QuickActionKind.Capture)),
            ("选中文本翻译", settings.SelectionHotkey, () => DispatchAction(QuickActionKind.Selection)),
            ("剪贴板翻译", settings.ClipboardHotkey, () => DispatchAction(QuickActionKind.Clipboard))
        ]);
    }

    private bool DismissActiveWindows()
    {
        bool anyVisible = false;

        if (_activeCaptureWindow is not null)
        {
            var win = _activeCaptureWindow;
            _activeCaptureWindow = null;
            anyVisible = true;
            win.CancelCapture();
        }

        if (_activeOverlayWindow is not null)
        {
            var win = _activeOverlayWindow;
            _activeOverlayWindow = null;
            anyVisible = true;
            win.CloseSilently();
        }

        if (_activeQuickPopup is not null)
        {
            var win = _activeQuickPopup;
            _activeQuickPopup = null;
            anyVisible = true;
            win.CloseSilently();
        }

        return anyVisible;
    }

    private void OnSystemPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category != Microsoft.Win32.UserPreferenceCategory.General || _disposed) return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed) return;
            var current = _settingsStore.GetCurrent().Settings;
            if (current.Theme == AppThemeMode.System)
            {
                ThemeService.ApplyToApplication(AppThemeMode.System);
            }
        });
    }

    private void ExitApplication()
    {
        System.Windows.Application.Current?.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        _workflow.Dispose();
        DismissActiveWindows();
        if (_settingsWindow is not null && _settingsWindow.IsLoaded)
        {
            _settingsWindow.Close();
            _settingsWindow = null;
        }

        _hotkeyManager.Dispose();
        _trayIcon.Dispose();
        _httpClientFactory.Dispose();
    }
}
