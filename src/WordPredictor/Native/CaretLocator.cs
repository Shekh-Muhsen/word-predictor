using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor.Native;

internal enum CaretSource { Win32, Accessibility, UIAutomation, Mouse }

internal sealed record CaretInfo(Rectangle Bounds, CaretSource Source, bool IsPasswordField);

/// <summary>
/// Finds the text caret of the focused control in another application. No single API works
/// everywhere, so it tries, in order: the Win32 system caret (classic apps, Notepad), the MSAA
/// caret object (many apps, Office), UI Automation text ranges (browsers, Electron, WPF, UWP),
/// and finally the mouse pointer.
/// Call it off the UI thread: the accessibility calls go to the other process.
/// </summary>
internal static class CaretLocator
{
    public static CaretInfo Locate(IntPtr foreground, bool useUiAutomation)
    {
        uint thread = GetWindowThreadProcessId(foreground, out _);
        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        IntPtr focus = foreground;
        bool password = false;

        AutomationElement? focused = null;
        if (useUiAutomation)
        {
            try
            {
                focused = AutomationElement.FocusedElement;
                password = focused?.Current.IsPassword == true;
            }
            catch { focused = null; }
        }

        if (GetGUIThreadInfo(thread, ref gti))
        {
            if (gti.hwndFocus != IntPtr.Zero) focus = gti.hwndFocus;
            var r = gti.rcCaret;
            if (gti.hwndCaret != IntPtr.Zero && (r.Right > r.Left || r.Bottom > r.Top))
            {
                var p = new POINT { X = r.Left, Y = r.Top };
                ClientToScreen(gti.hwndCaret, ref p);
                int h = Math.Max(r.Bottom - r.Top, 16);
                return new CaretInfo(new Rectangle(p.X, p.Y, Math.Max(r.Right - r.Left, 1), h), CaretSource.Win32, password);
            }
        }

        var msaa = FromMsaa(focus);
        if (msaa is { } m) return new CaretInfo(m, CaretSource.Accessibility, password);

        if (focused != null)
        {
            var uia = FromUiAutomation(focused);
            if (uia is { } u) return new CaretInfo(u, CaretSource.UIAutomation, password);
        }

        GetCursorPos(out var cur);
        return new CaretInfo(new Rectangle(cur.X, cur.Y, 1, 20), CaretSource.Mouse, password);
    }

    private static Rectangle? FromMsaa(IntPtr hwnd)
    {
        try
        {
            var iid = IID_IAccessible;
            if (AccessibleObjectFromWindow(hwnd, OBJID_CARET, ref iid, out var obj) != 0 || obj is not Accessibility.IAccessible acc)
                return null;
            acc.accLocation(out int l, out int t, out int w, out int h, 0);
            Marshal.ReleaseComObject(obj);
            if ((w == 0 && h == 0) || (l == 0 && t == 0)) return null;
            return new Rectangle(l, t, Math.Max(w, 1), Math.Max(h, 16));
        }
        catch { return null; }
    }

    private static Rectangle? FromUiAutomation(AutomationElement element)
    {
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var p) || p is not TextPattern text) return null;
            var selection = text.GetSelection();
            if (selection.Length == 0) return null;
            var range = selection[0];

            var rects = range.GetBoundingRectangles();
            if (rects.Length > 0 && rects[0].Height > 0)
            {
                var r = rects[^1];
                return new Rectangle((int)r.Right, (int)r.Top, 1, (int)r.Height);
            }

            // An empty selection has no rectangle: measure the character just before the caret.
            var before = range.Clone();
            before.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
            rects = before.GetBoundingRectangles();
            if (rects.Length > 0 && rects[0].Height > 0)
            {
                var r = rects[^1];
                return new Rectangle((int)r.Right, (int)r.Top, 1, (int)r.Height);
            }
        }
        catch { }
        return null;
    }
}
