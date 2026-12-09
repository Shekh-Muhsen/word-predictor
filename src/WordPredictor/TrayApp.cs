using System.Drawing.Text;
using WordPredictor.Core;
using WordPredictor.Core.Bangla;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor;

/// <summary>Runs in the notification area (system tray): owns the predictor, the tray menu and settings.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private const int PauseHotkeyId = 1;
    private const int LanguageHotkeyId = 2;
    private const int EncodingHotkeyId = 3;

    private readonly NotifyIcon _tray;
    private readonly HotkeyWindow _hotkeys;
    // Only the dictionary of the current typing language is kept in memory.
    private WordEngine? _engine;
    private BanglaEngine? _bangla;
    private bool _banglaLoading;
    private LearnedData _learned;
    private static int _englishCount, _banglaCount;
    private readonly Predictor _predictor;
    private readonly Icon _icon;
    private Icon? _modeIcon;
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 5000 };
    private AppSettings _settings;
    private SettingsForm? _settingsForm;
    private readonly ToolStripMenuItem _enabledItem;
    private readonly ToolStripMenuItem[] _regionItems;
    private readonly ToolStripMenuItem _englishItem, _banglaItem, _unicodeItem, _sutonnyItem;
    private readonly ToolStripMenuItem _updateItem, _skipUpdateItem;
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 30_000 };
    private UpdateChecker.Release? _update;
    private bool _updateBalloon; // the balloon on screen announces an update (clicking it opens the download)

    public TrayApp(bool startMinimized)
    {
        bool firstRun = !AppSettings.Exists;
        _settings = AppSettings.Load();
        if (firstRun) _settings.Save();
        Startup.Apply(_settings.StartWithWindows);

        _icon = LoadIcon();
        _learned = LearnedData.Load();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveLearned(); };

        _hotkeys = new HotkeyWindow();
        _hotkeys.Pressed += OnHotkey;
        RegisterHotKey(_hotkeys.Handle, PauseHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.P);
        RegisterModeHotkeys();

        _predictor = new Predictor(_settings, _hotkeys.Control);
        EnsureEngines(wait: true);

        _enabledItem = new ToolStripMenuItem("Enabled", null, (_, _) => SetEnabled(!_settings.Enabled, false)) { ShortcutKeyDisplayString = "Ctrl+Alt+P" };
        _regionItems =
        [
            new ToolStripMenuItem("US English", null, (_, _) => SetRegion(DictionaryRegion.US)),
            new ToolStripMenuItem("UK English", null, (_, _) => SetRegion(DictionaryRegion.UK)),
            new ToolStripMenuItem("Both", null, (_, _) => SetRegion(DictionaryRegion.Both)),
        ];
        _englishItem = new ToolStripMenuItem("English", null, (_, _) => SetTypingMode(TypingMode.English, false));
        _banglaItem = new ToolStripMenuItem("বাংলা (Banglish phonetic)", null, (_, _) => SetTypingMode(TypingMode.Bangla, false));
        _unicodeItem = new ToolStripMenuItem("Bangla output: Unicode", null, (_, _) => SetEncoding(BanglaEncoding.Unicode, false));
        _sutonnyItem = new ToolStripMenuItem("Bangla output: SutonnyMJ (Bijoy)", null, (_, _) => SetEncoding(BanglaEncoding.SutonnyMJ, false));

        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_englishItem);
        menu.Items.Add(_banglaItem);
        menu.Items.Add(_unicodeItem);
        menu.Items.Add(_sutonnyItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("English dictionary", null, _regionItems));
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings(0));
        menu.Items.Add("How it works", null, (_, _) => ShowSettings(5));
        menu.Items.Add("Check for updates", null, async (_, _) => await CheckForUpdate(manual: true));
        _updateItem = new ToolStripMenuItem("", null, (_, _) => { if (_update != null) UpdateChecker.OpenPage(_update.Url); })
            { Visible = false, Font = new Font(menu.Font, FontStyle.Bold) };
        _skipUpdateItem = new ToolStripMenuItem("Skip this version", null, (_, _) => SkipUpdate()) { Visible = false };
        menu.Items.Add(_updateItem);
        menu.Items.Add(_skipUpdateItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _icon, ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(0); };
        _tray.BalloonTipClicked += (_, _) => { if (_updateBalloon && _update != null) UpdateChecker.OpenPage(_update.Url); _updateBalloon = false; };
        _tray.BalloonTipClosed += (_, _) => _updateBalloon = false;
        RefreshUi();

        // First check 30 s after start-up, then every few hours (it only asks GitHub once a day).
        _updateTimer.Tick += async (_, _) => { _updateTimer.Interval = 3 * 60 * 60 * 1000; await CheckForUpdate(manual: false); };
        _updateTimer.Start();

        if (firstRun)
        {
            ShowTip(5000, "Word Predictor is running",
                "Type anywhere: suggestions appear by your cursor. Tab accepts, Ctrl+1–9 picks. " +
                "Ctrl+Alt+B switches English ⇄ বাংলা (type Banglish). Ctrl+Alt+U switches Unicode ⇄ SutonnyMJ.",
                ToolTipIcon.Info);
        }
        if (firstRun || (!startMinimized && !_settings.StartMinimized)) ShowSettings(firstRun ? 5 : 0);
    }

    /// <summary>Called when the user launches the app a second time.</summary>
    public void BringToFront() => ShowSettings(0);

    private void QueueSave() { _saveTimer.Stop(); _saveTimer.Start(); }

    /// <summary>
    /// Loads the dictionary of the current typing language and frees the other one. The Bangla
    /// dictionary takes about a second to index, so after start-up it loads in the background.
    /// </summary>
    private void EnsureEngines(bool wait)
    {
        bool bangla = _settings.TypingMode == TypingMode.Bangla;
        bool freed = false;
        if (bangla && _engine != null) { StashLearned(); _engine = null; freed = true; }
        if (!bangla && _bangla != null) { StashLearned(); _bangla = null; freed = true; }

        if (!bangla && _engine == null)
        {
            _engine = WordEngine.LoadEmbedded();
            _engine.Region = _settings.Region;
            _engine.SetCustomWords(_settings.CustomWords);
            _engine.LoadLearned(_learned.Usage, _learned.NewWords);
            _engine.UsageChanged += QueueSave;
            _englishCount = _engine.WordCount;
            freed = true;
        }
        if (bangla && _bangla == null && !_banglaLoading)
        {
            if (wait) AttachBangla(BanglaEngine.LoadEmbedded());
            else
            {
                _banglaLoading = true;
                Task.Run(BanglaEngine.LoadEmbedded).ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully) _hotkeys.Control.BeginInvoke(() => { _banglaLoading = false; AttachBangla(t.Result); });
                    else _hotkeys.Control.BeginInvoke(() => _banglaLoading = false);
                });
            }
        }

        _predictor.SetEngines(_engine, _bangla);
        if (freed) TrimMemory();
    }

    private void AttachBangla(BanglaEngine engine)
    {
        if (_settings.TypingMode != TypingMode.Bangla) return; // switched back while loading
        engine.SetCustomWords(_settings.CustomBanglaWords);
        engine.LoadLearned(_learned.BanglaUsage);
        engine.UsageChanged += QueueSave;
        _bangla = engine;
        _banglaCount = engine.WordCount;
        _predictor.SetEngines(_engine, _bangla);
        TrimMemory();
    }

    // Loading or dropping a dictionary leaves tens of MB of garbage the GC would otherwise keep
    // reserved: compact and hand that memory back to Windows.
    private static void TrimMemory() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    /// <summary>Copies the loaded engines' learned counts into <see cref="_learned"/>.</summary>
    private void StashLearned()
    {
        if (_engine != null) { _learned.Usage = new(_engine.UsageCounts); _learned.NewWords = new(_engine.NewWordCounts); }
        if (_bangla != null) _learned.BanglaUsage = new(_bangla.UsageCounts);
    }

    private void OnHotkey(int id)
    {
        switch (id)
        {
            case PauseHotkeyId: SetEnabled(!_settings.Enabled, showTip: true); break;
            case LanguageHotkeyId:
                SetTypingMode(_settings.TypingMode == TypingMode.Bangla ? TypingMode.English : TypingMode.Bangla, true);
                break;
            case EncodingHotkeyId:
                SetEncoding(_settings.BanglaOutput == BanglaEncoding.Unicode ? BanglaEncoding.SutonnyMJ : BanglaEncoding.Unicode, true);
                break;
        }
    }

    private void RegisterModeHotkeys()
    {
        UnregisterHotKey(_hotkeys.Handle, LanguageHotkeyId);
        UnregisterHotKey(_hotkeys.Handle, EncodingHotkeyId);
        switch (_settings.LanguageHotkey)
        {
            case LanguageHotkey.CtrlAltB: RegisterHotKey(_hotkeys.Handle, LanguageHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.B); break;
            case LanguageHotkey.F12: RegisterHotKey(_hotkeys.Handle, LanguageHotkeyId, MOD_NOREPEAT, (uint)Keys.F12); break;
            case LanguageHotkey.CtrlAltSpace: RegisterHotKey(_hotkeys.Handle, LanguageHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Space); break;
        }
        switch (_settings.EncodingHotkey)
        {
            case EncodingHotkey.CtrlAltU: RegisterHotKey(_hotkeys.Handle, EncodingHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.U); break;
            case EncodingHotkey.CtrlAltS: RegisterHotKey(_hotkeys.Handle, EncodingHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.S); break;
        }
    }

    public static string LanguageHotkeyText(LanguageHotkey h) => h switch
    {
        LanguageHotkey.CtrlAltB => "Ctrl+Alt+B", LanguageHotkey.F12 => "F12", LanguageHotkey.CtrlAltSpace => "Ctrl+Alt+Space", _ => ""
    };

    public static string EncodingHotkeyText(EncodingHotkey h) => h switch
    {
        EncodingHotkey.CtrlAltU => "Ctrl+Alt+U", EncodingHotkey.CtrlAltS => "Ctrl+Alt+S", _ => ""
    };

    private static Icon LoadIcon()
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("WordPredictor.app.ico");
        return s != null ? new Icon(s) : SystemIcons.Application;
    }

    /// <summary>Word count of a dictionary, without loading it (counts its lines once).</summary>
    private static int WordCount(ref int cached, string resource)
    {
        if (cached > 0) return cached;
        try
        {
            using var s = typeof(WordEngine).Assembly.GetManifestResourceStream("WordPredictor.Core.Data." + resource);
            if (s == null) return 0;
            var buf = new byte[81920];
            int n, lines = 0;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) lines += buf.AsSpan(0, n).Count((byte)'\n');
            return cached = lines;
        }
        catch { return 0; }
    }

    private void ShowSettings(int tab)
    {
        if (_settingsForm == null || _settingsForm.IsDisposed)
        {
            _settingsForm = new SettingsForm(_settings, WordCount(ref _englishCount, "words.tsv"), WordCount(ref _banglaCount, "words-bn.tsv"), _icon);
            _settingsForm.Saved += ApplySettings;
            _settingsForm.QuitRequested += ExitThread;
            _settingsForm.ClearLearnedRequested += () => { _engine?.ClearLearned(); _bangla?.ClearLearned(); _learned = new LearnedData(); LearnedData.Delete(); };
        }
        else _settingsForm.Reload(_settings);

        if (_settingsForm.Controls.OfType<TabControl>().FirstOrDefault() is { } tabs) tabs.SelectedIndex = tab;
        _settingsForm.Show();
        _settingsForm.WindowState = FormWindowState.Normal;
        _settingsForm.Activate();
    }

    private void ApplySettings(AppSettings s)
    {
        _predictor.FlushPending();
        bool hotkeysChanged = s.LanguageHotkey != _settings.LanguageHotkey || s.EncodingHotkey != _settings.EncodingHotkey;
        // The settings window edits a copy; the update check's own bookkeeping may be newer.
        s.LastUpdateCheck = _settings.LastUpdateCheck;
        s.SkippedVersion = _settings.SkippedVersion;
        _settings = s;
        _settings.Save();
        Startup.Apply(s.StartWithWindows);
        if (_engine != null) { _engine.Region = s.Region; _engine.SetCustomWords(s.CustomWords); }
        _bangla?.SetCustomWords(s.CustomBanglaWords);
        _predictor.ApplySettings(s);
        EnsureEngines(wait: false);
        if (hotkeysChanged) RegisterModeHotkeys();
        RefreshUi();
    }

    private void SetEnabled(bool on, bool showTip)
    {
        var s = _settings.Clone();
        s.Enabled = on;
        ApplySettings(s);
        if (showTip) ShowTip(1500, "Word Predictor", on ? "Suggestions on" : "Paused", ToolTipIcon.None);
    }

    private void SetTypingMode(TypingMode mode, bool showHint)
    {
        var s = _settings.Clone();
        s.TypingMode = mode;
        if (mode == TypingMode.Bangla) s.Enabled = true;
        else { _predictor.FlushPending(); _predictor.RestoreWordFont(); }
        ApplySettings(s);
        if (showHint) _predictor.ShowHint(ModeName());
    }

    private void SetEncoding(BanglaEncoding e, bool showHint)
    {
        var s = _settings.Clone();
        s.BanglaOutput = e;
        ApplySettings(s);
        if (showHint) _predictor.ShowHint(ModeName());
        if (e == BanglaEncoding.SutonnyMJ && !FontFamily.Families.Any(f => f.Name.Equals(s.BanglaAnsiFont, StringComparison.OrdinalIgnoreCase)))
        {
            ShowTip(6000, $"{s.BanglaAnsiFont} font is not installed",
                $"SutonnyMJ output only reads correctly in the {s.BanglaAnsiFont} font, which isn't on this PC. " +
                "Press Ctrl+Alt+U to go back to Unicode (works with SutonnyOMJ and every Unicode Bangla font).", ToolTipIcon.Warning);
        }
    }

    private void ShowTip(int timeout, string title, string text, ToolTipIcon icon)
    {
        _updateBalloon = false;
        _tray.ShowBalloonTip(timeout, title, text, icon);
    }

    /// <summary>Asks GitHub for the latest release (once a day unless <paramref name="manual"/>) and announces a newer one.</summary>
    private async Task CheckForUpdate(bool manual)
    {
        if (!manual && (!_settings.CheckForUpdates || DateTime.UtcNow - _settings.LastUpdateCheck < TimeSpan.FromHours(24))) return;

        var latest = await UpdateChecker.GetLatestAsync();
        if (latest == null)
        {
            if (manual) ShowTip(4000, "Word Predictor", "Couldn't reach GitHub to check for updates. Try again later.", ToolTipIcon.Warning);
            return;
        }
        _settings.LastUpdateCheck = DateTime.UtcNow;
        bool skipped = !manual && latest.Version.ToString() == _settings.SkippedVersion;
        if (manual && latest.Version.ToString() == _settings.SkippedVersion) _settings.SkippedVersion = null;
        try { _settings.Save(); } catch { }

        if (latest.Version <= UpdateChecker.Current)
        {
            if (manual) ShowTip(3000, "Word Predictor", $"You have the latest version ({UpdateChecker.Current}).", ToolTipIcon.Info);
            return;
        }

        _update = latest;
        _updateItem.Text = $"Download Word Predictor {latest.Version}…";
        _updateItem.Visible = _skipUpdateItem.Visible = !skipped;
        if (skipped) return;
        ShowTip(10000, $"Word Predictor {latest.Version} is available",
            $"You have {UpdateChecker.Current}. Click here to open the download page.", ToolTipIcon.Info);
        _updateBalloon = true;
    }

    private void SkipUpdate()
    {
        if (_update == null) return;
        _settings.SkippedVersion = _update.Version.ToString();
        try { _settings.Save(); } catch { }
        _updateItem.Visible = _skipUpdateItem.Visible = false;
    }

    private string ModeName() => _settings.TypingMode == TypingMode.English
        ? "English"
        : _settings.BanglaOutput == BanglaEncoding.SutonnyMJ ? "বাংলা · SutonnyMJ" : "বাংলা · Unicode";

    private void SetRegion(DictionaryRegion r)
    {
        var s = _settings.Clone();
        s.Region = r;
        ApplySettings(s);
    }

    private void RefreshUi()
    {
        _enabledItem.Checked = _settings.Enabled;
        for (int i = 0; i < _regionItems.Length; i++) _regionItems[i].Checked = (int)_settings.Region == i;
        bool bangla = _settings.TypingMode == TypingMode.Bangla;
        _englishItem.Checked = !bangla;
        _banglaItem.Checked = bangla;
        _unicodeItem.Checked = _settings.BanglaOutput == BanglaEncoding.Unicode;
        _sutonnyItem.Checked = _settings.BanglaOutput == BanglaEncoding.SutonnyMJ;
        var lang = LanguageHotkeyText(_settings.LanguageHotkey);
        _englishItem.ShortcutKeyDisplayString = _banglaItem.ShortcutKeyDisplayString = lang;
        _unicodeItem.ShortcutKeyDisplayString = _sutonnyItem.ShortcutKeyDisplayString = EncodingHotkeyText(_settings.EncodingHotkey);

        var region = _settings.Region switch { DictionaryRegion.UK => "UK", DictionaryRegion.Both => "US+UK", _ => "US" };
        var mode = bangla ? (_settings.BanglaOutput == BanglaEncoding.SutonnyMJ ? "Bangla, SutonnyMJ" : "Bangla, Unicode") : $"English {region}";
        var text = $"Word Predictor — {(_settings.Enabled ? "on" : "paused")} ({mode})";
        _tray.Text = text.Length > 63 ? text[..63] : text;

        var old = _modeIcon;
        _modeIcon = bangla ? MakeModeIcon(_settings.BanglaOutput == BanglaEncoding.SutonnyMJ ? "বি" : "বা") : null;
        _tray.Icon = _modeIcon ?? _icon;
        if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }
    }

    /// <summary>A small tray icon with a Bangla letter, so the current typing mode is visible at a glance.</summary>
    private static Icon MakeModeIcon(string text)
    {
        int size = SystemInformation.SmallIconSize.Width;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var back = new SolidBrush(Color.FromArgb(0, 106, 78)); // Bangladesh green
            g.FillRectangle(back, 0, 0, size, size);
            var family = FontFamily.Families.FirstOrDefault(f => f.Name == "Nirmala UI") ?? FontFamily.GenericSansSerif;
            using var font = new Font(family, size * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, Brushes.White, new RectangleF(0, 0, size, size + 1), sf);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    private void SaveLearned()
    {
        try
        {
            StashLearned();
            _learned.Save();
        }
        catch { }
    }

    protected override void ExitThreadCore()
    {
        _predictor.FlushPending();
        _saveTimer.Stop();
        _updateTimer.Stop();
        if (_settings.LearnUsage) SaveLearned();
        UnregisterHotKey(_hotkeys.Handle, PauseHotkeyId);
        UnregisterHotKey(_hotkeys.Handle, LanguageHotkeyId);
        UnregisterHotKey(_hotkeys.Handle, EncodingHotkeyId);
        _predictor.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        if (_modeIcon != null) DestroyIcon(_modeIcon.Handle);
        _settingsForm?.Dispose();
        _hotkeys.Dispose();
        base.ExitThreadCore();
    }

    /// <summary>Hidden window that receives global hotkeys and lets other threads post to the UI thread.</summary>
    private sealed class HotkeyWindow : IDisposable
    {
        public readonly Control Control = new MessageControl();
        public event Action<int>? Pressed;
        public IntPtr Handle => Control.Handle;

        public HotkeyWindow()
        {
            ((MessageControl)Control).Hotkey += id => Pressed?.Invoke(id);
            _ = Control.Handle;
        }

        public void Dispose() => Control.Dispose();

        private sealed class MessageControl : Control
        {
            public event Action<int>? Hotkey;
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_HOTKEY) Hotkey?.Invoke((int)m.WParam);
                base.WndProc(ref m);
            }
        }
    }
}
