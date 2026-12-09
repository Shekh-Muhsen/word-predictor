using System.Text;

namespace WordPredictor.Core.Bangla;

/// <summary>
/// Converts Unicode Bangla to Bijoy ANSI text, the encoding the SutonnyMJ family of fonts
/// (Bijoy's default fonts) displays. Pre-base vowel signs and reph are moved to where Bijoy
/// expects them, then the longest matching conjunct or letter is replaced with its glyph code.
/// Mapping table adapted from nanopkg/laravel-bangla-text-converter (MIT) and
/// woliul/bangla-converter (Apache-2.0); see THIRD-PARTY-NOTICES.md.
/// </summary>
public static class BijoyConverter
{
    private const char Hasant = '্';
    private const char Zwnj = '‌';
    private const string SoftHyphen = "­";

    /// <summary>Conjuncts with a dedicated Bijoy glyph (or glyph sequence).</summary>
    internal static readonly (string Unicode, string Bijoy)[] Conjuncts =
    [
        ("ন্ত্র্য", "š—¨©"), ("ক্ষ্ম্য", "²¨"),
        ("স্প্র", "¯cÖ"), ("স্থ্য", "¯’¨"), ("স্ত্র", "¯¿"), ("স্ত্য", "¯—¨"), ("স্ত্ব", "¯—¡"),
        ("স্ট্র", "÷ª"), ("স্ক্র", "¯Œ"), ("ষ্প্র", "®cÖ"), ("ষ্ঠ্য", "ô¨"), ("ষ্ট্র", "óª"),
        ("ষ্ট্য", "ó¨"), ("ষ্ক্র", "®Œ"), ("ল্ক্য", "é¨"),
        ("ম্ভ্র", "¤£"), ("ম্ব্র", "¤^ª"), ("ম্প্র", "¤cÖ"), ("প্র্য", "c¨©"),
        ("ন্ধ্র", "Üª"), ("ন্ধ্য", "Ü¨"), ("ন্দ্র", "›`ª"), ("ন্দ্য", "›`¨"), ("ন্দ্ব", "›Ø"),
        ("ন্থ্র", "š’ª"), ("ন্ত্র", "š¿"), ("ন্ত্য", "š—¨"), ("ন্ত্ব", "š—¡"), ("ন্ড্র", "Ûª"), ("ন্ট্র", "›Uª"),
        ("দ্র্য", "`¨©"), ("দ্ভ্র", "™£"), ("দ্দ্ব", "Ï¡"),
        ("ত্র্য", "Z¨©"), ("ত্ম্য", "Í¨"), ("ত্ত্র", "Ë«"), ("ত্ত্য", "Ë¨"), ("ত্ত্ব", "Ë¡"),
        ("ণ্ড্র", "Êª"), ("ণ্ড্য", "Ê¨"), ("ণ্ঠ্য", "É¨"), ("জ্জ্ব", "¾¡"),
        ("চ্ছ্র", "”Qª"), ("চ্ছ্ব", "”Q¡"), ("ঙ্ঘ্র", "•Nª"), ("ঙ্ঘ্য", "•N¨"), ("ঙ্গ্য", "½¨"),
        ("ঙ্ক্ষ", "•¶"), ("ঙ্ক্য", "¼¨"), ("গ্র্য", "M¨©"), ("গ্ন্য", "Mœ¨"), ("গ্ধ্র", "»ª"), ("গ্ধ্য", "»¨"),
        ("ক্ষ্য", "¶¨"), ("ক্ষ্ম", "²"), ("ক্ষ্ব", "¶¡"), ("ক্ষ্ণ", "¶è"), ("ক্ত্র", "³«"), ("ক্ট্র", "±ª"),
        ("হ্ল", "n" + SoftHyphen), ("হ্র", "nª"), ("হ্য", "n¨"), ("হ্ম", "þ"), ("হ্ব", "nŸ"), ("হ্ন", "ý"), ("হ্ণ", "nœ"),
        ("স্ল", "¯¬"), ("স্র", "mª"), ("স্য", "m¨"), ("স্ম", "¯§"), ("স্ব", "¯^"), ("স্ফ", "ù"), ("স্প", "¯c"),
        ("স্ন", "ø"), ("স্থ", "¯’"), ("স্ত", "¯Í"), ("স্ট", "÷"), ("স্খ", "ö"), ("স্ক", "¯‹"),
        ("ষ্য", "l¨"), ("ষ্ম", "®§"), ("ষ্ব", "®^"), ("ষ্ফ", "õ"), ("ষ্প", "®c"), ("ষ্ণ", "ò"), ("ষ্ঠ", "ô"), ("ষ্ট", "ó"), ("ষ্ক", "®‹"),
        ("শ্ল", "k" + SoftHyphen), ("শ্র", "kª"), ("শ্য", "k¨"), ("শ্ম", "k¥"), ("শ্ব", "k¦"), ("শ্ন", "kœ"), ("শ্ছ", "ñ"), ("শ্চ", "ð"),
        ("ল্ল", "j" + SoftHyphen), ("ল্য", "j¨"), ("ল্ম", "j¥"), ("ল্ব", "j¡"), ("ল্প", "í"), ("ল্ড", "ì"), ("ল্ট", "ë"), ("ল্গ", "ê"), ("ল্ক", "é"), ("ল্ফ", "î"),
        ("য্য", "h¨"),
        ("ম্ল", "¤¬"), ("ম্র", "gª"), ("ম্য", "g¨"), ("ম্ম", "¤§"), ("ম্ভ", "¤¢"), ("ম্ব", "¤^"), ("ম্ফ", "ç"), ("ম্প", "¤c"), ("ম্ন", "æ"),
        ("ভ্র", "å"), ("ভ্য", "f¨"), ("ভ্ব", "f¡"),
        ("ব্ল", "e" + SoftHyphen), ("ব্র", "eª"), ("ব্য", "e¨"), ("ব্ব", "eŸ"), ("ব্ধ", "ä"), ("ব্দ", "ã"), ("ব্জ", "â"),
        ("ফ্ল", "d¬"), ("ফ্র", "d«"),
        ("প্স", "á"), ("প্ল", "c" + SoftHyphen), ("প্র", "cÖ"), ("প্য", "c¨"), ("প্প", "à"), ("প্ন", "cœ"), ("প্ত", "ß"), ("প্ট", "Þ"),
        ("ন্য", "b¨"), ("ন্ম", "b¥"), ("ন্ব", "š^"), ("ন্ন", "bœ"), ("ন্ধ", "Ü"), ("ন্দ", "›`"), ("ন্থ", "š’"),
        ("ন্তু", "š‘"), ("ন্ত", "šÍ"), ("ন্ড", "Û"), ("ন্ঠ", "Ú"), ("ন্ট", "›U"),
        ("ধ্র", "aª"), ("ধ্য", "a¨"), ("ধ্ম", "a¥"), ("ধ্ব", "aŸ"), ("ধ্ন", "aœ"),
        ("দ্রু", "`ª“"), ("দ্র", "`ª"), ("দ্য", "`¨"), ("দ্ম", "Ù"), ("দ্ভ", "™¢"), ("দ্ব", "Ø"), ("দ্ধ", "×"), ("দ্দ", "Ï"), ("দ্ঘ", "™N"), ("দ্গ", "˜M"),
        ("থ্র", "_ª"), ("থ্য", "_¨"), ("থ্ব", "_¡"),
        ("ত্র", "Î"), ("ত্য", "Z¨"), ("ত্ম", "Z¥"), ("ত্ব", "Z¡"), ("ত্ন", "Zœ"), ("ত্থ", "Ì"), ("ত্ত", "Ë"),
        ("ণ্য", "Y¨"), ("ণ্ম", "Y¥"), ("ণ্ব", "Y¡"), ("ণ্ণ", "Yè"), ("ণ্ঢ", "YX"), ("ণ্ড", "Ð"), ("ণ্ঠ", "É"), ("ণ্ট", "È"),
        ("ঢ্র", "Xª"), ("ঢ্য", "X¨"), ("ড্র", "Wª"), ("ড্য", "W¨"), ("ড্ব", "W¡"), ("ড্ড", "Ç"),
        ("ট্র", "Uª"), ("ট্য", "U¨"), ("ট্ম", "U¥"), ("ট্ব", "U¡"), ("ট্ট", "Æ"),
        ("ঞ্ঝ", "Å"), ("ঞ্জ", "Ä"), ("ঞ্ছ", "Ã"), ("ঞ্চ", "Â"),
        ("জ্র", "Rª"), ("জ্য", "R¨"), ("জ্ব", "R¡"), ("জ্ঞ", "Á"), ("জ্ঝ", "À"), ("জ্জ", "¾"),
        ("চ্য", "P¨"), ("চ্ব", "”¡"), ("চ্ঞ", "”T"), ("চ্ছ", "”Q"), ("চ্চ", "”P"),
        ("ঙ্ম", "•g"), ("ঙ্ঘ", "•N"), ("ঙ্গ", "½"), ("ঙ্খ", "•L"), ("ঙ্ক", "¼"),
        ("ঘ্র", "Nª"), ("ঘ্য", "N¨"), ("ঘ্ন", "Nœ"),
        ("গ্ল", "M" + SoftHyphen), ("গ্রু", "Mªy"), ("গ্র", "MÖ"), ("গ্য", "M¨"), ("গ্ম", "M¥"), ("গ্ব", "M¦"), ("গ্ন", "Mœ"), ("গ্ধ", "»"),
        ("খ্র", "Lª"), ("খ্য", "L¨"),
        ("ক্স", "·"), ("ক্ষ", "¶"), ("ক্ল", "K¬"), ("ক্র", "µ"), ("ক্য", "K¨"), ("ক্ম", "´"), ("ক্ব", "K¡"), ("ক্ত", "³"), ("ক্ট", "±"), ("ক্ক", "°"),
    ];

