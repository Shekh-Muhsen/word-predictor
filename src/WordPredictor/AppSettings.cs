using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WordPredictor.Core;

namespace WordPredictor;

public enum AcceptKey { Tab, Enter, Insert }
public enum PopupLayout { Vertical, Horizontal }
public enum PopupPosition { Above, Below }
public enum ThemeMode { System, Light, Dark }
public enum TypingMode { English, Bangla }
public enum BanglaEncoding { Unicode, SutonnyMJ }
public enum LanguageHotkey { CtrlAltB, F12, CtrlAltSpace, None }
public enum EncodingHotkey { CtrlAltU, CtrlAltS, None }

public sealed class AppSettings
{
    public bool Enabled { get; set; } = true;
    public DictionaryRegion Region { get; set; } = DefaultRegion();
    public int MaxSuggestions { get; set; } = 5;
    public int MinLetters { get; set; } = 2;
    public AcceptKey AcceptKey { get; set; } = AcceptKey.Tab;
    public bool CtrlNumberSelect { get; set; } = true;
    public bool AddSpaceAfterWord { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    public bool StartMinimized { get; set; } = true;
    // Tell the user when a new version is out on GitHub (the app's only network request).
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }
    public string? SkippedVersion { get; set; }

    public PopupLayout Layout { get; set; } = PopupLayout.Horizontal;
    public PopupPosition Position { get; set; } = PopupPosition.Above;
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public float FontSize { get; set; } = 10f;
    public int OpacityPercent { get; set; } = 100;
    public bool ShowKeyHints { get; set; } = true;

    public bool LearnUsage { get; set; } = true;
    public bool LearnNewWords { get; set; } = false;
    public bool UseUIAutomation { get; set; } = true;
    public bool HideInPasswordFields { get; set; } = true;
    public List<string> ExcludedApps { get; set; } =
        ["KeePass", "KeePassXC", "1Password", "Bitwarden", "mstsc", "vmconnect"];
    public List<string> CustomWords { get; set; } = [];

    // Bangla phonetic typing: Banglish in, Bangla (Unicode or SutonnyMJ/Bijoy ANSI) out.
    public TypingMode TypingMode { get; set; } = TypingMode.English;
    public BanglaEncoding BanglaOutput { get; set; } = BanglaEncoding.Unicode;
    public LanguageHotkey LanguageHotkey { get; set; } = LanguageHotkey.CtrlAltB;
    public EncodingHotkey EncodingHotkey { get; set; } = EncodingHotkey.CtrlAltU;
    public bool BanglaDigits { get; set; } = true;
    public bool DotTypesDari { get; set; } = true;
    public List<string> CustomBanglaWords { get; set; } = [];
    // In Microsoft Word, switch the font at the cursor to these when typing Bangla.
    public bool SetWordFont { get; set; } = true;
    public string BanglaUnicodeFont { get; set; } = DefaultUnicodeFont();
    public string BanglaAnsiFont { get; set; } = "SutonnyMJ";

    public static readonly string[] UnicodeFontChoices = ["SutonnyOMJ", "Kalpurush", "SolaimanLipi", "Siyam Rupali", "Nikosh", "Noto Serif Bengali", "Noto Sans Bengali", "Hind Siliguri", "Tiro Bangla", "Anek Bangla", "Nirmala UI", "Vrinda"];
    public static readonly string[] AnsiFontChoices = ["SutonnyMJ"];

    private static string DefaultUnicodeFont() => UnicodeFontChoices.FirstOrDefault(IsFontInstalled) ?? "Nirmala UI";

    public static bool IsFontInstalled(string name)
    {
        try
        {
            using var fonts = new System.Drawing.Text.InstalledFontCollection();
            return fonts.Families.Any(f => f.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    /// <summary>The font to use in Word for the current output: the chosen one if installed, else the first installed choice.</summary>
    public string? WordFontFor(BanglaEncoding output)
    {
        bool ansi = output == BanglaEncoding.SutonnyMJ;
        var chosen = (ansi ? BanglaAnsiFont : BanglaUnicodeFont)?.Trim();
        if (!string.IsNullOrEmpty(chosen) && IsFontInstalled(chosen)) return chosen;
        return (ansi ? AnsiFontChoices : UnicodeFontChoices).FirstOrDefault(IsFontInstalled);
    }

    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WordPredictor");
    private static string FilePath => Path.Combine(DataFolder, "settings.json");

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static bool Exists => File.Exists(FilePath);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, Json), Json)!;

    private static DictionaryRegion DefaultRegion()
    {
        var name = CultureInfo.CurrentCulture.Name;
        return name is "en-US" or "en-PH" or "es-US" ? DictionaryRegion.US
             : name.StartsWith("en-") ? DictionaryRegion.UK
             : DictionaryRegion.US;
    }
}

/// <summary>Word counts the app learns (only words, never the text around them).</summary>
public sealed class LearnedData
{
    public Dictionary<string, int> Usage { get; set; } = [];
    public Dictionary<string, int> NewWords { get; set; } = [];
    public Dictionary<string, int> BanglaUsage { get; set; } = [];

    private static string FilePath => Path.Combine(AppSettings.DataFolder, "learned.json");

    public static LearnedData Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<LearnedData>(File.ReadAllText(FilePath)) ?? new LearnedData();
        }
        catch { }
        return new LearnedData();
    }

    public void Save()
    {
        Directory.CreateDirectory(AppSettings.DataFolder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }

    public static void Delete()
    {
        try { File.Delete(FilePath); } catch { }
    }
}
