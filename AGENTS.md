# ScreenLingo

**Version:** 1.0.0 | **Platform:** Windows 10/11 x64 | **Stack:** C# / .NET 8 WPF, Windows WinRT OCR (`Windows.Media.Ocr`), Windows UI Automation, Win32

## What

ScreenLingo (截译) is a lightweight, Windows-native screenshot and screen translation utility designed to sit quietly in the system tray with zero Electron/Chromium overhead and zero bundled OCR model files.

Its signature capability is **XiaoAi-style immersive in-place screen translation** (小爱识屏式屏幕翻译): pressing a global hotkey (or choosing an Explorer desktop context-menu verb) captures the active monitor, runs local Windows WinRT OCR with word/line bounding boxes, clusters lines into coherent paragraphs, samples local perimeter background colors, batch-translates blocks, and paints the translated text seamlessly **in-place over the original screen regions** — complete with hold-Space original peek, click-block-to-copy, and a bilingual list view toggle. It also supports region drag-selection, in-process Windows UI Automation selected-text translation (`Alt+Shift+X`), and clipboard translation (`Alt+Shift+T`).

## Quick Start

```powershell
dotnet build ScreenLingo.sln
dotnet test ScreenLingo.sln
dotnet run --project src/ScreenLingo.App/ScreenLingo.App.csproj
```

Publish a lightweight single-file Windows executable (framework-dependent):

```powershell
dotnet publish src/ScreenLingo.App/ScreenLingo.App.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=None
```

Requires .NET 8 SDK (builds & runs `ScreenLingo.Core` tests cross-platform on Linux/macOS/Windows thanks to `EnableWindowsTargeting`). Runtime requires Windows 10 (19041+) or Windows 11 x64.

## Architecture

```text
ScreenLingo.sln
Directory.Build.props
src/
  assets/               Application icons (.ico/.png/.svg)
  ScreenLingo.Core/     Cross-platform net8.0 core library (zero UI dependencies)
    Models/             AppSettings, GeometryModels, OcrModels, TranslationModels
    Layout/             DisplayGeometry, TextBlockMerger, ColorContrastEstimator,
                        OverlayLayoutCalculator, PopupPositionCalculator
    Translation/        Bing/Google free web providers, OpenAI-compatible provider,
                        TranslationTextFilter, TextChunker, HttpResponseReader,
                        TranslationRouter, BatchTranslationCoordinator
    Settings/           ISecretProtector, SettingsValidator, SettingsStore
    System/             HotkeyGesture, ShellIntegrationPlan, QuickActionParser,
                        WorkflowCoordinator
  ScreenLingo.App/      Native Windows net8.0-windows10.0.19041.0 WPF + WinRT desktop app
    Interop/            Win32 P/Invoke, GlobalHotkeyManager, SingleInstanceIpc
    Services/           DpapiSecretProtector, ScreenCaptureService, WindowsOcrService,
                        BitmapColorSampler, UiAutomationSelectionService,
                        WindowsShellIntegrationService, AppHttpClientFactory,
                        ThemeService, TrayIconService, AppController
    Windows/            CaptureSelectionWindow, ScreenTranslateOverlayWindow,
                        QuickPopupWindow, SettingsWindow
    Themes/             ThemeResources.xaml
tests/
  ScreenLingo.Tests/    xUnit unit test suite covering ScreenLingo.Core
docs/                   Privacy, Windows integration, and historical release docs
```

## Safety Boundaries

- **Zero third-party runtime dependencies** in `ScreenLingo.Core` and `ScreenLingo.App`.
- **OCR stays 100% local**: uses built-in Windows `Windows.Media.Ocr.OcrEngine`; screenshots are never uploaded.
- **API key encryption**: stored exclusively via Windows DPAPI (`ProtectedData`, `CurrentUser` scope); fails closed if unavailable and clears automatically when the OpenAI endpoint origin changes.
- **Strict HTTP security**: remote OpenAI endpoints require HTTPS (HTTP allowed only for loopback hosts `127.0.0.1` / `localhost` / `::1`); `AllowAutoRedirect = false`; bounded 2 MB response limit and timeouts; manual proxy limited to loopback HTTP/SOCKS5 addresses.
- **Selected text privacy**: read only on explicit user hotkey/tray action via in-process Windows UI Automation `TextPattern`; rejects `IsPassword` controls; never simulates `Ctrl+C` or modifies the clipboard.
- **Per-user Explorer integration**: writes only under `HKCU\Software\Classes\DesktopBackground\shell` and `Directory\Background\shell`; zero `HKLM`, services, startup entries, or file associations; disabling the setting removes all keys cleanly.
- **Cancellation & non-reopening**: `WorkflowCoordinator` uses monotonic revisions and `CancellationTokenSource` so closing an overlay cancels in-flight work and late responses never reopen dismissed windows.

## Testing Expectations

- All changes: run `dotnet build ScreenLingo.sln -c Release` and `dotnet test ScreenLingo.sln -c Release`.
- Keep `TreatWarningsAsErrors` enabled with zero compiler warnings.
- Update `README.md`, `README.en.md`, `docs/PRIVACY.md`, `docs/WINDOWS_INTEGRATION.md`, and `CHANGELOG.md` when behavior changes.
