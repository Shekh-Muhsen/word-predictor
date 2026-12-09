using WordPredictor.Core;

namespace WordPredictor;

/// <summary>Settings window. Closing or minimising it sends it back to the tray.</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _s;
    public event Action<AppSettings>? Saved;
    public event Action? ClearLearnedRequested;
    public event Action? QuitRequested;

    private readonly CheckBox _enabled = Check("Enable word prediction  (toggle anywhere with Ctrl+Alt+P)");
    private readonly ComboBox _region = Combo("US English", "UK English", "Both (US + UK)");
    private readonly NumericUpDown _max = Number(1, 9);
    private readonly NumericUpDown _minLetters = Number(1, 6);
    private readonly ComboBox _accept = Combo("Tab", "Enter", "Insert");
    private readonly CheckBox _ctrlNum = Check("Ctrl+1 … Ctrl+9 picks a suggestion by its number");
    private readonly CheckBox _space = Check("Add a space after an accepted word");
    private readonly CheckBox _startup = Check("Start Word Predictor when Windows starts");
    private readonly CheckBox _startMin = Check("Start minimised to the tray");

    private readonly ComboBox _layout = Combo("Vertical list", "Horizontal row");
    private readonly ComboBox _position = Combo("Above the cursor", "Below the cursor");
    private readonly ComboBox _theme = Combo("Follow Windows", "Light", "Dark");
    private readonly NumericUpDown _font = Number(8, 20);
    private readonly NumericUpDown _opacity = Number(40, 100);
    private readonly CheckBox _hints = Check("Show key hints (Tab badge and Ctrl+number labels)");

    private readonly TextBox _custom = MultiLine();
    private readonly CheckBox _learn = Check("Rank words I use often higher (stores word counts only)");
    private readonly CheckBox _learnNew = Check("Learn new words that aren't in the dictionary (after 3 uses)");

    private readonly CheckBox _uia = Check("Use UI Automation (better position in browsers, detects password boxes)");
    private readonly CheckBox _hidePwd = Check("Never show suggestions in password boxes");
    private readonly TextBox _excluded = MultiLine();

    public SettingsForm(AppSettings settings, int wordCount, Icon icon)
    {
        _s = settings.Clone();
        Text = "Word Predictor — Settings";
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont!;
        MinimumSize = new Size(560, 520);
        Size = new Size(600, 560);
        MaximizeBox = false;

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 6) };
        tabs.TabPages.Add(Page("General",
            _enabled, Row("Dictionary", _region), Row("Suggestions shown", _max), Row("Show after typing (letters)", _minLetters),
            Row("Accept top suggestion with", _accept), _ctrlNum, _space, Spacer(), _startup, _startMin));
        tabs.TabPages.Add(Page("Appearance",
            Row("Layout", _layout), Row("Position", _position), Row("Theme", _theme), Row("Font size", _font), Row("Opacity (%)", _opacity), _hints));
        tabs.TabPages.Add(Page("My words",
            Label("Your own words, one per line. They are always suggested, in every dictionary:"), _custom,
            _learn, _learnNew, Button("Forget everything learned", () =>
            {
                if (MessageBox.Show(this, "Delete all learned word counts and learned words?", "Word Predictor",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    ClearLearnedRequested?.Invoke();
            })));
        tabs.TabPages.Add(Page("Privacy",
            Label("What you type is only looked at in memory to find the current word. It is never saved, " +
                  "logged or sent anywhere; Word Predictor makes no network connections."),
            _hidePwd, _uia,
            Label("Never run in these apps (process names, one per line, e.g. KeePass or chrome):"), _excluded));
        tabs.TabPages.Add(HowItWorks(wordCount));

        var ok = new Button { Text = "Save", AutoSize = true, DialogResult = DialogResult.None };
        var cancel = new Button { Text = "Cancel", AutoSize = true };
        var quit = new LinkLabel { Text = "Quit Word Predictor", AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
        ok.Click += (_, _) => { Collect(); Saved?.Invoke(_s.Clone()); Hide(); };
        cancel.Click += (_, _) => Hide();
        quit.LinkClicked += (_, _) => QuitRequested?.Invoke();
        AcceptButton = ok;
        CancelButton = cancel;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(8) };
        bar.Controls.AddRange([cancel, ok, quit]);
        quit.Anchor = AnchorStyles.Left;

        Controls.Add(tabs);
        Controls.Add(bar);
        Populate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized) { Hide(); WindowState = FormWindowState.Normal; }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    public void Reload(AppSettings settings)
    {
        var fresh = settings.Clone();
        foreach (var p in typeof(AppSettings).GetProperties()) p.SetValue(_s, p.GetValue(fresh));
        Populate();
    }

    private void Populate()
    {
        _enabled.Checked = _s.Enabled;
        _region.SelectedIndex = (int)_s.Region;
        _max.Value = Math.Clamp(_s.MaxSuggestions, 1, 9);
        _minLetters.Value = Math.Clamp(_s.MinLetters, 1, 6);
        _accept.SelectedIndex = (int)_s.AcceptKey;
        _ctrlNum.Checked = _s.CtrlNumberSelect;
        _space.Checked = _s.AddSpaceAfterWord;
        _startup.Checked = _s.StartWithWindows;
        _startMin.Checked = _s.StartMinimized;
        _layout.SelectedIndex = (int)_s.Layout;
        _position.SelectedIndex = (int)_s.Position;
        _theme.SelectedIndex = (int)_s.Theme;
        _font.Value = (decimal)Math.Clamp(_s.FontSize, 8, 20);
        _opacity.Value = Math.Clamp(_s.OpacityPercent, 40, 100);
        _hints.Checked = _s.ShowKeyHints;
        _custom.Text = string.Join(Environment.NewLine, _s.CustomWords);
        _learn.Checked = _s.LearnUsage;
        _learnNew.Checked = _s.LearnNewWords;
        _uia.Checked = _s.UseUIAutomation;
        _hidePwd.Checked = _s.HideInPasswordFields;
        _excluded.Text = string.Join(Environment.NewLine, _s.ExcludedApps);
    }

    private void Collect()
    {
        _s.Enabled = _enabled.Checked;
        _s.Region = (DictionaryRegion)_region.SelectedIndex;
        _s.MaxSuggestions = (int)_max.Value;
        _s.MinLetters = (int)_minLetters.Value;
        _s.AcceptKey = (AcceptKey)_accept.SelectedIndex;
        _s.CtrlNumberSelect = _ctrlNum.Checked;
        _s.AddSpaceAfterWord = _space.Checked;
        _s.StartWithWindows = _startup.Checked;
        _s.StartMinimized = _startMin.Checked;
        _s.Layout = (PopupLayout)_layout.SelectedIndex;
        _s.Position = (PopupPosition)_position.SelectedIndex;
        _s.Theme = (ThemeMode)_theme.SelectedIndex;
        _s.FontSize = (float)_font.Value;
        _s.OpacityPercent = (int)_opacity.Value;
        _s.ShowKeyHints = _hints.Checked;
        _s.CustomWords = Lines(_custom);
        _s.LearnUsage = _learn.Checked;
        _s.LearnNewWords = _learnNew.Checked;
        _s.UseUIAutomation = _uia.Checked;
        _s.HideInPasswordFields = _hidePwd.Checked;
        _s.ExcludedApps = Lines(_excluded);
    }

    private static List<string> Lines(TextBox t) =>
        t.Lines.Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static TabPage HowItWorks(int wordCount)
    {
        var text = new TextBox
        {
            Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window, TabStop = false,
            Text = string.Join(Environment.NewLine,
                "HOW TO USE",
                "  1. Type in any app. After a couple of letters, suggestions appear next to the text cursor.",
                "  2. Press Tab to take the top (highlighted) word, Ctrl+1 … Ctrl+9 for another one,",
                "     or click a word with the mouse.",
                "  3. Or just ignore the list and keep typing — it updates or disappears on its own.",
                "  4. Esc hides the list. Ctrl+Alt+P pauses or resumes Word Predictor.",
                "",
                "HOW IT WORKS",
                "  • A keyboard hook watches key presses and keeps only the current, unfinished word in memory.",
                "    Space, punctuation, Enter, arrows, mouse clicks or switching windows clear it.",
                $"  • The word is looked up in a built-in dictionary of {wordCount:N0} US and UK English words,",
                "    ranked by how common they are in everyday English (from film subtitles).",
                "    US mode hides British spellings (colour, organise); UK mode hides American ones.",
                "  • The text cursor is found with the Windows caret API, then Accessibility (MSAA),",
                "    then UI Automation for browsers; if all fail the list appears by the mouse pointer.",
                "  • The chosen word is typed for you: only the missing letters, plus a space if you want one.",
                "    It keeps your capitals: \"Hel\" becomes \"Hello\", \"HEL\" becomes \"HELLO\".",
                "  • Words you pick often move up the list. Only word counts are saved, in",
                "    %APPDATA%\\WordPredictor\\learned.json — never your sentences.",
                "",
                "LIMITS",
                "  • Windows blocks it from apps running as administrator unless it runs as administrator too.",
                "  • Some apps (games, remote desktops, terminals) handle keys their own way; add them to the",
                "    excluded list on the Privacy tab if the list gets in the way.",
                "",
                "Dictionaries: wooorm/dictionaries (Hunspell en, en-GB; MIT AND BSD)",
                "Frequencies: hermitdave/FrequencyWords (CC-BY-SA-4.0)")
        };
        var page = new TabPage("How it works") { Padding = new Padding(12) };
        page.Controls.Add(text);
        return page;
    }

    private static TabPage Page(string title, params Control[] controls)
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(12)
        };
        foreach (var c in controls) flow.Controls.Add(c);
        flow.SizeChanged += (_, _) =>
        {
            foreach (Control c in flow.Controls)
                if (c is TextBox or System.Windows.Forms.Label) c.Width = flow.ClientSize.Width - 36;
        };
        var page = new TabPage(title);
        page.Controls.Add(flow);
        return page;
    }

    private static Control Row(string label, Control input)
    {
        var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 2, 0, 2) };
        p.Controls.Add(new Label { Text = label, Width = 200, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3, 6, 3, 3) });
        p.Controls.Add(input);
        return p;
    }

    private static CheckBox Check(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
    private static ComboBox Combo(params string[] items)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        c.Items.AddRange(items);
        return c;
    }
    private static NumericUpDown Number(int min, int max) => new() { Minimum = min, Maximum = max, Width = 70 };
    private static TextBox MultiLine() => new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 110, Width = 480, AcceptsReturn = true };
    private static Label Label(string text) => new() { Text = text, AutoSize = false, Width = 480, Height = 40, Margin = new Padding(3, 8, 3, 3) };
    private static Control Spacer() => new Panel { Height = 8, Width = 10 };
    private static Button Button(string text, Action onClick)
    {
        var b = new Button { Text = text, AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
        b.Click += (_, _) => onClick();
        return b;
    }
}
