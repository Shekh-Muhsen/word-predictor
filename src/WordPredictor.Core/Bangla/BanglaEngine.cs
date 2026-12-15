using System.Text;

namespace WordPredictor.Core.Bangla;

/// <summary>
/// Bangla word prediction from Banglish input. Every dictionary word is indexed by its loose
/// sound key (<see cref="BanglaPhonetic.KeyFromBangla"/>); what the user types is turned into the
/// same kind of key, so "valo", "bhalo" and "bhaalo" all find ভালো. Results are ranked by how
/// common the word is, whether it matches the whole typed sound, and how often the user chose it.
/// The literal phonetic spelling is always offered too, so any word can be typed.
///
/// The ~400,000 built-in words are packed into a handful of flat arrays (one string holding every
/// word, one byte array holding every ASCII key, plus offsets) instead of millions of small
/// objects, which keeps the memory cost to roughly 15 MB.
/// </summary>
public sealed class BanglaEngine
{
    private const long CustomWordFrequency = 1_000_000;

    // Built-in words, sorted by key then by frequency (most common first).
    private readonly string _words;        // all words back to back
    private readonly int[] _wordStart;     // n + 1 offsets into _words
    private readonly byte[] _keys;         // all keys back to back (ASCII)
    private readonly int[] _keyStart;      // n + 1 offsets into _keys
    private readonly int[] _freq;
    private readonly int[] _byWord;        // entry indexes sorted by word, for "is this a known word?"

    // The user's own words and words learned from typing: few, kept as plain objects.
    private (string Key, string Word, long Frequency)[] _extra = [];
    private readonly Dictionary<string, int> _usage = new(StringComparer.Ordinal);
    private readonly List<string> _customWords = [];
    private readonly object _lock = new();

    public event Action? UsageChanged;

    public BanglaEngine(IEnumerable<(string Word, long Frequency)> words)
    {
        var raw = new List<(byte[] Key, string Word, int Freq)>();
        foreach (var (w, f) in words)
        {
            var key = BanglaPhonetic.KeyFromBangla(w);
            if (key.Length == 0) continue;
            raw.Add((Encoding.ASCII.GetBytes(key), w, (int)Math.Min(f, int.MaxValue)));
        }
        raw.Sort((a, b) =>
        {
            int c = a.Key.AsSpan().SequenceCompareTo(b.Key);
            return c != 0 ? c : b.Freq.CompareTo(a.Freq);
        });

        int n = raw.Count;
        _wordStart = new int[n + 1];
        _keyStart = new int[n + 1];
        _freq = new int[n];
        var allWords = new StringBuilder(n * 8);
        var keys = new List<byte>(n * 7);
        for (int i = 0; i < n; i++)
        {
            _wordStart[i] = allWords.Length;
            _keyStart[i] = keys.Count;
            allWords.Append(raw[i].Word);
            keys.AddRange(raw[i].Key);
            _freq[i] = raw[i].Freq;
        }
        _wordStart[n] = allWords.Length;
        _keyStart[n] = keys.Count;
        _words = allWords.ToString();
        _keys = keys.ToArray();
        raw.Clear();

        _byWord = new int[n];
        for (int i = 0; i < n; i++) _byWord[i] = i;
        Array.Sort(_byWord, (a, b) => Word(a).SequenceCompareTo(Word(b)));
    }

    public int WordCount => _freq.Length + _extra.Length;

    private ReadOnlySpan<char> Word(int i) => _words.AsSpan(_wordStart[i], _wordStart[i + 1] - _wordStart[i]);
    private ReadOnlySpan<byte> Key(int i) => _keys.AsSpan(_keyStart[i], _keyStart[i + 1] - _keyStart[i]);

