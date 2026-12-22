# Windows 集成说明

重构后的截译 ScreenLingo 为纯 Windows 原生程序（.NET 8 WPF + WinRT + Win32），默认静默常驻系统托盘，并通过全局快捷键、系统托盘菜单与每用户资源管理器右键菜单提供轻量入口。

## 入口总览

| 入口 | 操作 | 展示形态 |
| --- | --- | --- |
| 全局快捷键 | `Alt+Shift+A` 全屏屏幕翻译 | 小爱识屏式全屏原位译文覆盖浮层 |
| 全局快捷键 | `Alt+Shift+S` 框选截屏翻译 | 仅覆盖选区的可拖拽原位译文浮窗（框选界面按 `Space` 可切全屏） |
| 全局快捷键 | `Alt+Shift+X` 翻译选中文本 | 光标旁紧凑译文小窗 |
| 全局快捷键 | `Alt+Shift+T` 翻译剪贴板 | 光标旁紧凑译文小窗 |
| 系统托盘 | 左键触发框选翻译；右键打开全部操作与偏好设置 | 同上 |
| 资源管理器右键 | 桌面或文件夹空白处「截译 · 全屏屏幕翻译 / 框选截屏翻译 / 翻译剪贴板」 | 单实例命名管道毫秒级转发到托盘实例 |

## 单实例转发机制

- 程序使用每用户会话作用域的 `Local\ScreenLingo_SingleInstance_<SID>` 互斥量确保后台只存在一个常驻实例。
- 从资源管理器右键菜单或命令行携带 `--quick-action=fullscreen|capture|selection|clipboard|settings` 启动时，若托盘实例已在运行，副进程会通过仅限当前用户访问（`PipeSecurity` ACL）的命名管道立即转发指令并退出，不重复拉起 WPF 界面。

## 选中文本与右键菜单边界

- **进程内原生 UI Automation**：不再拉起外部 PowerShell 进程，直接通过 `System.Windows.Automation.AutomationElement.FocusedElement` 与 `TextPattern.GetSelection()` 读取选区（带 2.5 秒超时保护）。
- **零侵入原则**：绝不模拟 `Ctrl+C`、绝不改写剪贴板、遇到 `IsPassword == true` 的密码框直接拒绝读取；对未暴露 `TextPattern` 的自绘控件或管理员权限窗口，小窗提供显式的「翻译剪贴板」按钮作为退路。
- **资源管理器右键菜单**：Windows 11 默认将经典 Shell 菜单归入「显示更多选项」，截译不进行进程注入，也不篡改第三方软件内部右键菜单。

## 注册表位置与完整清理

勾选「偏好设置 → Windows 桌面与文件夹空白处右键菜单」时，截译仅在当前用户（`HKCU`，无需管理员权限）写入以下键：

```text
HKCU\Software\Classes\DesktopBackground\shell\ScreenLingoFullscreen
HKCU\Software\Classes\DesktopBackground\shell\ScreenLingoScreenshot
HKCU\Software\Classes\DesktopBackground\shell\ScreenLingoClipboard
HKCU\Software\Classes\Directory\Background\shell\ScreenLingoFullscreen
HKCU\Software\Classes\Directory\Background\shell\ScreenLingoScreenshot
HKCU\Software\Classes\Directory\Background\shell\ScreenLingoClipboard
```

在设置中取消勾选并保存后，上述全部注册表键树会被完整删除。程序不写入 `HKLM`，不注册 Windows 服务，不添加开机启动项，不修改任何文件关联。
