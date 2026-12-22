# Contributing to ScreenLingo

Thank you for contributing to ScreenLingo!

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10 (19041+) or Windows 11 x64 to run the desktop UI (`ScreenLingo.Core` and `ScreenLingo.Tests` build and run on Linux/macOS/Windows)

## Development Workflow

```powershell
dotnet build ScreenLingo.sln -c Release
dotnet test ScreenLingo.sln -c Release
dotnet run --project src/ScreenLingo.App/ScreenLingo.App.csproj
```

## Guidelines

- Keep `ScreenLingo.Core` free of Win32/WPF dependencies so all layout, OCR block merging, color contrast, translation, settings, and hotkey logic remain cross-platform unit-testable.
- Keep zero warnings (`TreatWarningsAsErrors` is enabled globally in `Directory.Build.props`).
- Do not add third-party runtime dependencies unless clearly justified in terms of size, license, and security.
- Preserve all privacy and security boundaries documented in [AGENTS.md](AGENTS.md) and [docs/PRIVACY.md](docs/PRIVACY.md).
- Update `CHANGELOG.md` and user documentation whenever behavior changes.
