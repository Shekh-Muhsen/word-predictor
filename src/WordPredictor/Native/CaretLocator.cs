using System.Runtime.InteropServices;
using static WordPredictor.Native.NativeMethods;
using static WordPredictor.Native.UiAutomation;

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

        IUIAutomationElement? focused = null;
        if (useUiAutomation)
        {
            try
            {
                focused = Instance?.GetFocusedElement();
                password = focused?.GetCurrentPropertyValue(UIA_IsPasswordPropertyId) is true;
            }
            catch { focused = null; }
        }

        try
        {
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
        }
        finally
        {
            if (focused != null) Marshal.ReleaseComObject(focused);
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

    private static Rectangle? FromUiAutomation(IUIAutomationElement element)
    {
        object? pattern = null;
        IUIAutomationTextRangeArray? selection = null;
        IUIAutomationTextRange? range = null, before = null;
        try
        {
            pattern = element.GetCurrentPattern(UIA_TextPatternId);
            if (pattern is not IUIAutomationTextPattern text) return null;
            selection = text.GetSelection();
            if (selection.Length == 0) return null;
            range = selection.GetElement(0);

            // Rectangles come as [left, top, width, height] * n.
            if (LastRect(range.GetBoundingRectangles()) is { } r) return r;

            // An empty selection has no rectangle: measure the character just before the caret.
            before = range.Clone();
            before.MoveEndpointByUnit(0, 0, -1);
            return LastRect(before.GetBoundingRectangles());
        }
        catch { return null; }
        finally
        {
            foreach (var o in new object?[] { before, range, selection, pattern })
                if (o != null) Marshal.ReleaseComObject(o);
        }
    }

    private static Rectangle? LastRect(double[]? r)
    {
        if (r == null || r.Length < 4 || r[^1] <= 0) return null;
        double left = r[^4], top = r[^3], width = r[^2], height = r[^1];
        return new Rectangle((int)(left + width), (int)top, 1, (int)height);
    }
}
