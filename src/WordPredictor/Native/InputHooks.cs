using System.Runtime.InteropServices;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor.Native;

/// <summary>A key press seen by the global keyboard hook.</summary>
internal readonly record struct KeyPress(Keys Key, bool Ctrl, bool Alt, bool Shift, bool Win, string Text);

/// <summary>
/// Global low-level keyboard and mouse hooks. Must be created on a thread with a message loop
/// (the UI thread). Keystrokes are only inspected in memory; nothing is logged or stored.
/// Keys typed by this app itself (tagged with <see cref="OwnInputTag"/>) are ignored.
/// </summary>
internal sealed class InputHooks : IDisposable
{
    // Held in fields so the GC never collects the delegates while Windows still calls them.
    private readonly LowLevelProc _keyboardProc;
    private readonly LowLevelProc _mouseProc;
    private IntPtr _keyboardHook, _mouseHook;
    private readonly byte[] _keyState = new byte[256];
    private readonly char[] _chars = new char[8];

    /// <summary>Called for every real key press. Return true to swallow the key.</summary>
    public Func<KeyPress, bool>? KeyDown;

    /// <summary>Called on every real mouse button press, with the screen position.</summary>
    public Action<Point>? MouseDown;

    public InputHooks()
    {
        _keyboardProc = KeyboardCallback;
        _mouseProc = MouseCallback;
        var module = GetModuleHandle(null);
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, module, 0);
        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, module, 0);
        if (_keyboardHook == IntPtr.Zero)
            throw new InvalidOperationException("Could not install keyboard hook (error " + Marshal.GetLastWin32Error() + ").");
    }

    private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN))
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            if (info.dwExtraInfo != OwnInputTag && KeyDown != null)
            {
                bool ctrl = Down(0x11), alt = Down(0x12), shift = Down(0x10);
                bool win = Down(0x5B) || Down(0x5C);
                string text = Translate(info, ctrl, alt, shift);
                try
                {
                    if (KeyDown(new KeyPress((Keys)info.vkCode, ctrl, alt, shift, win, text)))
                        return 1;
                }
                catch { /* never let an exception break the user's typing */ }
            }
        }
        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private string Translate(KBDLLHOOKSTRUCT info, bool ctrl, bool alt, bool shift)
    {
        // Ctrl/Alt shortcuts don't type anything, except AltGr (Ctrl+Alt) on some layouts.
        // VK_PACKET: a character sent by a software keyboard; the character is in the scan code.
        if (info.vkCode == 0xE7) return info.scanCode is > 0 and < 0x10000 ? ((char)info.scanCode).ToString() : "";
        if ((ctrl || alt) && !(ctrl && alt)) return "";
        Array.Clear(_keyState);
        if (shift) _keyState[0x10] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) _keyState[0x14] = 0x01; // Caps Lock
        if (ctrl && alt) { _keyState[0x11] = 0x80; _keyState[0x12] = 0x80; }

        var fg = GetForegroundWindow();
        var layout = GetKeyboardLayout(GetWindowThreadProcessId(fg, out _));
        // Flag 0x4: do not change the keyboard state, so dead keys keep working in the target app.
        int n = ToUnicodeEx(info.vkCode, info.scanCode, _keyState, _chars, _chars.Length, 0x4, layout);
        return n > 0 ? new string(_chars, 0, n) : "";
    }

    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == WM_LBUTTONDOWN || wParam == WM_RBUTTONDOWN || wParam == WM_MBUTTONDOWN))
        {
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            if (info.dwExtraInfo != OwnInputTag)
            {
                try { MouseDown?.Invoke(new Point(info.pt.X, info.pt.Y)); } catch { }
            }
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_keyboardHook != IntPtr.Zero) { UnhookWindowsHookEx(_keyboardHook); _keyboardHook = IntPtr.Zero; }
        if (_mouseHook != IntPtr.Zero) { UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
    }
}
