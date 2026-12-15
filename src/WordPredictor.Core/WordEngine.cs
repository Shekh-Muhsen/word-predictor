using System.Reflection;

namespace WordPredictor.Core;

public enum DictionaryRegion { US, UK, Both }

/// <summary>How to turn what the user typed into the chosen word.</summary>
/// <param name="Backspaces">Characters to delete first (only when the typed letters' case must change).</param>
/// <param name="Text">Text to type after deleting.</param>
/// <param name="FinalWord">The whole word as it will appear.</param>
public readonly record struct Completion(int Backspaces, string Text, string FinalWord);

/// <summary>Prefix-based word prediction over a frequency-ranked UK/US dictionary.</summary>
public sealed class WordEngine
{
    private sealed record Entry(string Word, string Lower, long Frequency, char Region);

    private const long CustomWordFrequency = 1_000_000;
    private const int NewWordThreshold = 3;

    private readonly List<Entry> _baseEntries;
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private Entry[] _index = [];
    private readonly Dictionary<string, int> _usage = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _newWords = new(StringComparer.Ordinal);
    private readonly List<string> _customWords = [];
    private readonly object _lock = new();

    public DictionaryRegion Region { get; set; } = DictionaryRegion.US;

    /// <summary>Raised when usage counts change, so the host can persist them.</summary>
    public event Action? UsageChanged;

    public WordEngine(IEnumerable<(string Word, long Frequency, char Region)> words)
    {
        _baseEntries = words.Select(w => new Entry(w.Word, w.Word.ToLowerInvariant(), w.Frequency, w.Region)).ToList();
        foreach (var e in _baseEntries) _known.Add(e.Lower);
        Rebuild();
    }

    public int WordCount => _index.Length;

    /// <summary>Loads the dictionary embedded in this assembly (Data/words.tsv).</summary>
    public static WordEngine LoadEmbedded()
    {
        var asm = typeof(WordEngine).Assembly;
        using var stream = asm.GetManifestResourceStream("WordPredictor.Core.Data.words.tsv")
            ?? throw new InvalidOperationException("Embedded dictionary not found.");
        using var reader = new StreamReader(stream);
        return new WordEngine(ParseTsv(reader));
    }

