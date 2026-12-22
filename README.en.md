# ScreenLingo (截译)

English | [简体中文](README.md)

A **native, ultra-lightweight Windows 10/11 screen translator** written in C# / .NET 8 WPF, built directly on Windows WinRT OCR (`Windows.Media.Ocr`), native UI Automation, and Win32 — zero Electron/Chromium bloat, zero bundled OCR models, and zero third-party runtime dependencies.

Its signature workflow is **XiaoAi-style immersive in-place screen translation**: freeze the active monitor or drag-select a region, recognize text blocks locally in milliseconds, sample each block's perimeter background color, batch-translate, and paint the translated text seamlessly right over the original screen locations — with hold-`Space` original peek, click-block-to-copy, and an optional bilingual list toggle.

## Highlights

- **XiaoAi-Style In-Place Screen Translation**:
  - **One-Click Fullscreen Translate (`Alt+Shift+A`)**: Freezes the active display, merges OCR lines into coherent blocks while filtering out clocks/numbers/already-target text, batch-translates, and paints translations in-place over each original block.
  - **Region Capture Translate (`Alt+Shift+S`)**: Drag-select any screen area (or press `Space` inside capture mode to switch to fullscreen) and display a compact, draggable in-place overlay strictly over the selected region.
  - **Fast Inspection & Copy**: Hold `Space` (or toggle *Compare Original*) to peek underneath; left-click any translated block to copy its translation, right-click to copy the original OCR text; toggle *Bilingual List* for dense stack traces.
- **Selected-Text Translation (`Alt+Shift+X`)**: Reads the active control's selection via in-process Windows UI Automation `TextPattern` and displays a compact cursor-side popup. Never simulates `Ctrl+C`, never modifies the clipboard, and blocks password fields.
- **Clipboard Translation (`Alt+Shift+T`)**: On-demand clipboard translation beside the cursor with no background clipboard polling.
- **Per-User Explorer Context Menu (`HKCU`)**: Right-click the Windows desktop or folder background for quick fullscreen, region, or clipboard translation. Writes strictly to `HKCU` without administrator privileges and cleans up completely when disabled.
- **Streamlined Translation & Networking**: Free online providers (**Bing** / **Google**) plus **OpenAI-compatible** endpoints (local Ollama or remote HTTPS APIs), with simplified network routing (*System Proxy* / *Direct* / *Manual Loopback HTTP or SOCKS5 Proxy*).

## Default Shortcuts

| Action | Default Shortcut |
| --- | --- |
| Fullscreen In-Place Translate | `Alt+Shift+A` |
| Region Capture Translate | `Alt+Shift+S` |
| Translate Selected Text | `Alt+Shift+X` |
| Translate Clipboard | `Alt+Shift+T` |
| Peek Original (inside overlay) | Hold `Space` |
| Dismiss / Cancel | `Esc` or Right-Click |

## Build & Test

Requires .NET 8 SDK (core library & unit tests build and run on Windows, Linux, and macOS; desktop execution requires Windows 10 19041+ / Windows 11 x64).

```powershell
dotnet build ScreenLingo.sln -c Release
dotnet test ScreenLingo.sln -c Release
dotnet run --project src/ScreenLingo.App/ScreenLingo.App.csproj
```

## Privacy & Security

- **100% Local OCR**: Uses Windows built-in `Windows.Media.Ocr` in memory; screenshots are never uploaded.
- **DPAPI Secret Storage**: OpenAI API keys are encrypted via Windows DPAPI (`CurrentUser` scope) and automatically cleared if the endpoint origin changes.
- **Strict HTTP Boundaries**: Remote endpoints require HTTPS, HTTP redirects are blocked (`AllowAutoRedirect = false`), and responses are capped at 2 MB.
- **User-Scoped Shell Integration**: Writes only under `HKCU\Software\Classes`; never modifies `HKLM`, startup entries, services, or file associations.

See [Privacy](docs/PRIVACY.md) and [Windows Integration](docs/WINDOWS_INTEGRATION.md) for details. Licensed under the [MIT License](LICENSE).
