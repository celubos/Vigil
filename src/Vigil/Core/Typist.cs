using System.Globalization;

namespace Vigil.Core;

internal sealed class Typist
{
    private nint layout;
    private bool leftShift, rightShift, control, alt, altGr, capsDown;

    internal bool Caps { get; private set; }

    internal Typist(nint layout = 0) => this.layout = layout;

    internal void Start(string? keyboard)
    {
        layout = Find(keyboard);
        Caps = (Native.GetKeyState(0x14) & 1) != 0;
        leftShift = Held(0xA0);
        rightShift = Held(0xA1);
        control = Held(0x11);
        alt = Held(0xA4);
        altGr = Held(0xA5);
    }

    private static bool Held(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    internal bool Modifier(uint vk, bool down)
    {
        switch (vk)
        {
            case 0x10 or 0xA0: leftShift = down; return true;
            case 0xA1: rightShift = down; return true;
            case 0x11 or 0xA2 or 0xA3: control = down; return true;
            case 0x12 or 0xA4: alt = down; return true;
            case 0xA5: altGr = down; return true;
            case 0x14:
                if (down && !capsDown) Caps = !Caps;
                capsDown = down;
                return true;
            default: return false;
        }
    }

    internal char? Character(uint vk, uint scan)
    {
        if (vk == 0xE7) return Usable((char)scan);
        if ((control || alt) && !altGr) return null;
        return Translate(vk, scan, leftShift || rightShift, Caps, altGr, layout);
    }

    private static unsafe char? Translate(uint vk, uint scan, bool shift, bool caps, bool altGr, nint layout)
    {
        byte* state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        if (shift) state[0x10] = 0x80;
        if (caps) state[0x14] = 1;
        if (altGr) state[0x11] = state[0x12] = 0x80;
        char* buffer = stackalloc char[8];
        int n = Native.ToUnicodeEx(vk, scan, state, buffer, 8, 4, layout);
        return n == 1 ? Usable(buffer[0]) : null;
    }

    private static char? Usable(char c) => char.IsControl(c) || char.IsSurrogate(c) ? null : c;

    internal static string CurrentKeyboard() => Current().ToString("X", CultureInfo.InvariantCulture);

    internal static bool CanType(string text) => CanType(text, Current());

    internal static bool CanType(string text, nint layout) => text.All(c =>
    {
        short key = Native.VkKeyScanExW(c, layout);
        if (key == -1) return false;
        int mods = key >> 8;
        bool ctrl = (mods & 2) != 0, alt = (mods & 4) != 0;
        return ctrl == alt && mods < 8 && Translate((uint)(key & 0xFF), 0, (mods & 1) != 0, false, ctrl, layout) == c;
    });

    private static nint Current()
    {
        nint layout = Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _));
        return layout != 0 ? layout : Native.GetKeyboardLayout(0);
    }

    private static unsafe nint Find(string? keyboard)
    {
        if (nint.TryParse(keyboard, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out nint wanted))
        {
            nint* list = stackalloc nint[32];
            int n = Native.GetKeyboardLayoutList(32, list);
            for (int i = 0; i < n; i++) if (list[i] == wanted) return wanted;
        }
        return Current();
    }
}