    public static IEnumerable<(string, long, char)> ParseTsv(TextReader reader)
    {
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var parts = line.Split('\t');
            if (parts.Length < 3 || parts[0].Length == 0) continue;
            long.TryParse(parts[1], out var f);
            yield return (parts[0], f, parts[2].Length > 0 ? parts[2][0] : 'B');
        }
    }

    /// <summary>Replaces the user's own word list (always suggested, in every region).</summary>
    public void SetCustomWords(IEnumerable<string> words)
    {
        lock (_lock)
        {
            _customWords.Clear();
            _customWords.AddRange(words.Select(w => Normalize(w.Trim())).Where(w => w.Length > 0).Distinct());
            Rebuild();
        }
    }

    public IReadOnlyDictionary<string, int> UsageCounts { get { lock (_lock) return new Dictionary<string, int>(_usage); } }
    public IReadOnlyDictionary<string, int> NewWordCounts { get { lock (_lock) return new Dictionary<string, int>(_newWords); } }

    public void LoadLearned(IDictionary<string, int>? usage, IDictionary<string, int>? newWords)
    {
        lock (_lock)
        {
            _usage.Clear();
            _newWords.Clear();
            if (usage != null) foreach (var kv in usage) _usage[kv.Key] = kv.Value;
            if (newWords != null) foreach (var kv in newWords) _newWords[kv.Key] = kv.Value;
            Rebuild();
        }
    }

    public void ClearLearned() => LoadLearned(null, null);

    /// <summary>Records a finished word. Dictionary words get a ranking boost; unknown words
    /// are only remembered when <paramref name="learnNewWords"/> is on, and suggested after
    /// they have been typed <see cref="NewWordThreshold"/> times.</summary>
    public void RecordWord(string word, bool learnNewWords)
    {
        word = Normalize(word);
        if (word.Length < 2) return;
        var lower = word.ToLowerInvariant();
        bool changed = false;
        lock (_lock)
        {
            if (_known.Contains(lower) || _customWords.Any(c => c.Equals(lower, StringComparison.OrdinalIgnoreCase)))
            {
                _usage[lower] = _usage.GetValueOrDefault(lower) + 1;
                changed = true;
            }
            else if (learnNewWords && word.All(c => char.IsLetter(c) || c == '\''))
            {
                var n = _newWords.GetValueOrDefault(word) + 1;
                _newWords[word] = n;
                _usage[lower] = _usage.GetValueOrDefault(lower) + 1;
                if (n == NewWordThreshold) Rebuild();
                changed = true;
            }
        }
        if (changed) UsageChanged?.Invoke();
    }

    /// <summary>Best completions for <paramref name="prefix"/>, already in the case the user typed.</summary>
    public IReadOnlyList<string> Suggest(string prefix, int max)
    {
        prefix = Normalize(prefix);
        if (prefix.Length == 0 || max <= 0) return [];
        var lowerPrefix = prefix.ToLowerInvariant();

        Entry[] index;
        lock (_lock) index = _index;

        int lo = 0, hi = index.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (string.CompareOrdinal(index[mid].Lower, lowerPrefix) < 0) lo = mid + 1; else hi = mid;
        }

        var best = new List<(double Score, Entry E)>();
        for (int i = lo; i < index.Length && index[i].Lower.StartsWith(lowerPrefix, StringComparison.Ordinal); i++)
        {
            var e = index[i];
            if (Region == DictionaryRegion.US && e.Region == 'G') continue;
            if (Region == DictionaryRegion.UK && e.Region == 'U') continue;
            var shown = ApplyCase(prefix, e.Word);
            if (shown == prefix) continue; // nothing to complete
            best.Add((Score(e), e));
        }

        var result = best.OrderByDescending(b => b.Score)
                   .ThenBy(b => b.E.Word.Length)
                   .Select(b => ApplyCase(prefix, b.E.Word))
                   .Distinct(StringComparer.Ordinal)
                   .Take(max)
                   .ToList();

        // A typo (helo, thier, recieve) matches few or no words: fill up with near spellings.
        if (result.Count < max && lowerPrefix.Length >= 3)
        {
            foreach (var w in Similar(index, prefix, lowerPrefix, max))
            {
                if (result.Count == max) break;
                if (!result.Contains(w)) result.Add(w);
            }
        }
        return result;
    }

    // Words whose beginning is one edit (two for long words) away from what was typed, best first.
    private IEnumerable<string> Similar(Entry[] index, string prefix, string lowerPrefix, int max)
    {
        int maxEdits = lowerPrefix.Length >= 7 ? 2 : 1;
        var found = new List<(double Score, Entry E)>();
        // Typos rarely hit the first letter; the second covers a swapped first pair (hte → the).
        foreach (var first in lowerPrefix[..2].Distinct())
        {
            var start = first.ToString();
            int lo = 0, hi = index.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >>> 1;
                if (string.CompareOrdinal(index[mid].Lower, start) < 0) lo = mid + 1; else hi = mid;
            }
            for (int i = lo; i < index.Length && index[i].Lower[0] == first; i++)
            {
                var e = index[i];
                if (Region == DictionaryRegion.US && e.Region == 'G') continue;
                if (Region == DictionaryRegion.UK && e.Region == 'U') continue;
                int d = EditDistance.Prefix<char>(lowerPrefix, e.Lower, maxEdits, out int full);
                if (d == 0 || d > maxEdits) continue; // exact prefixes are already listed
                // Whole-word matches (recieve → receive) beat longer words that merely start alike.
                double s = Score(e) - 2.5 * d + (full <= d ? 1.5 : -0.05 * (e.Lower.Length - lowerPrefix.Length));
                found.Add((s, e));
            }
        }
        return found.OrderByDescending(f => f.Score)
                    .Select(f => ApplyCase(prefix, f.E.Word))
                    .Where(w => !w.Equals(prefix, StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.Ordinal)
                    .Take(max);
    }

    private double Score(Entry e)
    {
        int used;
        lock (_lock) used = _usage.GetValueOrDefault(e.Lower);
        return Math.Log10(e.Frequency + 10) + 1.5 * Math.Log2(1 + used);
    }

    /// <summary>Works out what to type so that <paramref name="typed"/> becomes <paramref name="word"/>.</summary>
    public static Completion Complete(string typed, string word)
    {
        var final = ApplyCase(typed, word);
        return final.StartsWith(typed, StringComparison.Ordinal)
            ? new Completion(0, final[typed.Length..], final)
            : new Completion(typed.Length, final, final);
    }

    /// <summary>Matches the suggestion's case to what was typed: "Hel" → "Hello", "HEL" → "HELLO";
    /// words that carry their own capitals (London, NASA) keep them.</summary>
    public static string ApplyCase(string typed, string word)
    {
        int letters = typed.Count(char.IsLetter);
        bool typedAllUpper = letters >= 2 && typed.Where(char.IsLetter).All(char.IsUpper);
        if (typedAllUpper) return word.ToUpperInvariant();
        if (word.Any(char.IsUpper)) return word;
        if (typed.Length > 0 && char.IsUpper(typed[0])) return char.ToUpperInvariant(word[0]) + word[1..];
        return word;
    }

    private static string Normalize(string s) => s.Replace('’', '\'');

    private void Rebuild()
    {
        var all = new List<Entry>(_baseEntries.Count + _customWords.Count + _newWords.Count);
        all.AddRange(_baseEntries);
        foreach (var w in _customWords)
            all.Add(new Entry(w, w.ToLowerInvariant(), CustomWordFrequency, 'B'));
        foreach (var kv in _newWords)
            if (kv.Value >= NewWordThreshold && !_known.Contains(kv.Key.ToLowerInvariant()))
                all.Add(new Entry(kv.Key, kv.Key.ToLowerInvariant(), 0, 'B'));
        all.Sort((a, b) => string.CompareOrdinal(a.Lower, b.Lower));
        _index = all.ToArray();
    }
}
