# Third-Party Notices

ScreenLingo itself is licensed under the MIT License (see [LICENSE](LICENSE)).

## Runtime Dependencies

`ScreenLingo.Core` and `ScreenLingo.App` have **zero third-party NuGet runtime dependencies**. They build exclusively on the standard .NET 8 / Windows Desktop SDK and Windows 10/11 OS APIs (`Windows.Media.Ocr`, Windows UI Automation, DPAPI, Win32).

## Development & Test Dependencies

The unit test project (`tests/ScreenLingo.Tests`, not shipped in release binaries) references:

- **xUnit.net** (`xunit`, `xunit.runner.visualstudio`) — Apache License 2.0
- **Microsoft.NET.Test.Sdk** — MIT License
