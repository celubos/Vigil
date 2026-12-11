namespace Vigil.Core;

internal sealed record Hotkey(bool Ctrl, bool Alt, bool Shift, string Key)
{
    internal static Hotkey? Parse(string? text)
    {
        bool ctrl = false, alt = false, shift = false;
        string? key = null;
        foreach (string part in (text ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL": ctrl = true; break;
                case "ALT": alt = true; break;
                case "SHIFT": shift = true; break;
                default:
                    if (key is not null || Code(part) == 0) return null;
                    key = part.ToUpperInvariant();
                    break;
            }
        }
        var made = key is null ? null : new Hotkey(ctrl, alt, shift, key);
        return made?.Problem is null ? made : null;
    }

    internal string? Problem =>
        (Ctrl ? 1 : 0) + (Alt ? 1 : 0) + (Shift ? 1 : 0) < 2 ? "Use at least two of Ctrl, Alt and Shift."
        : Code(Key) == 0 ? "Use a letter, a number or an F-key."
        : null;

    internal short ShortcutCode => (short)(Code(Key) | ((Shift ? 1 : 0) | (Ctrl ? 2 : 0) | (Alt ? 4 : 0)) << 8);

    private static int Code(string key)
    {
        if (key.Length == 1 && char.ToUpperInvariant(key[0]) is var c && (c is >= 'A' and <= 'Z' or >= '0' and <= '9')) return c;
        return key.Length is 2 or 3 && char.ToUpperInvariant(key[0]) == 'F' && int.TryParse(key[1..], out int n) && n is >= 1 and <= 12 ? 0x6F + n : 0;
    }

    public override string ToString() => string.Join("+", new[] { Ctrl ? "Ctrl" : "", Alt ? "Alt" : "", Shift ? "Shift" : "", Key }.Where(s => s.Length > 0));
}
