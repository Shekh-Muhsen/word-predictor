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
    private AppSettings _settings;
    private Font _font = SystemFonts.MessageBoxFont!;
    private Font _strong = SystemFonts.MessageBoxFont!;
    private Font _small = SystemFonts.MessageBoxFont!;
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
        _font = new Font(family, s.FontSize);
        _strong = new Font(family, s.FontSize, FontStyle.Bold);
        _small = new Font(family, Math.Max(7f, s.FontSize * 0.72f));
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

    private string AcceptLabel => _settings.AcceptKey switch
    {
        AcceptKey.Enter => "Enter",
        AcceptKey.Insert => "Ins",
        _ => "Tab"
    };

    public void ShowAt(Rectangle caret, IReadOnlyList<string> items)
    {
        _items = items;
        _hover = -1;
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

    // Width of the little "Tab" key badge after the top word.
    private Size KeyCapSize()
    {
        var t = TextRenderer.MeasureText(AcceptLabel, _small, Size.Empty, TextFlags);
        return new Size(t.Width + 8, t.Height + 2);
    }

    private int ItemWidth(int i)
    {
        int w = TextRenderer.MeasureText(_items[i], i == 0 ? _strong : _font, Size.Empty, TextFlags).Width + 20;
        if (!_settings.ShowKeyHints) return w;
        if (i == 0) return w + KeyCapSize().Width + 6;
        if (_settings.CtrlNumberSelect) w += TextRenderer.MeasureText("9", _small, Size.Empty, TextFlags).Width + 4;
        return w;
    }

    private Size Measure()
    {
        _itemRects.Clear();
        const int pad = 3;
        int rowH = TextRenderer.MeasureText("Ag", _strong, Size.Empty, TextFlags).Height + 10;

        if (_settings.Layout == PopupLayout.Horizontal)
        {
            int x = pad;
            for (int i = 0; i < _items.Count; i++)
            {
                int w = ItemWidth(i);
                _itemRects.Add(new Rectangle(x, pad, w, rowH));
                x += w;
            }
            return new Size(x + pad, rowH + pad * 2);
        }

        int width = Enumerable.Range(0, _items.Count).Select(ItemWidth).DefaultIfEmpty(100).Max() + 12;
        width = Math.Max(width, 140);
        int y = pad;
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
        for (int i = 0; i < _itemRects.Count && i < _items.Count; i++)
        {
            var r = _itemRects[i];
            bool top = i == 0;

            if (top || i == _hover)
            {
                using var fill = new SolidBrush(i == _hover && !top ? _p.Hover : _p.Selected);
                using var path = RoundRect(Rectangle.Inflate(r, -1, -1), 4);
                g.FillPath(fill, path);
            }
            else if (horizontal && i > 0 && i - 1 != _hover && i - 1 != 0)
            {
                using var sep = new Pen(_p.Border);
                g.DrawLine(sep, r.Left, r.Top + 7, r.Left, r.Bottom - 7);
            }

            int x = r.Left + 10;
            if (!top && _settings.ShowKeyHints && _settings.CtrlNumberSelect)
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

            if (top && _settings.ShowKeyHints)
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
