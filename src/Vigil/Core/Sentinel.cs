using System.Runtime.InteropServices;

namespace Vigil.Core;

internal enum InputKind
{
    Digit, Backspace, Enter, Escape,
    Char,
    Key,
    Quiet,
    Pointer
}

internal readonly record struct InputEvent(InputKind Kind, char Text = '\0');

internal sealed class Sentinel : IDisposable
{
    internal event Action<InputEvent>? Input;
    internal event Action<string>? SecureDesktop;
    internal event Action<bool>? SessionLockChanged;
    internal event Action? Tick;

    private readonly Thread thread;
    private readonly Native.HookProc keyboardProc, mouseProc;
    private readonly ManualResetEventSlim ready = new();
    private readonly HashSet<uint> swallowedKeys = new();
    private readonly HashSet<int> swallowedButtons = new();
    private uint threadId;
    private nint keyboardHook, mouseHook;
    private volatile bool armed;
    private volatile bool standingAside;
    private volatile bool onSecureDesktop;
    private bool? sessionLocked;
    private long lastPointer;
    private int lastX = int.MinValue, lastY = int.MinValue;
    private int sessionPoll;
    private readonly Typist? typist;
    private readonly string? keyboard;

    internal Sentinel(bool words = false, string? keyboard = null)
    {
        if (words) typist = new Typist();
        this.keyboard = keyboard;
        keyboardProc = OnKeyboard;
        mouseProc = OnMouse;
        thread = new Thread(Loop) { IsBackground = true, Name = "Vigil sentinel", Priority = ThreadPriority.Highest };
    }

    internal bool CapsLock => typist?.Caps == true;

    internal bool OnSecureDesktop => onSecureDesktop;

