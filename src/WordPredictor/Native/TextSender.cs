using System.Runtime.InteropServices;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor.Native;

/// <summary>Types text into whichever window has focus, as if the user typed it.</summary>
internal static class TextSender
{
    public static void Send(int backspaces, string text)
    {
        var inputs = new List<INPUT>();

        // If the user is still holding Ctrl (Ctrl+1..9 picks a word), release it first so that
        // our Backspace isn't read as Ctrl+Backspace (delete word) and letters aren't shortcuts.
        foreach (ushort vk in new ushort[] { 0xA2, 0xA3 }) // left/right Ctrl
            if ((GetAsyncKeyState(vk) & 0x8000) != 0)
                inputs.Add(Key(vk, 0, KEYEVENTF_KEYUP));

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
        if (inputs.Count > 0)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    private static INPUT Key(ushort vk, ushort scan, uint flags) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = OwnInputTag } }
    };
}
