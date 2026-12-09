// Builds src/WordPredictor.Core/Data/words-bn.tsv (word <TAB> frequency).
//
// Inputs (downloaded by tools/fetch_sources_bn.ps1):
//   bn_BD.dic / bn_BD.aff   Hunspell Bangla (LibreOffice dictionaries, GPL-2.0)
//   bn_full.txt             Word frequencies from OpenSubtitles (hermitdave/FrequencyWords, CC-BY-SA-4.0)
//
// Usage: dotnet run --project tools/BanglaDictBuilder -- <sources_dir> [output_file] [max_words]
using System.Text;
using System.Text.RegularExpressions;

var src = args.Length > 0 ? args[0] : Path.Combine("tools", "sources");
var outFile = args.Length > 1 ? args[1] : Path.Combine("src", "WordPredictor.Core", "Data", "words-bn.tsv");
int maxWords = args.Length > 2 ? int.Parse(args[2]) : 400_000;

static string Clean(string w)
{
    w = w.Normalize(NormalizationForm.FormC)
         .Replace("য়", "য়").Replace("ড়", "ড়").Replace("ঢ়", "ঢ়")
         .Replace("‍", "").Replace("‌", "");
    return w;
}

static bool Valid(string w) =>
    w.Length > 0 && w.All(c => c is >= 'ঀ' and <= '৿' && c != '।' && c != '॥')
    && !w.All(c => c is >= '০' and <= '৯')
    && w[0] is not ('্' or 'া' or 'ি' or 'ী' or 'ু' or 'ূ' or 'ৃ' or 'ে' or 'ৈ' or 'ো' or 'ৌ' or 'ং' or 'ঃ' or 'ঁ');

// --- frequencies ---
var freq = new Dictionary<string, long>(StringComparer.Ordinal);
foreach (var line in File.ReadLines(Path.Combine(src, "bn_full.txt"), Encoding.UTF8))
{
    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length != 2 || !long.TryParse(parts[1], out var n)) continue;
    var w = Clean(parts[0]);
    if (!Valid(w)) continue;
    freq[w] = freq.GetValueOrDefault(w) + n;
}

// --- hunspell ---
var rules = new Dictionary<string, (bool Prefix, List<(string Strip, string Add, string Cont, Regex Cond)> Entries)>();
var aff = File.ReadAllLines(Path.Combine(src, "bn_BD.aff"), Encoding.UTF8);
for (int i = 0; i < aff.Length; i++)
{
    var p = aff[i].Trim().TrimEnd('$').Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
    if (p.Length != 4 || p[0] is not ("PFX" or "SFX") || p[2] is not ("Y" or "N") || !int.TryParse(p[3], out var count)) continue;
    bool prefix = p[0] == "PFX";
    var entries = new List<(string, string, string, Regex)>();
    for (int j = 1; j <= count && i + j < aff.Length; j++)
    {
        var e = aff[i + j].Trim().Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (e.Length < 4 || e[0] != p[0] || e[1] != p[1]) continue;
        var strip = e[2] == "0" ? "" : e[2];
        var addParts = e[3].Split('/');
        var add = addParts[0] == "0" ? "" : addParts[0];
        var cont = addParts.Length > 1 ? addParts[1] : "";
        var cond = e.Length > 4 ? e[4].TrimEnd('$') : ".";
        if (cond.Length == 0) cond = ".";
        Regex rx;
        try { rx = new Regex(prefix ? "^" + cond : cond + "$", RegexOptions.CultureInvariant); }
        catch { rx = new Regex("."); }
        entries.Add((strip, Clean(add), cont, rx));
    }
    rules[p[1]] = (prefix, entries);
    i += count;
}

static IEnumerable<string> Flags(string f) => f.EnumerateRunes().Select(r => r.ToString());

IEnumerable<(string Word, string Cont)> Apply(string word, string flag)
{
    if (!rules.TryGetValue(flag, out var rule)) yield break;
    foreach (var (strip, add, cont, cond) in rule.Entries)
    {
        if (!cond.IsMatch(word)) continue;
        if (rule.Prefix)
        {
            if (strip.Length > 0 && !word.StartsWith(strip, StringComparison.Ordinal)) continue;
            yield return (add + word[strip.Length..], cont);
        }
        else
        {
            if (strip.Length > 0 && !word.EndsWith(strip, StringComparison.Ordinal)) continue;
            yield return (word[..^strip.Length] + add, cont);
        }
    }
}

var hun = new HashSet<string>(StringComparer.Ordinal);
var stems = new HashSet<string>(StringComparer.Ordinal);
foreach (var line in File.ReadLines(Path.Combine(src, "bn_BD.dic"), Encoding.UTF8).Skip(1))
{
    var t = line.Split((char[])[' ', '\t'], 2)[0];
    if (t.Length == 0 || t.StartsWith('#') || t.StartsWith('*')) continue;
    var slash = t.IndexOf('/');
    var stem = Clean(slash >= 0 ? t[..slash] : t);
    var flags = slash >= 0 ? t[(slash + 1)..] : "";
    if (!Valid(stem)) continue;
    stems.Add(stem);
    hun.Add(stem);
    foreach (var f in Flags(flags))
    {
        foreach (var (w, cont) in Apply(stem, f))
        {
            if (Valid(w)) hun.Add(w);
            foreach (var c in Flags(cont))
                foreach (var (w2, _) in Apply(w, c))
                    if (Valid(w2)) hun.Add(w2);
        }
    }
}

// --- merge ---
var rows = new Dictionary<string, long>(StringComparer.Ordinal);
foreach (var w in hun) if (w.Length >= 2 || freq.ContainsKey(w)) rows[w] = freq.GetValueOrDefault(w);
foreach (var (w, n) in freq) if (n >= 2 || stems.Contains(w)) rows.TryAdd(w, n);

// Keep every word that has a frequency, then dictionary stems, then the shortest inflected forms.
var ordered = rows
    .OrderByDescending(r => r.Value)
    .ThenByDescending(r => stems.Contains(r.Key))
    .ThenBy(r => r.Key.Length)
    .ThenBy(r => r.Key, StringComparer.Ordinal)
    .Take(maxWords)
    .ToList();

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
using (var w = new StreamWriter(outFile, false, new UTF8Encoding(false)) { NewLine = "\n" })
    foreach (var (word, n) in ordered) w.WriteLine($"{word}\t{n}");

Console.WriteLine($"frequency words: {freq.Count:N0}  hunspell stems: {stems.Count:N0}  hunspell forms: {hun.Count:N0}  " +
                  $"merged: {rows.Count:N0}  written: {ordered.Count:N0} -> {outFile}");
