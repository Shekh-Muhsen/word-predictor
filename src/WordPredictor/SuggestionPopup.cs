using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor;

/// <summary>
/// The slim suggestion bar shown beside the caret. It never takes focus: clicks on it are
/// handled without activating it, so the keyboard stays in the app the user is typing in.
/// </summary>
internal sealed class SuggestionPopup : Form
{
    private IReadOnlyList<string> _items = [];
    private int _hover = -1;
    private int _selected;
    private string? _caption;
    private string? _acceptLabel;
    private AppSettings _settings;
    private Font _font = SystemFonts.MessageBoxFont!;
    private Font _strong = SystemFonts.MessageBoxFont!;
    private Font _small = SystemFonts.MessageBoxFont!;
    private Font _latinFont = SystemFonts.MessageBoxFont!, _latinStrong = SystemFonts.MessageBoxFont!;
    private Font _banglaFont = SystemFonts.MessageBoxFont!, _banglaStrong = SystemFonts.MessageBoxFont!;
    private Rectangle _captionRect;
    private readonly List<Rectangle> _itemRects = [];
    private Palette _p = Palette.Light;
    private bool _roundedByDwm;

    private const TextFormatFlags TextFlags =
        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

    public event Action<int>? ItemClicked;
    public bool IsShown { get; private set; }

