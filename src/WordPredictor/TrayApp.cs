using WordPredictor.Core;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor;

/// <summary>Runs in the notification area (system tray): owns the predictor, the tray menu and settings.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private const int PauseHotkeyId = 1;

    private readonly NotifyIcon _tray;
    private readonly HotkeyWindow _hotkeys;
    private readonly WordEngine _engine;
    private readonly Predictor _predictor;
    private readonly Icon _icon;
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 5000 };
    private AppSettings _settings;
    private SettingsForm? _settingsForm;
    private readonly ToolStripMenuItem _enabledItem;
    private readonly ToolStripMenuItem[] _regionItems;

    public TrayApp(bool startMinimized)
    {
        bool firstRun = !AppSettings.Exists;
        _settings = AppSettings.Load();
        if (firstRun) _settings.Save();
        Startup.Apply(_settings.StartWithWindows);

        _icon = LoadIcon();
        _engine = WordEngine.LoadEmbedded();
        _engine.Region = _settings.Region;
        _engine.SetCustomWords(_settings.CustomWords);
        var learned = LearnedData.Load();
        _engine.LoadLearned(learned.Usage, learned.NewWords);
        _engine.UsageChanged += () => { _saveTimer.Stop(); _saveTimer.Start(); };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveLearned(); };

        _hotkeys = new HotkeyWindow();
        _hotkeys.Pressed += id => { if (id == PauseHotkeyId) SetEnabled(!_settings.Enabled, showTip: true); };
        RegisterHotKey(_hotkeys.Handle, PauseHotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.P);

        _predictor = new Predictor(_engine, _settings, _hotkeys.Control);

        _enabledItem = new ToolStripMenuItem("Enabled", null, (_, _) => SetEnabled(!_settings.Enabled, false)) { ShortcutKeyDisplayString = "Ctrl+Alt+P" };
        _regionItems =
        [
            new ToolStripMenuItem("US English", null, (_, _) => SetRegion(DictionaryRegion.US)),
            new ToolStripMenuItem("UK English", null, (_, _) => SetRegion(DictionaryRegion.UK)),
            new ToolStripMenuItem("Both", null, (_, _) => SetRegion(DictionaryRegion.Both)),
        ];
        var menu = new ContextMenuStrip();
        menu.Items.Add(_enabledItem);
        menu.Items.Add(new ToolStripMenuItem("Dictionary", null, _regionItems));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings(0));
        menu.Items.Add("How it works", null, (_, _) => ShowSettings(4));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _icon, ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(0); };
        RefreshUi();

        if (firstRun)
        {
            _tray.ShowBalloonTip(5000, "Word Predictor is running",
                "Start typing anywhere — suggestions appear by your cursor. Tab accepts, Ctrl+1–9 picks. Settings are in this tray icon.",
                ToolTipIcon.Info);
        }
        if (firstRun || (!startMinimized && !_settings.StartMinimized)) ShowSettings(firstRun ? 4 : 0);
    }

    /// <summary>Called when the user launches the app a second time.</summary>
    public void BringToFront() => ShowSettings(0);

    private static Icon LoadIcon()
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("WordPredictor.app.ico");
        return s != null ? new Icon(s) : SystemIcons.Application;
    }

    private void ShowSettings(int tab)
    {
        if (_settingsForm == null || _settingsForm.IsDisposed)
        {
            _settingsForm = new SettingsForm(_settings, _engine.WordCount, _icon);
            _settingsForm.Saved += ApplySettings;
            _settingsForm.QuitRequested += ExitThread;
            _settingsForm.ClearLearnedRequested += () => { _engine.ClearLearned(); LearnedData.Delete(); };
        }
        else _settingsForm.Reload(_settings);

        if (_settingsForm.Controls.OfType<TabControl>().FirstOrDefault() is { } tabs) tabs.SelectedIndex = tab;
        _settingsForm.Show();
        _settingsForm.WindowState = FormWindowState.Normal;
        _settingsForm.Activate();
    }

    private void ApplySettings(AppSettings s)
    {
        _settings = s;
        _settings.Save();
        Startup.Apply(s.StartWithWindows);
        _engine.Region = s.Region;
        _engine.SetCustomWords(s.CustomWords);
        _predictor.ApplySettings(s);
        RefreshUi();
    }

    private void SetEnabled(bool on, bool showTip)
    {
        var s = _settings.Clone();
        s.Enabled = on;
        ApplySettings(s);
        if (showTip) _tray.ShowBalloonTip(1500, "Word Predictor", on ? "Suggestions on" : "Paused", ToolTipIcon.None);
    }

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
        var region = _settings.Region switch { DictionaryRegion.UK => "UK", DictionaryRegion.Both => "US+UK", _ => "US" };
        _tray.Text = $"Word Predictor — {(_settings.Enabled ? "on" : "paused")} ({region})";
    }

    private void SaveLearned()
    {
        try { new LearnedData { Usage = new(_engine.UsageCounts), NewWords = new(_engine.NewWordCounts) }.Save(); } catch { }
    }

    protected override void ExitThreadCore()
    {
        _saveTimer.Stop();
        if (_settings.LearnUsage) SaveLearned();
        UnregisterHotKey(_hotkeys.Handle, PauseHotkeyId);
        _predictor.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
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