    /// <summary>Letters, signs, digits and letter + vowel-sign pairs with their own glyph.</summary>
    private static readonly (string Unicode, string Bijoy)[] Singles =
    [
        ("গু", "¸"), ("শু", "ï"), ("হু", "û"), ("হৃ", "ü"), ("রু", "i“"), ("রূ", "iƒ"), ("ৎস", "rm"), ("ৎল", "rj"),
        ("অ", "A"), ("আ", "Av"), ("ই", "B"), ("ঈ", "C"), ("উ", "D"), ("ঊ", "E"), ("ঋ", "F"), ("এ", "G"), ("ঐ", "H"), ("ও", "I"), ("ঔ", "J"),
        ("ক", "K"), ("খ", "L"), ("গ", "M"), ("ঘ", "N"), ("ঙ", "O"), ("চ", "P"), ("ছ", "Q"), ("জ", "R"), ("ঝ", "S"), ("ঞ", "T"),
        ("ট", "U"), ("ঠ", "V"), ("ড", "W"), ("ঢ", "X"), ("ণ", "Y"), ("ত", "Z"), ("থ", "_"), ("দ", "`"), ("ধ", "a"), ("ন", "b"),
        ("প", "c"), ("ফ", "d"), ("ব", "e"), ("ভ", "f"), ("ম", "g"), ("য", "h"), ("র", "i"), ("ল", "j"), ("শ", "k"), ("ষ", "l"),
        ("স", "m"), ("হ", "n"), ("ড়", "o"), ("ঢ়", "p"), ("য়", "q"), ("ৎ", "r"), ("ং", "s"), ("ঃ", "t"), ("ঁ", "u"),
        ("া", "v"), ("ি", "w"), ("ী", "x"), ("ু", "y"), ("ূ", "‚"), ("ৃ", "…"), ("ে", "‡"), ("ৈ", "‰"), ("ৗ", "Š"),
        ("র্", "©"), ("্র", "ª"), ("্য", "¨"), ("্", "&"),
        ("০", "0"), ("১", "1"), ("২", "2"), ("৩", "3"), ("৪", "4"), ("৫", "5"), ("৬", "6"), ("৭", "7"), ("৮", "8"), ("৯", "9"),
        ("।", "|"), ("৳", "$"), ("‘", "Ô"), ("’", "Õ"), ("“", "Ò"), ("”", "Ó"), ("—", "-"), ("–", "-"),
    ];

