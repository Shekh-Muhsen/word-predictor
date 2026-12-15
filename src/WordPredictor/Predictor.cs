using System.Diagnostics;
using WordPredictor.Core;
using WordPredictor.Core.Bangla;
using WordPredictor.Native;
using static WordPredictor.Native.NativeMethods;

namespace WordPredictor;

/// <summary>
/// Follows the word being typed (in memory only), asks the engine for completions, places the
/// popup beside the caret and types the chosen word.
/// </summary>
internal sealed class Predictor : IDisposable
{
    // Only the dictionary of the current typing language is loaded; the other one is null.
    private WordEngine? _engine;
    private BanglaEngine? _bangla;
    private readonly SuggestionPopup _popup;
    private readonly InputHooks _hooks;
    private readonly Control _ui;
    private readonly System.Windows.Forms.Timer _focusWatch = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _hintTimer = new() { Interval = 900 };
    private readonly Dictionary<uint, string> _processNames = [];

    private AppSettings _settings;
    private string _word = "";
    private IReadOnlyList<string> _suggestions = [];
    private IntPtr _foreground;
    private bool _excluded;
    private bool _passwordField;
    private int _requestId;

    // Bangla phonetic mode: the Banglish typed so far is held back (not typed into the app)
    // and shown in the popup; the chosen Bangla word is typed when the word ends.
    private string _roman = "";
    private string _candidatesFor = "";
    private IReadOnlyList<string> _candidates = [];
    private Rectangle? _banglaCaret;
    private bool _banglaSuspended; // password box: type plain letters until focus moves

    // Microsoft Word: the Bangla font is set at the cursor when a Bangla word starts.
    private bool _inWord;
    private Task? _fontTask;
    private string? _wordFontPrevious, _wordFontOurs;

