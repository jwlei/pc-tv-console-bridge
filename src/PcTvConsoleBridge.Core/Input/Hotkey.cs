namespace PcTvConsoleBridge.Core.Input;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>A global hotkey such as "Alt+Shift+Z" or "Alt+Oem102" (the &lt; key left of Z on ISO keyboards).</summary>
public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey, string Text)
{
    private static readonly Dictionary<string, int> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Oem102"] = 0xE2, ["Space"] = 0x20, ["Enter"] = 0x0D, ["Tab"] = 0x09, ["Escape"] = 0x1B, ["Esc"] = 0x1B,
        ["Home"] = 0x24, ["End"] = 0x23, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Pause"] = 0x13,
        ["OemComma"] = 0xBC, ["OemPeriod"] = 0xBE, ["OemMinus"] = 0xBD, ["OemPlus"] = 0xBB,
        ["Oem1"] = 0xBA, ["Oem2"] = 0xBF, ["Oem3"] = 0xC0, ["Oem4"] = 0xDB, ["Oem5"] = 0xDC, ["Oem6"] = 0xDD, ["Oem7"] = 0xDE,
    };

    /// <summary>How the hotkey is shown to people: "Oem102" is the "&lt;" key.</summary>
    public string Display => Text.Replace("Oem102", "<", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses "Ctrl+Alt+T". Needs at least one modifier (a bare key would block normal typing).
    /// Null when the text isn't a valid hotkey; empty text = no hotkey.</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(p => p.Length == 0))
        {
            return null;
        }
        HotkeyModifiers mods = HotkeyModifiers.None;
        foreach (string p in parts[..^1])
        {
            HotkeyModifiers m = p.ToUpperInvariant() switch
            {
                "ALT" => HotkeyModifiers.Alt,
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "SHIFT" => HotkeyModifiers.Shift,
                "WIN" or "WINDOWS" => HotkeyModifiers.Win,
                _ => HotkeyModifiers.None,
            };
            if (m == HotkeyModifiers.None || (mods & m) != 0)
            {
                return null;
            }
            mods |= m;
        }
        int? vk = KeyCode(parts[^1]);
        return vk is null ? null : new Hotkey(mods, vk.Value, text.Trim());
    }

    private static int? KeyCode(string key)
    {
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
        {
            return char.ToUpperInvariant(key[0]);   // VK_A..VK_Z, VK_0..VK_9 equal their ASCII codes
        }
        if (key.Length is 2 or 3 && (key[0] is 'F' or 'f') && int.TryParse(key.AsSpan(1), out int f) && f is >= 1 and <= 24)
        {
            return 0x70 + f - 1;
        }
        return NamedKeys.TryGetValue(key, out int vk) ? vk : null;
    }
}