    private bool IsKnown(string word)
    {
        int lo = 0, hi = _byWord.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >>> 1;
            int c = Word(_byWord[mid]).SequenceCompareTo(word);
            if (c == 0) return true;
            if (c < 0) lo = mid + 1; else hi = mid - 1;
        }
        return false;
    }

    /// <summary>Loads the Bangla dictionary embedded in this assembly (Data/words-bn.tsv).</summary>
    public static BanglaEngine LoadEmbedded()
    {
        var asm = typeof(BanglaEngine).Assembly;
        using var stream = asm.GetManifestResourceStream("WordPredictor.Core.Data.words-bn.tsv");
        if (stream == null) return new BanglaEngine([]);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return new BanglaEngine(ParseTsv(reader));
    }

    public static IEnumerable<(string, long)> ParseTsv(TextReader reader)
    {
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0) { if (line.Length > 0) yield return (line, 0); continue; }
            long.TryParse(line.AsSpan(tab + 1), out var f);
            yield return (line[..tab], f);
        }
    }

    /// <summary>The user's own Bangla words (always suggested first when they match).</summary>
    public void SetCustomWords(IEnumerable<string> words)
    {
        lock (_lock)
        {
            _customWords.Clear();
            _customWords.AddRange(words.Select(w => BijoyConverter.NormalizeNukta(w.Trim()))
                .Where(w => w.Length > 0 && w.Any(IsBangla)).Distinct());
            RebuildExtra();
        }
    }

    public static bool IsBangla(char c) => c is >= 'ঀ' and <= '৿';

    public IReadOnlyDictionary<string, int> UsageCounts { get { lock (_lock) return new Dictionary<string, int>(_usage); } }

    public void LoadLearned(IDictionary<string, int>? usage)
    {
        lock (_lock)
        {
            _usage.Clear();
            if (usage != null) foreach (var kv in usage) _usage[kv.Key] = kv.Value;
            RebuildExtra();
        }
    }

    public void ClearLearned() => LoadLearned(null);

    /// <summary>Records a word the user committed. Words not in the dictionary are learned too,
    /// so names and new words typed phonetically show up next time.</summary>
    public void RecordWord(string word)
    {
        word = BijoyConverter.NormalizeNukta(word.Trim());
        if (word.Length < 2 || !word.All(IsBangla)) return;
        lock (_lock)
        {
            int n = _usage.GetValueOrDefault(word) + 1;
            _usage[word] = n;
            if (n == 2 && !IsKnown(word)) RebuildExtra(); // learned after two uses
        }
        UsageChanged?.Invoke();
    }

    /// <summary>Best Bangla words for the Banglish <paramref name="roman"/> typed so far.</summary>
    public IReadOnlyList<string> Suggest(string roman, int max)
    {
        if (string.IsNullOrEmpty(roman) || max <= 0) return [];
        var literal = BanglaPhonetic.Transliterate(roman);
        var keyText = BanglaPhonetic.KeyFromRoman(roman);
        var key = Encoding.ASCII.GetBytes(keyText);

        var scored = new List<(double Score, int Index, string? Word, bool Exact)>();
        if (key.Length > 0)
        {
            Scan(key, keyText, literal, 0, 60000, scored);
            // Nothing common matches the whole sound: the user may have spelled a complex word a
            // little differently (an extra "a", "hm" for হ্ম…). Try looser keys, ranked a bit lower.
            if (!scored.Exists(x => x.Exact && (x.Index < 0 || _freq[x.Index] >= 100)))
            {
                foreach (var loose in BanglaPhonetic.LooseKeys(keyText))
                {
                    var found = new List<(double Score, int Index, string? Word, bool Exact)>();
                    Scan(Encoding.ASCII.GetBytes(loose), loose, literal, 0.5, 3000, found);
                    scored.AddRange(found.Where(x => x.Exact));
                }
            }
            // A letter may have been mistyped, left out or doubled (bhaloo, pottasa, bangldesh):
            // offer words that sound nearly the same, ranked below the ones that match.
            if (key.Length >= 3)
                ScanSimilar(key, max, scored);
        }

        scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        var result = new List<string>(max + 1);
        foreach (var x in scored)
        {
            var w = x.Word ?? Word(x.Index).ToString();
            if (!result.Contains(w)) result.Add(w);
            if (result.Count == max) break;
        }
        if (literal.Length > 0 && !result.Contains(literal))
        {
            // The literal spelling goes first unless a dictionary word matches the whole sound typed.
            bool dictionaryWins = scored.Exists(x => x.Exact);
            result.Insert(dictionaryWins ? Math.Min(1, result.Count) : 0, literal);
            if (result.Count > max) result.RemoveAt(result.Count - 1);
        }
        return result;
    }

    // Scores every word whose key starts with key; penalty is subtracted from each score.
    private void Scan(byte[] key, string keyText, string literal, double penalty, int budget,
        List<(double Score, int Index, string? Word, bool Exact)> scored)
    {
        int lo = 0, hi = _freq.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (Key(mid).SequenceCompareTo(key) < 0) lo = mid + 1; else hi = mid;
        }
        // Short keys match thousands of words; cap the scan.
        for (int i = lo; i < _freq.Length && budget-- > 0 && Key(i).StartsWith(key); i++)
        {
            int klen = _keyStart[i + 1] - _keyStart[i];
            bool exact = klen == key.Length;
            double s = Score(_freq[i], UsageOf(Word(i))) - penalty;
            s += exact ? 2.5 : -0.12 * (klen - key.Length);
            if (Word(i).SequenceEqual(literal)) s += 0.5; // a small nudge: rare typos can equal the literal spelling
            if (penalty > 0 && _freq[i] < 2) s -= 1; // a loose key: rare forms (most entries) are mostly noise
            scored.Add((s, i, null, exact));
        }

        (string Key, string Word, long Frequency)[] extra;
        lock (_lock) extra = _extra;
        foreach (var e in extra)
        {
            if (!e.Key.StartsWith(keyText, StringComparison.Ordinal)) continue;
            bool exact = e.Key.Length == keyText.Length;
            double s = Score(e.Frequency, UsageOf(e.Word)) - penalty;
            s += exact ? 2.5 : -0.12 * (e.Key.Length - keyText.Length);
            scored.Add((s, -1, e.Word, exact));
        }
    }

    // Words whose key begins within one edit (two for long keys) of the typed key, ranked below
    // real matches. Only keys with the same first sound are checked, which keeps this fast.
    private void ScanSimilar(byte[] key, int max, List<(double Score, int Index, string? Word, bool Exact)> scored)
    {
        int maxEdits = key.Length >= 6 ? 2 : 1;
        int lo = 0, hi = _freq.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (Key(mid)[0] < key[0]) lo = mid + 1; else hi = mid;
        }
        var found = new List<(double Score, int Index, string? Word, bool Exact)>();
        for (int i = lo; i < _freq.Length && Key(i)[0] == key[0]; i++)
        {
            var k = Key(i);
            int d = EditDistance.Prefix<byte>(key, k, maxEdits, out int full);
            if (d == 0 || d > maxEdits) continue; // exact prefixes were scored already
            // Most of the 400,000 entries are rare forms: those only count as whole-word near matches.
            if (_freq[i] < 2 && full > 1) continue;
            // One edit from the whole word ranks 2 below an exact match; a mere start, lower still.
            double s = Score(_freq[i], UsageOf(Word(i))) + 2.0 - 1.5 * d;
            if (full > d) s -= 1.5 + 0.12 * Math.Max(0, k.Length - key.Length);
            found.Add((s, i, null, false));
        }
        found.Sort((a, b) => b.Score.CompareTo(a.Score));
        scored.AddRange(found.Take(max * 3));
    }

    private int UsageOf(ReadOnlySpan<char> word)
    {
        lock (_lock)
        {
            if (_usage.Count == 0) return 0;
            return _usage.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(word, out var n) ? n : 0;
        }
    }

    private static double Score(long frequency, int used) => Math.Log10(frequency + 10) + 2.0 * Math.Log2(1 + used);

    private void RebuildExtra()
    {
        var list = new List<(string, string, long)>();
        foreach (var w in _customWords)
        {
            var k = BanglaPhonetic.KeyFromBangla(w);
            if (k.Length > 0) list.Add((k, w, CustomWordFrequency));
        }
        foreach (var kv in _usage)
        {
            if (kv.Value >= 2 && !_customWords.Contains(kv.Key) && !IsKnown(kv.Key))
            {
                var k = BanglaPhonetic.KeyFromBangla(kv.Key);
                if (k.Length > 0) list.Add((k, kv.Key, 0));
            }
        }
        _extra = list.ToArray();
    }
}
