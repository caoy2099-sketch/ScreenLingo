namespace ScreenLingo.Core.System;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0x0000,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
    NoRepeat = 0x4000
}

public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, uint VirtualKey, string KeyName)
{
    private static readonly Dictionary<string, uint> SpecialKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20,
        ["Tab"] = 0x09,
        ["Enter"] = 0x0D,
        ["Insert"] = 0x2D,
        ["Delete"] = 0x2E,
        ["Home"] = 0x24,
        ["End"] = 0x23,
        ["PageUp"] = 0x21,
        ["PageDown"] = 0x22,
        ["Up"] = 0x26,
        ["Down"] = 0x28,
        ["Left"] = 0x25,
        ["Right"] = 0x27,
        ["PrintScreen"] = 0x2C,
        ["OemTilde"] = 0xC0,
        ["`"] = 0xC0,
        ["-"] = 0xBD,
        ["="] = 0xBB,
        ["["] = 0xDB,
        ["]"] = 0xDD,
        [";"] = 0xBA,
        ["'"] = 0xDE,
        [","] = 0xBC,
        ["."] = 0xBE,
        ["/"] = 0xBF
    };

    public static bool TryParse(string? input, out HotkeyGesture gesture, out string? error)
    {
        gesture = default;
        error = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "快捷键不能为空。";
            return false;
        }

        var parts = input.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            error = "快捷键格式无效。";
            return false;
        }

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        uint? vk = null;
        string? canonicalKey = null;

        foreach (string rawPart in parts)
        {
            string part = rawPart.Trim();
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
                || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Control;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Alt;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Shift;
            }
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase)
                || part.Equals("Super", StringComparison.OrdinalIgnoreCase)
                || part.Equals("Meta", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotkeyModifiers.Win;
            }
            else
            {
                if (vk.HasValue)
                {
                    error = "快捷键只能包含一个主键。";
                    return false;
                }

                if (!TryParseKey(part, out uint parsedVk, out string parsedName))
                {
                    error = $"不支持的按键“{part}”。";
                    return false;
                }

                vk = parsedVk;
                canonicalKey = parsedName;
            }
        }

        if (!vk.HasValue || canonicalKey is null)
        {
            error = "快捷键必须包含一个主键（例如 Alt+Shift+S 或 F2）。";
            return false;
        }

        bool isFunctionKey = vk.Value is >= 0x70 and <= 0x87;
        if (modifiers == HotkeyModifiers.None && !isFunctionKey && vk.Value != 0x2C)
        {
            error = "非功能键必须搭配至少一个修饰键（Ctrl / Alt / Shift / Win）。";
            return false;
        }

        gesture = new HotkeyGesture(modifiers, vk.Value, canonicalKey);
        return true;
    }

    public string ToCanonicalString()
    {
        var tokens = new List<string>(4);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) tokens.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) tokens.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) tokens.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) tokens.Add("Win");
        tokens.Add(KeyName);
        return string.Join('+', tokens);
    }

    private static bool TryParseKey(string token, out uint vk, out string canonicalName)
    {
        vk = 0;
        canonicalName = string.Empty;

        if (token.Length == 1)
        {
            char upper = char.ToUpperInvariant(token[0]);
            if (upper is >= 'A' and <= 'Z')
            {
                vk = upper;
                canonicalName = upper.ToString();
                return true;
            }

            if (upper is >= '0' and <= '9')
            {
                vk = upper;
                canonicalName = upper.ToString();
                return true;
            }
        }

        if ((token.StartsWith('F') || token.StartsWith('f'))
            && int.TryParse(token[1..], out int fNumber)
            && fNumber is >= 1 and <= 24)
        {
            vk = (uint)(0x6F + fNumber);
            canonicalName = $"F{fNumber}";
            return true;
        }

        foreach (var pair in SpecialKeys)
        {
            if (pair.Key.Equals(token, StringComparison.OrdinalIgnoreCase))
            {
                vk = pair.Value;
                canonicalName = pair.Key;
                return true;
            }
        }

        return false;
    }
}
