using System.Runtime.InteropServices;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor.Native;

/// <summary>Types text into whichever window has focus, as if the user typed it.</summary>
internal static class TextSender
{
    /// <param name="backspaces">Characters to delete first.</param>
    /// <param name="text">Text to type.</param>
    /// <param name="replay">A key the hook held back, pressed again after the text (with Ctrl restored if it was down).</param>
    public static void Send(int backspaces, string text, Keys replay = Keys.None)
    {
        var inputs = new List<INPUT>();

        // If the user is still holding Ctrl (Ctrl+1..9 picks a word), release it first so that
        // our Backspace isn't read as Ctrl+Backspace (delete word) and letters aren't shortcuts.
        var released = new List<ushort>();
        foreach (ushort vk in new ushort[] { 0xA2, 0xA3 }) // left/right Ctrl
        {
            if ((GetAsyncKeyState(vk) & 0x8000) != 0)
            {
                inputs.Add(Key(vk, 0, KEYEVENTF_KEYUP));
                released.Add(vk);
            }
        }

        for (int i = 0; i < backspaces; i++)
        {
            inputs.Add(Key(0x08, 0, 0));
            inputs.Add(Key(0x08, 0, KEYEVENTF_KEYUP));
        }
        foreach (char c in text)
        {
            inputs.Add(Key(0, c, KEYEVENTF_UNICODE));
            inputs.Add(Key(0, c, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
        }
        if (replay != Keys.None)
        {
            foreach (var vk in released) inputs.Add(Key(vk, 0, 0));
            uint ext = IsExtended(replay) ? KEYEVENTF_EXTENDEDKEY : 0;
            inputs.Add(Key((ushort)replay, 0, ext));
            inputs.Add(Key((ushort)replay, 0, ext | KEYEVENTF_KEYUP));
        }
        if (inputs.Count > 0)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    private static bool IsExtended(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End
        or Keys.PageUp or Keys.PageDown or Keys.Insert or Keys.Delete;

    private static INPUT Key(ushort vk, ushort scan, uint flags) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = OwnInputTag } }
    };
}