    public Predictor(AppSettings settings, Control ui)
    {
        _settings = settings;
        _ui = ui;
        _popup = new SuggestionPopup(settings);
        _popup.ItemClicked += i => { if (_roman.Length > 0) CommitBangla(TakeRoman(), i, ""); else Accept(i); };
        _hooks = new InputHooks { KeyDown = OnKeyDown, MouseDown = OnMouseDown };
        _focusWatch.Tick += (_, _) => { if (_popup.IsShown && GetForegroundWindow() != _foreground) Reset(); };
        _focusWatch.Start();
        _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); if (_roman.Length == 0 && _suggestions.Count == 0) _popup.HidePopup(); };
    }

    /// <summary>Sets the loaded dictionaries (either may be null while unloaded or loading).</summary>
    public void SetEngines(WordEngine? english, BanglaEngine? bangla)
    {
        _engine = english;
        _bangla = bangla;
        Reset();
    }

    public void ApplySettings(AppSettings s)
    {
        _settings = s;
        _popup.ApplySettings(s);
        _excluded = IsExcluded(_foreground);
        Reset();
    }

    private bool Paused => !_settings.Enabled;
    private bool BanglaMode => _settings.TypingMode == TypingMode.Bangla && !_banglaSuspended;

    /// <summary>Types the Bangla word in progress (before switching language or output).</summary>
    public void FlushPending()
    {
        if (_roman.Length > 0) CommitBangla(TakeRoman(), _popup.IsShown ? _popup.Selected : 0, "");
    }

    /// <summary>Briefly shows a label (e.g. "বাংলা") by the text cursor.</summary>
    public void ShowHint(string text)
    {
        var fg = GetForegroundWindow();
        bool uia = _settings.UseUIAutomation;
        int id = ++_requestId;
        Task.Run(() =>
        {
            CaretInfo caret;
            try { caret = CaretLocator.Locate(fg, uia); } catch { return; }
            Post(() =>
            {
                if (id != _requestId || _roman.Length > 0) return;
                _suggestions = [];
                _popup.ShowAt(caret.Bounds, [text], acceptLabel: "");
                _hintTimer.Stop();
                _hintTimer.Start();
            });
        });
    }

    // Runs inside the keyboard hook: keep it short. Returns true to swallow the key.
    private bool OnKeyDown(KeyPress k)
    {
        if (Paused) return false;

        var fg = GetForegroundWindow();
        if (fg != _foreground)
        {
            _foreground = fg;
            _excluded = IsExcluded(fg);
            _inWord = string.Equals(ProcessName(fg), "WINWORD", StringComparison.OrdinalIgnoreCase);
            _passwordField = false;
            Reset();
        }
        if (_excluded) return false;
        if (BanglaMode) return _bangla != null && OnBanglaKey(k);
        if (_engine == null) return false; // dictionary still loading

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

    private static bool IsModifier(Keys key) => key is Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or Keys.ControlKey
        or Keys.LControlKey or Keys.RControlKey or Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.Capital or Keys.LWin or Keys.RWin;

    // Bangla phonetic mode. Letters are held back and collected; when the word ends (space,
    // punctuation, Enter, a shortcut…) the chosen Bangla word is typed, then that key.
    private bool OnBanglaKey(KeyPress k)
    {
        if (IsModifier(k.Key)) return false;
        bool hasWord = _roman.Length > 0;
        bool plain = !k.Ctrl && !k.Alt && !k.Win;
        int sel = _popup.IsShown ? _popup.Selected : 0;

        if (hasWord)
        {
            if (_settings.CtrlNumberSelect && k.Ctrl && !k.Alt && !k.Shift)
            {
                int n = k.Key is >= Keys.D1 and <= Keys.D9 ? k.Key - Keys.D1
                      : k.Key is >= Keys.NumPad1 and <= Keys.NumPad9 ? k.Key - Keys.NumPad1 : -1;
                if (n >= 0 && n < _candidates.Count) { var r = TakeRoman(); Post(() => CommitBangla(r, n, Space())); return true; }
            }
            if (plain)
            {
                switch (k.Key)
                {
                    case Keys.Back:
                        _roman = _roman[..^1];
                        Post(UpdateBangla);
                        return true;
                    case Keys.Escape:
                    {
                        var r = TakeRoman(); // type the Banglish as it is (English)
                        Post(() => { HideBangla(); TextSender.Send(0, r); });
                        return true;
                    }
                    case Keys.Space:
                    {
                        var r = TakeRoman();
                        Post(() => CommitBangla(r, sel, " "));
                        return true;
                    }
                    case Keys.Down or Keys.Right when _popup.IsShown:
                        Post(() => _popup.SetSelected(_popup.Selected + 1));
                        return true;
                    case Keys.Up or Keys.Left when _popup.IsShown:
                        Post(() => _popup.SetSelected(_popup.Selected - 1));
                        return true;
                }
                if (!k.Shift && IsAcceptKey(k.Key))
                {
                    var r = TakeRoman();
                    Post(() => CommitBangla(r, sel, Space()));
                    return true;
                }
            }
        }

        string text = k.Text;
        char c = text.Length == 1 ? text[0] : '\0';

        // Letters (and Avro's ` ^ : inside a word) build the Banglish word.
        if (plain && c != '\0' && (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' || (hasWord && BanglaPhonetic.IsWordChar(c))))
        {
            _roman += c;
            if (_roman.Length == 1) StartWordFont();
            Post(UpdateBangla);
            return true;
        }

        bool sutonny = _settings.BanglaOutput == BanglaEncoding.SutonnyMJ;
        string? output = null;
        if (plain && c is >= '0' and <= '9' && _settings.BanglaDigits)
            output = sutonny ? text : ((char)('০' + (c - '0'))).ToString(); // SutonnyMJ draws ASCII digits as Bangla
        else if (plain && c == '.' && _settings.DotTypesDari)
            output = "।";

        if (output != null)
        {
            var r = TakeRoman();
            Post(() => { if (r.Length > 0) CommitBangla(r, sel, ""); SendBangla(output); });
            return true;
        }

        if (!hasWord) return false;

        // Ctrl+Alt: our own hotkeys (they type the pending word themselves) or AltGr characters.
        if (k.Ctrl && k.Alt) return false;
        // Alt or Win shortcuts usually move focus (Alt+Tab, Win+D): drop the pending word.
        if (k.Alt || k.Win) { Reset(); return false; }

        // Anything else ends the word: punctuation is typed after it, other keys are replayed.
        var roman = TakeRoman();
        if (plain && text.Length > 0 && !char.IsControl(text[0]))
        {
            Post(() => CommitBangla(roman, sel, text));
        }
        else
        {
            var key = k.Key;
            Post(() => CommitBangla(roman, sel, "", key));
        }
        return true;
    }

    private string Space() => _settings.AddSpaceAfterWord ? " " : "";

    private string TakeRoman()
    {
        var r = _roman;
        _roman = "";
        return r;
    }

    private void UpdateBangla()
    {
        var roman = _roman;
        if (roman.Length == 0) { HideBangla(); return; }
        int max = Math.Clamp(_settings.MaxSuggestions, 1, 9);
        var list = _bangla?.Suggest(roman, max) ?? [];
        // Only the literal spelling left (a typo): keep the dictionary words shown for the
        // previous letters until the word ends, after the literal spelling.
        if (list.Count <= 1 && _candidatesFor.Length > 0 && roman.StartsWith(_candidatesFor, StringComparison.Ordinal))
        {
            var oldLiteral = BanglaPhonetic.Transliterate(_candidatesFor);
            list = list.Concat(_candidates.Where(w => w != oldLiteral)).Distinct().Take(max).ToList();
        }
        _candidates = list;
        _candidatesFor = roman;
        _suggestions = [];
        if (_candidates.Count == 0) { _popup.HidePopup(); return; }

        if (_banglaCaret is { } known) { ShowBangla(known, roman); return; }

        // Nothing is typed into the app while a Bangla word is in progress, so the caret
        // stays put: look it up once per word.
        var fg = _foreground;
        bool uia = _settings.UseUIAutomation;
        int id = ++_requestId;
        Task.Run(() =>
        {
            CaretInfo caret;
            try { caret = CaretLocator.Locate(fg, uia); }
            catch { return; }
            Post(() =>
            {
                if (id != _requestId || _roman.Length == 0) return;
                if (caret.IsPasswordField && _settings.HideInPasswordFields)
                {
                    // Never transliterate into a password box: type what was held back, as typed.
                    _banglaSuspended = true;
                    var held = TakeRoman();
                    HideBangla();
                    TextSender.Send(0, held);
                    return;
                }
                _banglaCaret = caret.Bounds;
                ShowBangla(caret.Bounds, _roman);
            });
        });
    }

    private void ShowBangla(Rectangle caret, string roman)
    {
        if (roman != _candidatesFor) return;
        _popup.ShowAt(caret, _candidates, roman, "Space");
    }

    private void HideBangla()
    {
        _candidates = [];
        _candidatesFor = "";
        _banglaCaret = null;
        _popup.HidePopup();
    }

    /// <summary>Types the chosen Bangla word for <paramref name="roman"/>, then <paramref name="after"/> and an optional replayed key.</summary>
    private void CommitBangla(string roman, int index, string after, Keys replay = Keys.None)
    {
        if (roman.Length == 0) { TextSender.Send(0, Encode(after), replay); return; }
        var list = roman == _candidatesFor && _candidates.Count > 0
            ? _candidates
            : _bangla?.Suggest(roman, Math.Clamp(_settings.MaxSuggestions, 1, 9)) ?? [];
        var word = index >= 0 && index < list.Count ? list[index]
                 : list.Count > 0 ? list[0] : BanglaPhonetic.Transliterate(roman);
        HideBangla();
        WaitWordFont();
        TextSender.Send(0, Encode(word + after), replay);
        if (_settings.LearnUsage) _bangla?.RecordWord(word);
    }

    private void SendBangla(string text)
    {
        StartWordFont();
        WaitWordFont();
        TextSender.Send(0, Encode(text));
    }

    /// <summary>In Word, switches the font at the cursor to the Bangla font for the current output (in the background).</summary>
    private void StartWordFont()
    {
        if (!_settings.SetWordFont || !_inWord) return;
        bool ansi = _settings.BanglaOutput == BanglaEncoding.SutonnyMJ;
        var settings = _settings;
        _fontTask = Task.Run(() =>
        {
            var font = settings.WordFontFor(settings.BanglaOutput); // falls back if the chosen font isn't installed
            if (font == null) return;
            var previous = WordFont.Apply(font, complexScript: !ansi);
            if (previous != null) Post(() => { _wordFontPrevious ??= previous; _wordFontOurs = font; });
        });
    }

    // The word must not be typed before the font is set, or it lands in the old font.
    private void WaitWordFont()
    {
        var t = _fontTask;
        if (t != null && !t.IsCompleted) t.Wait(400);
    }

    /// <summary>When switching back to English in Word, puts back the font that was there before Bangla.</summary>
    public void RestoreWordFont()
    {
        if (_wordFontPrevious is not { } previous || _wordFontOurs is not { } ours) return;
        _wordFontPrevious = _wordFontOurs = null;
        _fontTask = null;
        if (_settings.SetWordFont && _inWord) Task.Run(() => WordFont.Restore(ours, previous));
    }

    private string Encode(string unicode) =>
        _settings.BanglaOutput == BanglaEncoding.SutonnyMJ ? BijoyConverter.Convert(unicode) : unicode;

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
            _engine?.RecordWord(w, _settings.LearnNewWords);
        Reset();
    }

    private void Reset()
    {
        _word = "";
        _suggestions = [];
        _roman = "";
        _candidates = [];
        _candidatesFor = "";
        _banglaCaret = null;
        _banglaSuspended = false;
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

        if (_engine == null) return;
        var list = _engine.Suggest(word, Math.Clamp(_settings.MaxSuggestions, 1, 9));
        // A misspelt word may match nothing: keep the last suggestions until the word ends,
        // so the intended word can still be picked (it replaces what was typed).
        if (list.Count == 0)
            list = _suggestions.Where(w => !w.Equals(word, StringComparison.OrdinalIgnoreCase)).ToList();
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

        if (_settings.LearnUsage && !_passwordField) _engine?.RecordWord(completion.FinalWord, _settings.LearnNewWords);
        _suggestions = [];
        _requestId++;
        _popup.HidePopup();
        // Without a trailing space the user can keep typing the same word (colour -> colours).
        _word = _settings.AddSpaceAfterWord ? "" : completion.FinalWord;
    }

    private string ProcessName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (!_processNames.TryGetValue(pid, out var name))
        {
            try { name = Process.GetProcessById((int)pid).ProcessName; } catch { name = ""; }
            if (_processNames.Count > 200) _processNames.Clear();
            _processNames[pid] = name;
        }
        return name;
    }

    private bool IsExcluded(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return true; // our own settings window
        var name = ProcessName(hwnd);
        return _settings.ExcludedApps.Any(x =>
            string.Equals(Path.GetFileNameWithoutExtension(x.Trim()), name, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        _focusWatch.Dispose();
        _hintTimer.Dispose();
        _hooks.Dispose();
        _popup.Dispose();
    }
}
