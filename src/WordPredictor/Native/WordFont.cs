using System.Runtime.InteropServices;

namespace WordPredictor.Native;

/// <summary>
/// Sets the font at the cursor in a running Microsoft Word, the way Bijoy does, so Bangla shows
/// in the chosen Bangla font. Word draws Bangla (a "complex script") with its separate Complex
/// Scripts font, not the font shown in the font box, so for Unicode text both are set.
/// Uses Word's own automation interface; nothing else in the document is touched.
/// </summary>
internal static class WordFont
{
    [DllImport("ole32.dll")]
    private static extern int CLSIDFromProgID([MarshalAs(UnmanagedType.LPWStr)] string progId, out Guid clsid);

    [DllImport("oleaut32.dll")]
    private static extern int GetActiveObject(ref Guid clsid, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] out object? obj);

    /// <summary>Sets the insertion font. Returns the Latin font that was there before, or null if nothing changed or Word isn't reachable.</summary>
    public static string? Apply(string font, bool complexScript)
    {
        object? word = null;
        try
        {
            word = ActiveWord();
            if (word == null) return null;
            dynamic f = ((dynamic)word).Selection.Font;
            string previous = f.Name;
            bool changed = false;
            if (!string.Equals(previous, font, StringComparison.OrdinalIgnoreCase)) { f.Name = font; changed = true; }
            if (complexScript)
            {
                string bi = f.NameBi;
                if (!string.Equals(bi, font, StringComparison.OrdinalIgnoreCase)) f.NameBi = font;
            }
            return changed ? previous : null;
        }
        catch { return null; } // Word busy (a dialog open), or not installed
        finally
        {
            if (word != null) Marshal.ReleaseComObject(word);
        }
    }

    /// <summary>Puts <paramref name="previous"/> back if the cursor is still in <paramref name="ours"/>.</summary>
    public static void Restore(string ours, string previous)
    {
        object? word = null;
        try
        {
            word = ActiveWord();
            if (word == null) return;
            dynamic f = ((dynamic)word).Selection.Font;
            if (string.Equals((string)f.Name, ours, StringComparison.OrdinalIgnoreCase)) f.Name = previous;
        }
        catch { }
        finally
        {
            if (word != null) Marshal.ReleaseComObject(word);
        }
    }

    private static object? ActiveWord()
    {
        if (CLSIDFromProgID("Word.Application", out var clsid) != 0) return null;
        return GetActiveObject(ref clsid, IntPtr.Zero, out var obj) == 0 ? obj : null;
    }
}