    public SuggestionPopup(AppSettings settings)
    {
        _settings = settings;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        _ = Handle; // create the window now so the first show is instant
        ApplySettings(settings);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Windows 11: native rounded corners and a hairline border drawn by the compositor.
        int round = 3; // DWMWCP_ROUNDSMALL
        _roundedByDwm = DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)) == 0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }

    public void ApplySettings(AppSettings s)
    {
        _settings = s;
        var family = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text")
            ? new FontFamily("Segoe UI Variable Text")
            : SystemFonts.MessageBoxFont!.FontFamily;
        _latinFont = new Font(family, s.FontSize);
        _latinStrong = new Font(family, s.FontSize, FontStyle.Bold);
        _small = new Font(family, Math.Max(7f, s.FontSize * 0.72f));
        // Bangla needs a font with Bengali glyphs: Nirmala UI (Windows 8.1+) or Vrinda (older).
        var bn = new[] { "Nirmala UI", "Vrinda", "Shonar Bangla" }
            .FirstOrDefault(n => FontFamily.Families.Any(f => f.Name == n));
        var bnFamily = bn != null ? new FontFamily(bn) : family;
        _banglaFont = new Font(bnFamily, s.FontSize + 1.5f);
        _banglaStrong = new Font(bnFamily, s.FontSize + 1.5f, FontStyle.Bold);
        _font = _latinFont;
        _strong = _latinStrong;
        _p = s.Theme switch
        {
            ThemeMode.Dark => Palette.Dark,
            ThemeMode.Light => Palette.Light,
            _ => SystemUsesDarkTheme() ? Palette.Dark : Palette.Light
        };
        // Layered (semi-transparent) windows lose the rounded corners, so only use it when asked.
        if (s.OpacityPercent < 100) Opacity = Math.Clamp(s.OpacityPercent, 40, 99) / 100.0;
        BackColor = _p.Back;
        if (_roundedByDwm)
        {
            int border = ColorTranslator.ToWin32(_p.Border);
            DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int)); // DWMWA_BORDER_COLOR
        }
        Invalidate();
    }

    private static bool SystemUsesDarkTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }

    private string AcceptLabel => _acceptLabel ?? _settings.AcceptKey switch
    {
        AcceptKey.Enter => "Enter",
        AcceptKey.Insert => "Ins",
        _ => "Tab"
    };

    public int Selected => _selected;

    /// <param name="caption">Optional muted text before the items (the Banglish being typed).</param>
    /// <param name="acceptLabel">Key shown on the highlighted item's badge; defaults to the accept key.</param>
    public void ShowAt(Rectangle caret, IReadOnlyList<string> items, string? caption = null, string? acceptLabel = null)
    {
        _items = items;
        _hover = -1;
        _selected = 0;
        _caption = string.IsNullOrEmpty(caption) ? null : caption;
        _acceptLabel = acceptLabel;
        bool bangla = items.Any(s => s.Any(c => c is >= 'ঀ' and <= '৿'));
        _font = bangla ? _banglaFont : _latinFont;
        _strong = bangla ? _banglaStrong : _latinStrong;
        var size = Measure();
        var screen = Screen.FromRectangle(caret).WorkingArea;
        const int gap = 3;

        int x = caret.Left - 6;
        int above = caret.Top - size.Height - gap;
        int below = caret.Bottom + gap;
        int y = _settings.Position == PopupPosition.Above
            ? (above >= screen.Top ? above : below)
            : (below + size.Height <= screen.Bottom ? below : above);
        x = Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - size.Width));
        y = Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - size.Height));

        SetWindowPos(Handle, HWND_TOPMOST, x, y, size.Width, size.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        IsShown = true;
        Invalidate();
    }

    public void HidePopup()
    {
        if (!IsShown) return;
        ShowWindow(Handle, SW_HIDE);
        IsShown = false;
    }

    public bool ContainsScreenPoint(Point p) => IsShown && Bounds.Contains(p);

    /// <summary>Moves the highlight (arrow keys while typing Bangla).</summary>
    public void SetSelected(int index)
    {
        if (_items.Count == 0) return;
        _selected = (index % _items.Count + _items.Count) % _items.Count;
        // The badge and number labels change width, so re-measure in place.
        var size = Measure();
        SetWindowPos(Handle, HWND_TOPMOST, Left, Top, size.Width, size.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        Invalidate();
    }

    // Width of the little "Tab" key badge after the top word.
    private Size KeyCapSize()
    {
        var t = TextRenderer.MeasureText(AcceptLabel, _small, Size.Empty, TextFlags);
        return new Size(t.Width + 8, t.Height + 2);
    }

    private int ItemWidth(int i)
    {
        int w = TextRenderer.MeasureText(_items[i], i == _selected ? _strong : _font, Size.Empty, TextFlags).Width + 20;
        if (!_settings.ShowKeyHints || AcceptLabel.Length == 0) return w;
        if (i == _selected) return w + KeyCapSize().Width + 6;
        if (_settings.CtrlNumberSelect) w += TextRenderer.MeasureText("9", _small, Size.Empty, TextFlags).Width + 4;
        return w;
    }

    private Size Measure()
    {
        _itemRects.Clear();
        const int pad = 3;
        int rowH = Math.Max(TextRenderer.MeasureText("Ag", _strong, Size.Empty, TextFlags).Height,
                            TextRenderer.MeasureText("Ag", _latinStrong, Size.Empty, TextFlags).Height) + 10;
        int captionW = _caption == null ? 0 : TextRenderer.MeasureText(_caption, _latinFont, Size.Empty, TextFlags).Width + 16;

        if (_settings.Layout == PopupLayout.Horizontal)
        {
            _captionRect = new Rectangle(pad, pad, captionW, rowH);
            int x = pad + captionW;
            for (int i = 0; i < _items.Count; i++)
            {
                int w = ItemWidth(i);
                _itemRects.Add(new Rectangle(x, pad, w, rowH));
                x += w;
            }
            return new Size(x + pad, rowH + pad * 2);
        }

        int width = Enumerable.Range(0, _items.Count).Select(ItemWidth).DefaultIfEmpty(100).Max() + 12;
        width = Math.Max(Math.Max(width, 140), captionW);
        int y = pad;
        _captionRect = new Rectangle(pad, pad, width, _caption == null ? 0 : rowH - 4);
        y += _captionRect.Height;
        for (int i = 0; i < _items.Count; i++)
        {
            _itemRects.Add(new Rectangle(pad, y, width, rowH));
            y += rowH;
        }
        return new Size(width + pad * 2, y + pad);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_p.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!_roundedByDwm)
            using (var border = new Pen(_p.Border)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

        bool horizontal = _settings.Layout == PopupLayout.Horizontal;
        if (_caption != null)
        {
            var cr = _captionRect;
            TextRenderer.DrawText(g, _caption, _latinFont, new Rectangle(cr.Left + 8, cr.Top, cr.Width - 8, cr.Height), _p.Muted, TextFlags);
            if (horizontal)
                using (var sep = new Pen(_p.Border)) g.DrawLine(sep, cr.Right - 1, cr.Top + 5, cr.Right - 1, cr.Bottom - 5);
        }
        for (int i = 0; i < _itemRects.Count && i < _items.Count; i++)
        {
            var r = _itemRects[i];
            bool top = i == _selected;

            if (top || i == _hover)
            {
                using var fill = new SolidBrush(i == _hover && !top ? _p.Hover : _p.Selected);
                using var path = RoundRect(Rectangle.Inflate(r, -1, -1), 4);
                g.FillPath(fill, path);
            }
            else if (horizontal && i > 0 && i - 1 != _hover && i - 1 != _selected)
            {
                using var sep = new Pen(_p.Border);
                g.DrawLine(sep, r.Left, r.Top + 7, r.Left, r.Bottom - 7);
            }

            int x = r.Left + 10;
            if (!top && _settings.ShowKeyHints && _settings.CtrlNumberSelect && AcceptLabel.Length > 0)
            {
                var n = (i + 1).ToString();
                var ns = TextRenderer.MeasureText(n, _small, Size.Empty, TextFlags);
                TextRenderer.DrawText(g, n, _small, new Rectangle(x, r.Top, ns.Width, r.Height), _p.Muted, TextFlags);
                x += ns.Width + 4;
            }

            var font = top ? _strong : _font;
            var ws = TextRenderer.MeasureText(_items[i], font, Size.Empty, TextFlags);
            TextRenderer.DrawText(g, _items[i], font, new Rectangle(x, r.Top, ws.Width + 2, r.Height), top ? _p.Accent : _p.Text, TextFlags);
            x += ws.Width + 6;

            if (top && _settings.ShowKeyHints && AcceptLabel.Length > 0)
            {
                var cap = KeyCapSize();
                var capRect = horizontal
                    ? new Rectangle(x, r.Top + (r.Height - cap.Height) / 2, cap.Width, cap.Height)
                    : new Rectangle(r.Right - cap.Width - 8, r.Top + (r.Height - cap.Height) / 2, cap.Width, cap.Height);
                using (var path = RoundRect(capRect, 3))
                using (var pen = new Pen(_p.KeyCap))
                    g.DrawPath(pen, path);
                TextRenderer.DrawText(g, AcceptLabel, _small, capRect, _p.Muted,
                    TextFlags | TextFormatFlags.HorizontalCenter);
            }
        }
    }

    private static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = _itemRects.FindIndex(r => r.Contains(e.Location));
        if (h != _hover) { _hover = h; Invalidate(); }
        Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover != -1) { _hover = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int i = _itemRects.FindIndex(r => r.Contains(e.Location));
        if (i >= 0 && e.Button == MouseButtons.Left) ItemClicked?.Invoke(i);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private sealed record Palette(Color Back, Color Border, Color Text, Color Muted, Color Accent, Color Selected, Color Hover, Color KeyCap)
    {
        public static readonly Palette Light = new(
            Back: Color.FromArgb(255, 255, 255), Border: Color.FromArgb(218, 220, 224), Text: Color.FromArgb(32, 33, 36),
            Muted: Color.FromArgb(118, 124, 134), Accent: Color.FromArgb(0, 90, 158), Selected: Color.FromArgb(232, 241, 251),
            Hover: Color.FromArgb(243, 244, 246), KeyCap: Color.FromArgb(190, 196, 205));

        public static readonly Palette Dark = new(
            Back: Color.FromArgb(43, 43, 46), Border: Color.FromArgb(66, 67, 72), Text: Color.FromArgb(235, 236, 239),
            Muted: Color.FromArgb(150, 154, 162), Accent: Color.FromArgb(118, 185, 255), Selected: Color.FromArgb(46, 62, 82),
            Hover: Color.FromArgb(56, 57, 62), KeyCap: Color.FromArgb(96, 99, 106));
    }
}
