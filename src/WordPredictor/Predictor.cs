using System.Diagnostics;
using WordPredictor.Core;
using WordPredictor.Native;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor;

/// <summary>
/// Follows the word being typed (in memory only), asks the engine for completions, places the
/// popup beside the caret and types the chosen word.
/// </summary>
internal sealed class Predictor : IDisposable
{
    private readonly WordEngine _engine;
    private readonly SuggestionPopup _popup;
    private readonly InputHooks _hooks;
    private readonly Control _ui;
    private readonly System.Windows.Forms.Timer _focusWatch = new() { Interval = 250 };
    private readonly Dictionary<uint, string> _processNames = [];

    private AppSettings _settings;
    private string _word = "";
    private IReadOnlyList<string> _suggestions = [];
    private IntPtr _foreground;
    private bool _excluded;
    private bool _passwordField;
    private int _requestId;

    public Predictor(WordEngine engine, AppSettings settings, Control ui)
    {
        _engine = engine;
        _settings = settings;
        _ui = ui;
        _popup = new SuggestionPopup(settings);
        _popup.ItemClicked += Accept;
        _hooks = new InputHooks { KeyDown = OnKeyDown, MouseDown = OnMouseDown };
        _focusWatch.Tick += (_, _) => { if (_popup.IsShown && GetForegroundWindow() != _foreground) Reset(); };
        _focusWatch.Start();
    }

    public void ApplySettings(AppSettings s)
    {
        _settings = s;
        _popup.ApplySettings(s);
        _excluded = IsExcluded(_foreground);
        Reset();
    }

    private bool Paused => !_settings.Enabled;

    // Runs inside the keyboard hook: keep it short. Returns true to swallow the key.
    private bool OnKeyDown(KeyPress k)
    {
        if (Paused) return false;

        var fg = GetForegroundWindow();
        if (fg != _foreground)
        {
            _foreground = fg;
            _excluded = IsExcluded(fg);
            _passwordField = false;
            Reset();
        }
        if (_excluded) return false;

        if (_popup.IsShown && _suggestions.Count > 0)
        {
            bool plain = !k.Ctrl && !k.Alt && !k.Win && !k.Shift;
            if (plain && IsAcceptKey(k.Key)) { Post(() => Accept(0)); return true; }
            if (_settings.CtrlNumberSelect && k.Ctrl && !k.Alt && !k.Shift)
            {
                int n = k.Key is >= Keys.D1 and <= Keys.D9 ? k.Key - Keys.D1
                      : k.Key is >= Keys.NumPad1 and <= Keys.NumPad9 ? k.Key - Keys.NumPad1 : -1;
                if (n >= 0 && n < _suggestions.Count) { int idx = n; Post(() => Accept(idx)); return true; }
            }
            if (k.Key == Keys.Escape) { _suggestions = []; Post(_popup.HidePopup); return false; }
        }

        switch (k.Key)
        {
            case Keys.Back:
                if (k.Ctrl) { Reset(); break; }
                if (_word.Length > 0) _word = _word[..^1];
                Post(Update);
                return false;
            case Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or Keys.ControlKey or Keys.LControlKey
                or Keys.RControlKey or Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.Capital:
                return false; // modifiers alone change nothing
        }

        if (k.Win || (k.Ctrl ^ k.Alt) || k.Text.Length == 0)
        {
            Reset(); // shortcut, arrow, Home/End, Enter, Delete...: the caret may have moved
            return false;
        }

        char c = k.Text[^1];
        if (char.IsLetter(c) || ((c == '\'' || c == '’') && _word.Length > 0))
        {
            _word += c;
            Post(Update);
        }
        else
        {
            FinishWord();
        }
        return false;
    }

    private bool IsAcceptKey(Keys key) => _settings.AcceptKey switch
    {
        AcceptKey.Enter => key == Keys.Return,
        AcceptKey.Insert => key == Keys.Insert,
        _ => key == Keys.Tab
    };

    private void OnMouseDown(Point p)
    {
        if (_popup.ContainsScreenPoint(p)) return; // a click on our own list
        Reset();
    }

    private void FinishWord()
    {
        var w = _word.TrimEnd('\'', '’');
        if (_settings.LearnUsage && !_passwordField && w.Length > 1)
            _engine.RecordWord(w, _settings.LearnNewWords);
        Reset();
    }

    private void Reset()
    {
        _word = "";
        _suggestions = [];
        _requestId++;
        Post(_popup.HidePopup);
    }

    private void Post(Action a)
    {
        if (_ui.IsHandleCreated) _ui.BeginInvoke(a);
    }

    private void Update()
    {
        int id = ++_requestId;
        var word = _word;
        if (word.Length < _settings.MinLetters || word.Count(char.IsLetter) == 0)
        {
            _suggestions = [];
            _popup.HidePopup();
            return;
        }

        var list = _engine.Suggest(word, Math.Clamp(_settings.MaxSuggestions, 1, 9));
        if (list.Count == 0) { _suggestions = []; _popup.HidePopup(); return; }

        var fg = _foreground;
        bool uia = _settings.UseUIAutomation;
        Task.Run(() =>
        {
            CaretInfo caret;
            try { caret = CaretLocator.Locate(fg, uia); }
            catch { return; }
            Post(() =>
            {
                if (id != _requestId || word != _word) return; // stale: the user kept typing
                _passwordField = caret.IsPasswordField;
                if (_passwordField && _settings.HideInPasswordFields) { _popup.HidePopup(); return; }
                _suggestions = list;
                _popup.ShowAt(caret.Bounds, list);
            });
        });
    }

    private void Accept(int index)
    {
        if (index < 0 || index >= _suggestions.Count || _word.Length == 0) return;
        var chosen = _suggestions[index];
        var completion = WordEngine.Complete(_word, chosen);
        var text = completion.Text + (_settings.AddSpaceAfterWord ? " " : "");
        TextSender.Send(completion.Backspaces, text);

        if (_settings.LearnUsage && !_passwordField) _engine.RecordWord(completion.FinalWord, _settings.LearnNewWords);
        _suggestions = [];
        _requestId++;
        _popup.HidePopup();
        // Without a trailing space the user can keep typing the same word (colour -> colours).
        _word = _settings.AddSpaceAfterWord ? "" : completion.FinalWord;
    }

    private bool IsExcluded(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return true; // our own settings window
        if (!_processNames.TryGetValue(pid, out var name))
        {
            try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name = ""; }
            if (_processNames.Count > 200) _processNames.Clear();
            _processNames[pid] = name;
        }
        return _settings.ExcludedApps.Any(x =>
            string.Equals(Path.GetFileNameWithoutExtension(x.Trim()), name, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        _focusWatch.Dispose();
        _hooks.Dispose();
        _popup.Dispose();
    }
}
