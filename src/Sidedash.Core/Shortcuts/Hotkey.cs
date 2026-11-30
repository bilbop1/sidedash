namespace Sidedash.Core.Shortcuts;

public readonly record struct Hotkey(bool Ctrl, bool Alt, bool Shift, bool Win, ushort VirtualKey)
{
    /// <summary>Parses text like <c>Ctrl+Alt+Shift+F11</c>. The final key is A-Z, 0-9 or F1-F24; <see cref="VirtualKey"/> is the Win32 VK code.</summary>
    public static bool TryParse(string text, out Hotkey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        bool ctrl = false, alt = false, shift = false, win = false;
        ushort? vk = null;
        foreach (var raw in text.Split('+'))
        {
            var token = raw.Trim();
            switch (token.ToLowerInvariant())
            {
                case "ctrl" or "control": ctrl = true; continue;
                case "alt": alt = true; continue;
                case "shift": shift = true; continue;
                case "win": win = true; continue;
            }
            if (vk is not null || !TryKey(token, out var code)) return false;
            vk = code;
        }

        if (vk is null) return false;
        key = new Hotkey(ctrl, alt, shift, win, vk.Value);
        return true;
    }

    private static bool TryKey(string token, out ushort vk)
    {
        vk = 0;
        if (token.Length == 0) return false;
        if (token.Length == 1)
        {
            var c = char.ToUpperInvariant(token[0]);
            if (char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c))
            {
                vk = c;
                return true;
            }
            return false;
        }
        if ((token[0] is 'F' or 'f') && int.TryParse(token.AsSpan(1), System.Globalization.NumberStyles.None, null, out var n) && n is >= 1 and <= 24)
        {
            vk = (ushort)(0x70 + n - 1);
            return true;
        }
        return false;
    }
}