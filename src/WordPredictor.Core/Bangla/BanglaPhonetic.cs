using System.Text;

namespace WordPredictor.Core.Bangla;

/// <summary>
/// Avro-style phonetic typing: turns Banglish ("ami tomake bhalobashi") into Bangla Unicode
/// (আমি তোমাকে ভালবাসি). Vowels become vowel signs after a consonant; two consonants that form a
/// known conjunct (ন্ত, ক্ষ, স্ত্র…) are joined with a hasant; r before a consonant becomes reph and
/// r/l after one becomes a phala. Case matters only for the letters where Avro uses it:
/// T ট, D ড, N ণ, S শ / Sh ষ, R ড়, O ও, I ঈ, U ঊ, OI ঐ, OU ঔ, Z য-ফলা, NG ঞ, Ng ঙ.
/// A backtick (`) stops two letters from joining.
/// </summary>
public static class BanglaPhonetic
{
    private enum Kind { Consonant, Vowel, Sign, Breaker, YaPhala, BaPhala, Ng, Other }

    private sealed record Rule(string Roman, Kind Kind, string Independent, string Sign = "");

    // Longest patterns are tried first.
    private static readonly Rule[] Rules = BuildRules();
    private static readonly int MaxRoman = Rules.Max(r => r.Roman.Length);
    private static readonly Dictionary<string, Rule> ByRoman = Rules.ToDictionary(r => r.Roman, StringComparer.Ordinal);

    // Consonant pairs that join into a conjunct (from the Bijoy conjunct table, plus reph and phalas).
    private static readonly HashSet<(char, char)> Joinable = BuildJoinable();

    private static Rule[] BuildRules()
    {
        var c = Kind.Consonant;
        var v = Kind.Vowel;
        var list = new List<Rule>
        {
            // vowels: independent form, sign form after a consonant
            new("rri", v, "ঋ", "ৃ"), new("OI", v, "ঐ", "ৈ"), new("OU", v, "ঔ", "ৌ"),
            new("ee", v, "ঈ", "ী"), new("I", v, "ঈ", "ী"), new("i", v, "ই", "ি"),
            new("oo", v, "ঊ", "ূ"), new("U", v, "ঊ", "ূ"), new("u", v, "উ", "ু"),
            new("a", v, "আ", "া"), new("e", v, "এ", "ে"), new("O", v, "ও", "ো"), new("o", v, "অ", ""),

            // consonants (some are whole conjuncts)
            new("kkh", c, "ক্ষ"), new("ksh", c, "ক্ষ"), new("kSh", c, "ক্ষ"), new("kh", c, "খ"), new("k", c, "ক"), new("q", c, "ক"), new("x", c, "ক্স"),
            new("gg", c, "জ্ঞ"), new("gh", c, "ঘ"), new("g", c, "গ"),
            new("Ng", c, "ঙ"), new("NG", c, "ঞ"),
            new("chh", c, "ছ"), new("ch", c, "চ"), new("c", c, "চ"),
            new("jh", c, "ঝ"), new("j", c, "জ"), new("J", c, "জ"),
            new("Th", c, "ঠ"), new("T", c, "ট"), new("Dh", c, "ঢ"), new("D", c, "ড"), new("N", c, "ণ"),
            new("t``", c, "ৎ"), new("th", c, "থ"), new("t", c, "ত"), new("dh", c, "ধ"), new("d", c, "দ"), new("n", c, "ন"),
            new("ph", c, "ফ"), new("p", c, "প"), new("f", c, "ফ"), new("bh", c, "ভ"), new("b", c, "ব"), new("v", c, "ভ"), new("m", c, "ম"),
            new("z", c, "য"), new("r", c, "র"), new("l", c, "ল"),
            new("Sh", c, "ষ"), new("sh", c, "শ"), new("S", c, "শ"), new("s", c, "স"), new("h", c, "হ"),
            new("Rh", c, "ঢ়"), new("R", c, "ড়"), new("Y", c, "য়"),

            // context-dependent
            new("y", Kind.YaPhala, "য়", "্য"), new("Z", Kind.YaPhala, "্য", "্য"),
            new("w", Kind.BaPhala, "ও", "্ব"),
            new("ng", Kind.Ng, "ং"),
            new(":", Kind.Sign, "ঃ"), new("^", Kind.Sign, "ঁ"),
            new("`", Kind.Breaker, ""),
            new(".", Kind.Other, "।"), new("$", Kind.Other, "৳"),
        };
        for (int d = 0; d <= 9; d++) list.Add(new(d.ToString(), Kind.Other, ((char)('০' + d)).ToString()));
        return list
            .Select(r => r with { Independent = BijoyConverter.NormalizeNukta(r.Independent), Sign = BijoyConverter.NormalizeNukta(r.Sign) })
            .OrderByDescending(r => r.Roman.Length).ToArray();
    }

