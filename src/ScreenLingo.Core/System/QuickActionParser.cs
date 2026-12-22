namespace ScreenLingo.Core.System;

public enum QuickActionKind
{
    None,
    Fullscreen,
    Capture,
    Selection,
    Clipboard,
    Settings
}

public static class QuickActionParser
{
    private const string Prefix = "--quick-action=";

    public static QuickActionKind Parse(IEnumerable<string>? args)
    {
        if (args is null)
        {
            return QuickActionKind.None;
        }

        foreach (string arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg) || !arg.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string value = arg[Prefix.Length..].Trim().ToLowerInvariant();
            switch (value)
            {
                case "fullscreen":
                    return QuickActionKind.Fullscreen;
                case "capture":
                    return QuickActionKind.Capture;
                case "selection":
                    return QuickActionKind.Selection;
                case "clipboard":
                    return QuickActionKind.Clipboard;
                case "settings":
                    return QuickActionKind.Settings;
            }
        }

        return QuickActionKind.None;
    }

    public static string ToArgument(QuickActionKind action) => action switch
    {
        QuickActionKind.Fullscreen => "--quick-action=fullscreen",
        QuickActionKind.Capture => "--quick-action=capture",
        QuickActionKind.Selection => "--quick-action=selection",
        QuickActionKind.Clipboard => "--quick-action=clipboard",
        QuickActionKind.Settings => "--quick-action=settings",
        _ => string.Empty
    };
}