    internal void Start()
    {
        thread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(5)) || keyboardHook == 0 || mouseHook == 0)
            throw new InvalidOperationException("Vigil could not install its keyboard and mouse guard (error " + Marshal.GetLastWin32Error() + ").");
    }

    internal void Arm()
    {
        if (Native.GetCursorPos(out var p)) { lastX = p.X; lastY = p.Y; }
        armed = true;
    }
    internal void Disarm() => armed = false;

    private void Loop()
    {
        threadId = Native.GetCurrentThreadId();
        typist?.Start(keyboard);
        nint module = Native.GetModuleHandleW(null);
        keyboardHook = Native.SetWindowsHookExW(Native.WH_KEYBOARD_LL, keyboardProc, module, 0);
        mouseHook = Native.SetWindowsHookExW(Native.WH_MOUSE_LL, mouseProc, module, 0);
        Native.SetTimer(0, 0, 100, 0);
        ready.Set();
        while (Native.GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            if (msg.Message == Native.WM_TIMER && msg.Hwnd == 0)
            {
                Poll();
                continue;
            }
            Native.TranslateMessage(ref msg);
            Native.DispatchMessageW(ref msg);
        }
        if (keyboardHook != 0) Native.UnhookWindowsHookEx(keyboardHook);
        if (mouseHook != 0) Native.UnhookWindowsHookEx(mouseHook);
    }

    private void Poll()
    {
        try
        {
            bool onDefault = Power.InputOnDefaultDesktop(out string name);
            if (!onDefault && !onSecureDesktop)
            {
                onSecureDesktop = true;
                SecureDesktop?.Invoke(name);
            }
            else if (onDefault && onSecureDesktop)
            {
                onSecureDesktop = false;
            }

            if (++sessionPoll % 2 == 0)
            {
                bool? locked = Power.SessionLocked();
                Look(locked);
                if (locked is not null && locked != sessionLocked)
                {
                    bool first = sessionLocked is null;
                    sessionLocked = locked;
                    if (!first || locked == true) SessionLockChanged?.Invoke(locked.Value);
                }
            }

            Tick?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Write("Sentinel poll error: " + ex.Message);
        }
    }

    internal void Look(bool? windowsLocked)
    {
        if (windowsLocked is { } locked) standingAside = locked;
    }

    internal unsafe nint OnKeyboard(int code, nint wParam, nint lParam)
    {
        if (code < 0 || !armed || standingAside) return Native.CallNextHookEx(0, code, wParam, lParam);
        var k = *(Native.KbdLL*)lParam;
        if (Remote.Allowed && Remote.IsRemoteInput((k.Flags & Native.LLKHF_INJECTED) != 0, k.Extra))
            return Native.CallNextHookEx(0, code, wParam, lParam);
        bool up = (k.Flags & Native.LLKHF_UP) != 0;
        bool modifier = typist?.Modifier(k.VkCode, !up) == true;
        if (up)
        {
            return swallowedKeys.Remove(k.VkCode) ? 1 : Native.CallNextHookEx(0, code, wParam, lParam);
        }
        swallowedKeys.Add(k.VkCode);
        Raise(typist is null ? Classify(k) : Read(k, modifier));
        return 1;
    }

    private InputEvent Read(in Native.KbdLL k, bool modifier)
    {
        if (modifier) return new(InputKind.Quiet);
        var plain = Classify(k);
        if (plain.Kind is InputKind.Backspace or InputKind.Enter or InputKind.Escape or InputKind.Quiet) return plain;
        if (typist!.Character(k.VkCode, k.ScanCode) is char c) return new(InputKind.Char, c);
        return plain.Kind == InputKind.Digit ? plain : new(InputKind.Quiet);
    }

    private static InputEvent Classify(in Native.KbdLL k)
    {
        uint vk = k.VkCode;
        bool extended = (k.Flags & Native.LLKHF_EXTENDED) != 0;
        if (vk == 0xE7) return k.ScanCode is >= '0' and <= '9' ? new(InputKind.Digit, (char)k.ScanCode) : new(InputKind.Key);
        if (vk is >= 0x30 and <= 0x39) return new(InputKind.Digit, (char)('0' + (vk - 0x30)));
        if (vk is >= 0x60 and <= 0x69) return new(InputKind.Digit, (char)('0' + (vk - 0x60)));
        if (!extended)
        {
            char d = k.ScanCode switch
            {
                0x52 => '0', 0x4F => '1', 0x50 => '2', 0x51 => '3', 0x4B => '4',
                0x4C => '5', 0x4D => '6', 0x47 => '7', 0x48 => '8', 0x49 => '9', _ => '\0'
            };
            if (d != '\0' && vk is not (>= 0x30 and <= 0x39)) return new(InputKind.Digit, d);
        }
        return vk switch
        {
            0x08 => new(InputKind.Backspace),
            0x0D => new(InputKind.Enter),
            0x1B => new(InputKind.Escape),
            0x2E => new(InputKind.Escape),
            >= 0x10 and <= 0x1A or 0x5B or 0x5C or 0x5F or 0x90 or 0x91 or >= 0xA0 and <= 0xB7 or 0xFF => new(InputKind.Quiet),
            _ => new(InputKind.Key)
        };
    }

    internal unsafe nint OnMouse(int code, nint wParam, nint lParam)
    {
        if (code < 0 || !armed || standingAside) return Native.CallNextHookEx(0, code, wParam, lParam);
        int msg = (int)wParam;
        var m = *(Native.MsLL*)lParam;
        bool injected = (m.Flags & Native.LLMHF_INJECTED) != 0;
        if (Remote.Allowed && (Remote.IsRemoteInput(injected, m.Extra) || (injected && msg == 0x0200 && Remote.Active)))
        {
            lastX = m.X; lastY = m.Y;
            return Native.CallNextHookEx(0, code, wParam, lParam);
        }
        switch (msg)
        {
            case 0x0200:
                if (m.X == lastX && m.Y == lastY) return Native.CallNextHookEx(0, code, wParam, lParam);
                lastX = m.X; lastY = m.Y;
                long now = Environment.TickCount64;
                if (now - lastPointer > 120) { lastPointer = now; Raise(new(InputKind.Pointer)); }
                if (Remote.Active) return 1;
                return Native.CallNextHookEx(0, code, wParam, lParam);
            case 0x0201 or 0x0204 or 0x0207 or 0x020B:
                swallowedButtons.Add(msg);
                Raise(new(InputKind.Pointer));
                return 1;
            case 0x0202 or 0x0205 or 0x0208 or 0x020C:
                return swallowedButtons.Remove(msg - 1) ? 1 : Native.CallNextHookEx(0, code, wParam, lParam);
            case 0x020A or 0x020E:
                Raise(new(InputKind.Pointer));
                return 1;
            default:
                return 1;
        }
    }

    private void Raise(InputEvent e)
    {
        try { Input?.Invoke(e); }
        catch (Exception ex) { Log.Write("Input handler error: " + ex.Message); }
    }

    public void Dispose()
    {
        armed = false;
        if (threadId != 0) Native.PostThreadMessageW(threadId, Native.WM_QUIT, 0, 0);
    }
}