    private static HashSet<(char, char)> BuildJoinable()
    {
        var set = new HashSet<(char, char)>();
        foreach (var (u, _) in BijoyConverter.Conjuncts)
        {
            var s = BijoyConverter.NormalizeNukta(u);
            for (int i = 1; i + 1 < s.Length; i++)
                if (s[i] == '্' && BijoyConverter.IsConsonant(s[i - 1]) && BijoyConverter.IsConsonant(s[i + 1]))
                    set.Add((s[i - 1], s[i + 1]));
        }
        const string consonants = "কখগঘঙচছজঝঞটঠডঢণতথদধনপফবভমযলশষসহ";
        foreach (var x in consonants)
        {
            set.Add(('র', x));  // reph: rk → র্ক
            set.Add((x, 'র'));  // ra-phala: pr → প্র
        }
        foreach (var x in "কগপফবমসশল") set.Add((x, 'ল')); // la-phala: kl → ক্ল
        foreach (var x in "কগঙচজটডণতদনপবমলশষসহ") set.Add((x, x)); // doubled: kk → ক্ক, ll → ল্ল
        set.Remove(('র', 'র'));
        return set;
    }

    /// <summary>Letters that are part of a word in phonetic mode.</summary>
    public static bool IsWordChar(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '`' or '^' or ':';

    // Avro only distinguishes case for these letters; any other capital is read as lowercase.
    private static string NormalizeCase(string roman)
    {
        var sb = new StringBuilder(roman.Length);
        for (int i = 0; i < roman.Length; i++)
        {
            char ch = roman[i];
            bool keep = ch is 'O' or 'I' or 'U' or 'T' or 'D' or 'N' or 'S' or 'R' or 'Z' or 'J' or 'Y'
                        || (ch == 'G' && i > 0 && roman[i - 1] == 'N');
            sb.Append(keep || !char.IsUpper(ch) ? ch : char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }

    public static string Transliterate(string roman)
    {
        if (string.IsNullOrEmpty(roman)) return "";
        roman = NormalizeCase(roman);
        var sb = new StringBuilder(roman.Length * 2);
        char lastConsonant = '\0'; // last consonant written, if the previous token was a consonant
        bool afterConsonant = false;

        int i = 0;
        while (i < roman.Length)
        {
            Rule? rule = null;
            for (int len = Math.Min(MaxRoman, roman.Length - i); len > 0 && rule == null; len--)
                ByRoman.TryGetValue(roman.Substring(i, len), out rule);

            if (rule == null)
            {
                sb.Append(roman[i]);
                afterConsonant = false;
                i++;
                continue;
            }
            i += rule.Roman.Length;

            switch (rule.Kind)
            {
                case Kind.Consonant:
                {
                    char first = rule.Independent[0];
                    if (afterConsonant && Joinable.Contains((lastConsonant, first))) sb.Append('্');
                    sb.Append(rule.Independent);
                    lastConsonant = rule.Independent[^1];
                    afterConsonant = true;
                    break;
                }
                case Kind.Ng:
                {
                    // ng before k/g sounds is the nasal consonant ঙ (ঙ্ক, ঙ্গ); otherwise anusvara ং.
                    bool velar = i < roman.Length && roman[i] is 'k' or 'g';
                    if (velar)
                    {
                        if (afterConsonant && Joinable.Contains((lastConsonant, 'ঙ'))) sb.Append('্');
                        sb.Append('ঙ');
                        lastConsonant = 'ঙ';
                        afterConsonant = true;
                    }
                    else
                    {
                        sb.Append('ং');
                        afterConsonant = false;
                    }
                    break;
                }
                case Kind.Vowel:
                    sb.Append(afterConsonant ? rule.Sign : rule.Independent);
                    afterConsonant = false;
                    break;
                case Kind.YaPhala:
                    if (afterConsonant)
                    {
                        sb.Append("্য");
                        lastConsonant = 'য'; // a vowel after it still becomes a sign: bya → ব্যা
                    }
                    else
                    {
                        sb.Append(rule.Independent == "্য" ? "য" : "য়");
                        lastConsonant = 'য়'; // য়
                        afterConsonant = true;
                    }
                    break;
                case Kind.BaPhala:
                    if (afterConsonant) { sb.Append("্ব"); lastConsonant = 'ব'; }
                    else { sb.Append('ও'); afterConsonant = false; }
                    break;
                case Kind.Sign:
                    sb.Append(rule.Independent);
                    if (rule.Independent != "ঁ") afterConsonant = false;
                    break;
                case Kind.Breaker:
                    afterConsonant = false;
                    break;
                default:
                    sb.Append(rule.Independent);
                    afterConsonant = false;
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// A loose sound key shared by Banglish and Bangla spellings, so "valobasha", "bhalobasa" and
    /// ভালোবাসা all give the same key. Aspirates merge with plain consonants (kh/k, th/t…), s/sh/ষ
    /// merge, i/ee and u/oo merge, the short "o" (and the inherent vowel it stands for) is dropped,
    /// y/w glides are dropped and doubled letters collapse.
    /// </summary>
    public static string KeyFromRoman(string roman)
    {
        var s = roman.ToLowerInvariant();
        var sb = new StringBuilder(s.Length);
        int i = 0;
        while (i < s.Length)
        {
            string rest = s[i..];
            string? key = null;
            int used = 1;
            foreach (var (pat, k) in RomanKeyMap)
            {
                if (rest.StartsWith(pat, StringComparison.Ordinal)) { key = k; used = pat.Length; break; }
            }
            if (key == null)
            {
                char ch = s[i];
                key = ch is >= 'a' and <= 'z' ? ch.ToString() : "";
            }
            sb.Append(key);
            i += used;
        }
        return Collapse(sb);
    }

    // Order matters: longer patterns first.
    private static readonly (string, string)[] RomanKeyMap =
    [
        ("chh", "c"), ("kkh", "k"), ("ksh", "k"), ("rri", "ri"),
        ("kh", "k"), ("gh", "g"), ("ch", "c"), ("jh", "j"), ("th", "t"), ("dh", "d"), ("ph", "p"), ("bh", "b"), ("sh", "s"),
        ("rh", "r"), ("ee", "i"), ("oo", "u"), ("gg", "g"), ("gy", "g"),
        ("x", "ks"), ("q", "k"), ("z", "j"), ("v", "b"), ("f", "p"), ("w", ""), ("y", ""), ("o", ""),
    ];

    public static string KeyFromBangla(string word)
    {
        var s = BijoyConverter.NormalizeNukta(word.Normalize(NormalizationForm.FormC));
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            // ক্ষ and জ্ঞ are usually typed as one sound (kh / gy).
            if (ch == 'ক' && i + 2 < s.Length && s[i + 1] == '্' && s[i + 2] == 'ষ') { sb.Append('k'); i += 2; continue; }
            if (ch == 'জ' && i + 2 < s.Length && s[i + 1] == '্' && s[i + 2] == 'ঞ') { sb.Append('g'); i += 2; continue; }
            // হ্ম and হ্ন are said (and typed) as mh / nh: ব্রাহ্মণ "bramhon", চিহ্ন "chinho".
            if (ch == 'হ' && i + 2 < s.Length && s[i + 1] == '্' && s[i + 2] is 'ম' or 'ন')
            {
                sb.Append(BanglaKey(s[i + 2])).Append('h');
                i += 2;
                continue;
            }
            // য-ফলা and ব-ফলা are glides: dropped like y/w. After a reph (র্য, র্ব) the letter is
            // a full sound, as in পর্যন্ত "porjonto" and পূর্ব "purbo".
            if (ch == '্' && i + 1 < s.Length && s[i + 1] is 'য' or 'ব' && !IsReph(s, i - 1)) { i++; continue; }
            sb.Append(BanglaKey(ch));
        }
        return Collapse(sb);
    }

    // র at index i is a reph if a hasant follows and it isn't itself the end of a conjunct.
    private static bool IsReph(string s, int i) =>
        i >= 0 && s[i] == 'র' && i + 1 < s.Length && s[i + 1] == '্' && (i == 0 || s[i - 1] != '্');

    /// <summary>
    /// Looser variants of a roman key, tried when the key itself finds no whole-word match:
    /// an extra "a" typed for the inherent vowel (mohattwo → মহত্ত্ব, swapno → স্বপ্ন), "hm"/"hn"
    /// typed in spelling order (brahmon → ব্রাহ্মণ), "n" before k/g for ং (sankhya → সংখ্যা), and "n"
    /// for chandrabindu (chand → চাঁদ).
    /// </summary>
    public static IEnumerable<string> LooseKeys(string key)
    {
        var bases = new HashSet<string>(StringComparer.Ordinal) { key };
        var swapped = new StringBuilder(key);
        for (int i = 0; i + 1 < swapped.Length; i++)
            if (swapped[i] == 'h' && swapped[i + 1] is 'm' or 'n') { (swapped[i], swapped[i + 1]) = (swapped[i + 1], 'h'); i++; }
        bases.Add(swapped.ToString());
        foreach (var b in bases.ToArray())
        {
            var sb = new StringBuilder(b.Length + 2);
            for (int i = 0; i < b.Length; i++)
            {
                sb.Append(b[i]);
                if (b[i] == 'n' && (i == 0 || b[i - 1] != 'n') && i + 1 < b.Length && b[i + 1] is 'k' or 'g') sb.Append('g');
            }
            bases.Add(sb.ToString().Replace("ngg", "ng"));
        }
        // "n" typed for chandrabindu (chand → চাঁদ, kandte → কাঁদতে): drop an n before a consonant.
        foreach (var b in bases.ToArray())
        {
            for (int i = 1; i + 1 < b.Length; i++)
                if (b[i] == 'n' && b[i - 1] != 'n' && b[i + 1] is not ('g' or 'n' or 'a' or 'i' or 'u' or 'e' or 'h'))
                    bases.Add(Collapse(new StringBuilder(b.Remove(i, 1))));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal) { key };
        foreach (var b in bases)
        {
            if (seen.Add(b)) yield return b;
            // Drop each non-initial "a" on its own, then all of them.
            var positions = new List<int>();
            for (int i = 1; i < b.Length; i++) if (b[i] == 'a') positions.Add(i);
            if (positions.Count > 4) positions.RemoveRange(4, positions.Count - 4);
            foreach (var p in positions)
            {
                var v = Collapse(new StringBuilder(b.Remove(p, 1)));
                if (v.Length > 0 && seen.Add(v)) yield return v;
            }
            if (positions.Count > 1)
            {
                var all = new StringBuilder(b[0].ToString());
                for (int i = 1; i < b.Length; i++) if (b[i] != 'a') all.Append(b[i]);
                var v = Collapse(all);
                if (seen.Add(v)) yield return v;
            }
        }
    }

    private static string BanglaKey(char c) => c switch
    {
        'ক' or 'খ' => "k", 'গ' or 'ঘ' => "g", 'ঙ' or 'ং' => "ng", 'চ' or 'ছ' => "c", 'জ' or 'ঝ' or 'য' => "j", 'ঞ' => "n",
        'ট' or 'ঠ' or 'ত' or 'থ' or 'ৎ' => "t", 'ড' or 'ঢ' or 'দ' or 'ধ' => "d", 'ণ' or 'ন' => "n",
        'প' or 'ফ' => "p", 'ব' or 'ভ' => "b", 'ম' => "m", 'র' or 'ড়' or 'ঢ়' => "r", 'ল' => "l",
        'শ' or 'ষ' or 'স' => "s", 'হ' => "h",
        'আ' or 'া' => "a", 'ই' or 'ঈ' or 'ি' or 'ী' or 'ঐ' or 'ৈ' => "i", 'উ' or 'ঊ' or 'ু' or 'ূ' or 'ঔ' or 'ৌ' => "u",
        'এ' or 'ে' => "e", 'ঋ' or 'ৃ' => "ri",
        _ => "" // অ, ও, ো, য়, hasant, ঁ, ঃ, digits, marks
    };

    private static string Collapse(StringBuilder sb)
    {
        var o = new StringBuilder(sb.Length);
        for (int i = 0; i < sb.Length; i++)
            if (o.Length == 0 || o[^1] != sb[i]) o.Append(sb[i]);
        return o.ToString();
    }
}
