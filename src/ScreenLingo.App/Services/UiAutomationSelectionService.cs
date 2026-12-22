using System.Windows.Automation;

namespace ScreenLingo.App.Services;

internal sealed record SelectionReadResult(bool Ok, string Text, string ErrorMessage, bool IsPasswordBlocked = false);

/// <summary>
/// Reads currently selected text natively via in-process Windows UI Automation TextPattern.
/// Never simulates Ctrl+C, never touches clipboard, and strictly blocks password fields.
/// </summary>
internal sealed class UiAutomationSelectionService
{
    private const int MaxAncestors = 6;
    private const int MaxSelectionChars = 20_000;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromMilliseconds(2500);

    public async Task<SelectionReadResult> ReadSelectedTextAsync(CancellationToken cancellationToken)
    {
        var task = Task.Run(ReadSelectedTextCore, cancellationToken);
        var completed = await Task.WhenAny(task, Task.Delay(ReadTimeout, cancellationToken)).ConfigureAwait(false);
        if (completed != task)
        {
            return new SelectionReadResult(false, string.Empty, "读取当前窗口的选中文本超时，可先复制后再使用剪贴板翻译。");
        }

        return await task.ConfigureAwait(false);
    }

    private static SelectionReadResult ReadSelectedTextCore()
    {
        try
        {
            var walker = TreeWalker.ControlViewWalker;
            AutomationElement? element = AutomationElement.FocusedElement;
            if (element is null)
            {
                return new SelectionReadResult(false, string.Empty, "当前没有可读取的焦点控件。可先按 Ctrl+C 复制，再点击下方“翻译剪贴板”。");
            }

            for (int depth = 0; depth < MaxAncestors && element is not null; depth++)
            {
                if (element.Current.IsPassword)
                {
                    return new SelectionReadResult(false, string.Empty, "出于安全与隐私保护，不会读取密码输入框中的文本。", IsPasswordBlocked: true);
                }

                try
                {
                    if (element.TryGetCurrentPattern(TextPattern.Pattern, out object? patternObj)
                        && patternObj is TextPattern textPattern)
                    {
                        var ranges = textPattern.GetSelection();
                        if (ranges is { Length: > 0 })
                        {
                            var parts = new List<string>(ranges.Length);
                            foreach (var range in ranges)
                            {
                                string piece = range.GetText(-1);
                                if (!string.IsNullOrWhiteSpace(piece))
                                {
                                    parts.Add(piece);
                                }
                            }

                            string combined = string.Join(Environment.NewLine, parts).Trim();
                            if (combined.Length > 0)
                            {
                                if (combined.Length > MaxSelectionChars)
                                {
                                    combined = combined[..MaxSelectionChars];
                                }

                                return new SelectionReadResult(true, combined, string.Empty);
                            }
                        }
                    }
                }
                catch
                {
                    // Some controls advertise TextPattern but throw when querying selection.
                }

                try
                {
                    element = walker.GetParent(element);
                }
                catch
                {
                    element = null;
                }
            }

            return new SelectionReadResult(
                false,
                string.Empty,
                "当前软件未向 Windows 暴露文字选区，或尚未选中文字。可先复制后使用剪贴板翻译。");
        }
        catch (Exception)
        {
            return new SelectionReadResult(
                false,
                string.Empty,
                "无法读取当前应用的选中文本（可能为管理员权限窗口或自绘界面）。可先复制后使用剪贴板翻译。");
        }
    }
}