    private static readonly Dictionary<string, string> Map = BuildMap();
    private static readonly int MaxKey = Map.Keys.Max(k => k.Length);

    private static Dictionary<string, string> BuildMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        // Reph is moved behind its consonant cluster before mapping, so "র্X" never needs a key of its own.
        foreach (var (u, b) in Conjuncts) map.TryAdd(NormalizeNukta(u), b);
        foreach (var (u, b) in Singles) map.TryAdd(NormalizeNukta(u), b);
        return map;
    }

    public static bool IsConsonant(char c) => c is >= 'ক' and <= 'ন' or >= 'প' and <= 'র' or 'ল' or >= 'শ' and <= 'হ' or 'ড়' or 'ঢ়' or 'য়' or 'ৎ'; // ড় ঢ় য়
    private static bool IsPreKar(char c) => c is 'ি' or 'ে' or 'ৈ';

    public static string Convert(string unicode)
    {
        if (string.IsNullOrEmpty(unicode)) return unicode;
        var s = Normalize(unicode);
        s = Rearrange(s);

        var sb = new StringBuilder(s.Length * 2);
        int i = 0;
        while (i < s.Length)
        {
            bool matched = false;
            for (int len = Math.Min(MaxKey, s.Length - i); len > 0; len--)
            {
                // ৎস / ৎল must not take a consonant that starts a conjunct: জ্যোৎস্না needs স্ন.
                if (len == 2 && s[i] == 'ৎ' && i + 2 < s.Length && s[i + 2] == Hasant) continue;
                if (Map.TryGetValue(s.Substring(i, len), out var b))
                {
                    sb.Append(b);
                    i += len;
                    matched = true;
                    break;
                }
            }
            if (!matched)
            {
                if (s[i] != Zwnj && s[i] != '‍') sb.Append(s[i]);
                i++;
            }
        }

        // The e-kar and oi-kar have a wider form at the start of a word.
        for (int k = 0; k < sb.Length; k++)
        {
            bool wordStart = k == 0 || char.IsWhiteSpace(sb[k - 1]);
            if (!wordStart) continue;
            if (sb[k] == '‡') sb[k] = '†';
            else if (sb[k] == '‰') sb[k] = 'ˆ';
        }
        return sb.ToString();
    }

    /// <summary>Uses the single-code-point forms of ড় ঢ় য়.</summary>
    public static string NormalizeNukta(string s) => s
        .Replace("য়", "য়").Replace("ড়", "ড়").Replace("ঢ়", "ঢ়");

    // o-kar and au-kar are written as e-kar + aa (or au length mark) in Bijoy.
    private static string Normalize(string s) => NormalizeNukta(s)
        .Replace("ো", "ো").Replace("ৌ", "ৌ");

    /// <summary>Moves pre-base vowel signs in front of their consonant cluster and reph behind it.</summary>
    private static string Rearrange(string input)
    {
        var s = new StringBuilder(input);
        int barrier = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (IsPreKar(s[i]))
            {
                int start = i;
                // Walk back over consonant (+ hasant + consonant)* but never past an earlier move.
                if (start - 1 >= barrier && start - 1 >= 0 && IsConsonant(s[start - 1]))
                {
                    start--;
                    while (start - 2 >= barrier && s[start - 1] == Hasant && IsConsonant(s[start - 2]))
                        start -= 2;
                }
                if (start < i)
                {
                    char kar = s[i];
                    s.Remove(i, 1);
                    s.Insert(start, kar);
                }
                barrier = i + 1;
                continue;
            }

            // Reph: র + hasant (not itself part of a conjunct) followed by a consonant.
            if (s[i] == 'র' && i + 2 < s.Length && s[i + 1] == Hasant && IsConsonant(s[i + 2])
                && (i == 0 || s[i - 1] != Hasant))
            {
                int end = i + 3; // past the first consonant of the cluster
                while (end + 1 < s.Length && s[end] == Hasant && IsConsonant(s[end + 1])) end += 2;
                string kar = end < s.Length && IsPreKar(s[end]) ? s[end].ToString() : "";
                string cluster = s.ToString(i + 2, end - (i + 2));
                int removeLen = end - i + kar.Length;
                s.Remove(i, removeLen);
                s.Insert(i, kar + cluster + "র্");
                i += removeLen - 1;
                barrier = i + 1;
            }
        }
        return s.ToString();
    }
}
