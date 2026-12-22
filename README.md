# 截译 ScreenLingo

[English](README.en.md) | 简体中文

面向 Windows 10/11 的**原生极轻量化屏幕翻译工具**（C# / .NET 8 WPF + Windows 内置 WinRT OCR + 原生 UI Automation）。彻底告别 Electron / Chromium 体积与内存开销，零第三方运行时依赖，常驻托盘即按即译。

核心亮点：**类似小米「小爱识屏」的沉浸式原位屏幕翻译**——一键冻结当前屏幕或框选区域，本地毫秒级 OCR 定位每段文字边界，智能采样局部底色与对比文字色，将中文译文直接覆盖回原文位置，支持按住 `Space` 瞬间对比原文、单击任意译文块复制、切换双语对照列表。

## 核心特性

- **小爱识屏式原位屏幕翻译**：
  - **一键全屏译屏 (`Alt+Shift+A`)**：直接冻结当前显示器，自动合并段落、过滤纯数字/时间戳/已是目标语言的干扰项，批量翻译后原位贴合覆盖全屏文字。
  - **框选区域原位翻译 (`Alt+Shift+S`)**：拖动选区后，仅在选区位置弹出轻量可拖拽原位译文浮窗，不遮挡桌面其他区域；框选界面内按 `Space` 也可一键切换为全屏译屏。
  - **丝滑对照与交互**：按住 `Space` 或点击「对比原文」立即透视原画面；左键点击任意译文块复制该段译文、右键复制该段原文；支持一键切换「对照列表」视图与全部复制。
- **选中文本即译 (`Alt+Shift+X`)**：通过 Windows 进程内原生 UI Automation `TextPattern` 读取选中文本，光标旁弹出紧凑译文小窗；不模拟 `Ctrl+C`、不改写剪贴板、自动拒绝密码框；若目标应用不暴露选区，提供一键「翻译剪贴板」回退。
- **剪贴板即译 (`Alt+Shift+T`)**：按需读取一次剪贴板内容（不后台轮询监听），光标旁显示译文小窗。
- **Windows 桌面右键菜单 (`HKCU`)**：在桌面和文件夹空白处右键即可直接触发「截译 · 全屏屏幕翻译」「截译 · 框选截屏翻译」「截译 · 翻译剪贴板」。仅写入当前用户注册表，免管理员权限，设置中关闭即可完整清除。
- **零模型体积 · 系统原生 OCR**：直接调用 Windows 10/11 内置 `Windows.Media.Ocr`，无需捆绑几十 MB 的 OCR 模型，默认支持系统已安装的所有语言包（英/日/韩/中/欧语等），100% 本地离线识字。
- **精简翻译引擎与网络**：支持免密在线翻译（**必应 / Google**）以及 **OpenAI 兼容端点**（支持本机 Ollama 如 `http://127.0.0.1:11434/v1` 或远程 HTTPS API）；网络模式精简为「跟随系统代理（默认）/ 直连 / 手动本机 HTTP 或 SOCKS5 代理」。

## 默认快捷键

| 功能 | 默认快捷键 | 说明 |
| --- | --- | --- |
| 全屏屏幕翻译（小爱式原位） | `Alt+Shift+A` | 冻结当前屏幕并原位覆盖译文 |
| 框选截屏翻译 | `Alt+Shift+S` | 框选后原位覆盖译文（界面中按 `Space` 可转全屏） |
| 翻译选中文本 | `Alt+Shift+X` | UI Automation 读取选区并在光标旁显示 |
| 翻译剪贴板 | `Alt+Shift+T` | 翻译剪贴板文本并在光标旁显示 |
| 对比原文 | 按住 `Space` | 在原位译文浮层中临时隐藏译文、查看原屏 |
| 关闭浮层 / 取消框选 | `Esc` 或右键空白处 | 立即关闭并取消未完成请求 |

所有快捷键均可在托盘右键「偏好设置」中自定义或留空禁用。

## 构建与运行

需要 Windows 10 (19041+) / Windows 11 x64 及 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
# 编译整个解决方案
dotnet build ScreenLingo.sln -c Release

# 运行核心单元测试
dotnet test ScreenLingo.sln -c Release

# 开发模式启动（将静默驻留系统托盘）
dotnet run --project src/ScreenLingo.App/ScreenLingo.App.csproj
```

### 发布轻量单文件可执行程序

```powershell
# 轻量版单文件（需系统已安装 .NET 8 Desktop Runtime）
dotnet publish src/ScreenLingo.App/ScreenLingo.App.csproj -c Release -r win-x64 `
  -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=None

# 独立便携单文件（无需预装 .NET Runtime）
dotnet publish src/ScreenLingo.App/ScreenLingo.App.csproj -c Release -r win-x64 `
  -p:SelfContained=true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
```

## 隐私与安全边界

- **本地识字，不传截图**：OCR 完全通过 Windows 本地 `Windows.Media.Ocr` 在内存中执行，不上传截图、不落盘缓存。
- **DPAPI 加密凭据**：OpenAI 兼容 API Key 仅通过 Windows DPAPI (`CurrentUser`) 加密保存；切换端点域名时自动清除旧密钥。
- **严格网络限制**：远程 OpenAI 端点强制 HTTPS（仅允许本机回环使用 HTTP），默认禁止自动跟随 HTTP 重定向，响应限制 2 MB 上限。
- **仅用户级右键菜单**：仅写入当前用户 `HKCU\Software\Classes`，不写入 `HKLM`，不注册服务、不开机自启、不修改文件关联。

详见 [隐私说明](docs/PRIVACY.md) 与 [Windows 集成说明](docs/WINDOWS_INTEGRATION.md)。

## 开源许可

ScreenLingo 采用 [MIT License](LICENSE)，详见 [第三方声明](THIRD_PARTY_NOTICES.md)。
