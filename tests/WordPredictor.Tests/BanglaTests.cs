using WordPredictor.Core.Bangla;
using Xunit;

namespace WordPredictor.Tests;

public class BanglaTests
{
    private static readonly Lazy<BanglaEngine> Engine = new(BanglaEngine.LoadEmbedded);

    [Theory]
    [InlineData("ami", "আমি")]
    [InlineData("tumi", "তুমি")]
    [InlineData("amar", "আমার")]
    [InlineData("kemon", "কেমন")]
    [InlineData("bangla", "বাংলা")]
    [InlineData("bondhu", "বন্ধু")]
    [InlineData("shikkha", "শিক্ষা")]
    [InlineData("raShTro", "রাষ্ট্র")]
    [InlineData("prrithibI", "পৃথিবী")]
    [InlineData("hoy", "হয়")]
    [InlineData("bidyaloy", "বিদ্যালয়")]
    [InlineData("songgit", "সঙ্গিত")]
    [InlineData("Ami", "আমি")] // capitals that Avro doesn't use are read as lowercase
    [InlineData("cha^d", "চাঁদ")]
    [InlineData("k`ta", "কতা")] // backtick stops the join
    public void Transliterates_banglish(string roman, string expected) =>
        Assert.Equal(BijoyConverter.NormalizeNukta(expected), BanglaPhonetic.Transliterate(roman));

    [Theory]
    [InlineData("valobasha", "ভালোবাসা")]
    [InlineData("bhalobasa", "ভালোবাসা")]
    [InlineData("kotha", "কথা")]
    [InlineData("shikkha", "শিক্ষা")]
    [InlineData("gyan", "জ্ঞান")]
    [InlineData("bangladesh", "বাংলাদেশ")]
    public void Sound_keys_match(string roman, string bangla) =>
        Assert.Equal(BanglaPhonetic.KeyFromBangla(bangla), BanglaPhonetic.KeyFromRoman(roman));

    [Theory]
    [InlineData("ami", "আমি")]
    [InlineData("kemon", "কেমন")]
    [InlineData("tomake", "তোমাকে")]
    [InlineData("valobashi", "ভালোবাসি")]
    public void Top_suggestion_is_the_common_word(string roman, string expected) =>
        Assert.Equal(BijoyConverter.NormalizeNukta(expected), Engine.Value.Suggest(roman, 5)[0]);

    [Theory]
    [InlineData("bangladesh", "বাংলাদেশ")]
    [InlineData("shikkha", "শিক্ষা")]
    [InlineData("gyan", "জ্ঞান")]
    [InlineData("rashtro", "রাষ্ট্র")]
    [InlineData("bhalo", "ভালো")]
    // complex words: reph + য/ব, extra "a" for the inherent vowel, হ্ম/হ্ন by sound, n for ং
    [InlineData("porjonto", "পর্যন্ত")]
    [InlineData("karjo", "কার্য")]
    [InlineData("purbo", "পূর্ব")]
    [InlineData("soundorjo", "সৌন্দর্য")]
    [InlineData("mohattwo", "মহত্ত্ব")]
    [InlineData("swapno", "স্বপ্ন")]
    [InlineData("byabostha", "ব্যবস্থা")]
    [InlineData("sangskriti", "সংস্কৃতি")]
    [InlineData("brahmon", "ব্রাহ্মণ")]
    [InlineData("brammhon", "ব্রাহ্মণ")]
    [InlineData("chinho", "চিহ্ন")]
    [InlineData("chihno", "চিহ্ন")]
    [InlineData("sankhya", "সংখ্যা")]
    [InlineData("swasthyo", "স্বাস্থ্য")]
    [InlineData("ujjol", "উজ্জ্বল")]
    public void Suggestions_include_the_word(string roman, string expected) =>
        Assert.Contains(BijoyConverter.NormalizeNukta(expected), Engine.Value.Suggest(roman, 9));

    // A mistyped, missing or extra letter still finds the word.
    [Theory]
    [InlineData("bhaloo", "ভালো")]
    [InlineData("bnagla", "বাংলা")]
    [InlineData("bangldesh", "বাংলাদেশ")]
    [InlineData("tomak", "তোমাকে")]
    [InlineData("valobasi", "ভালোবাসি")]
    [InlineData("shundr", "সুন্দর")]
    [InlineData("porjonot", "পর্যন্ত")]
    [InlineData("prottasha", "প্রত্যাশা")]
    [InlineData("prtasa", "প্রত্যাশা")]
    [InlineData("protasa", "প্রত্যাশা")]
    [InlineData("pottasa", "প্রত্যাশা")]
    [InlineData("protasha", "প্রত্যাশা")]
    [InlineData("chad", "চাঁদ")]
    [InlineData("cad", "চাঁদ")]
    [InlineData("chand", "চাঁদ")]
    public void Misspelt_banglish_still_finds_the_word(string roman, string expected) =>
        Assert.Contains(BijoyConverter.NormalizeNukta(expected), Engine.Value.Suggest(roman, 9));

    [Fact]
    public void Literal_spelling_is_always_offered()
    {
        var list = Engine.Value.Suggest("xyzqoplu", 5);
        Assert.Contains(BanglaPhonetic.Transliterate("xyzqoplu"), list);
    }

    [Fact]
    public void Dictionary_is_large() => Assert.True(Engine.Value.WordCount > 300_000);

    [Theory]
    [InlineData("আমি", "Avwg")]
    [InlineData("কে", "†K")]
    [InlineData("আছে", "Av‡Q")]
    [InlineData("কোন", "†Kvb")]
    [InlineData("বাংলা", "evsjv")]
    [InlineData("কর্মী", "Kg©x")]
    [InlineData("ধর্মের", "a‡g©i")]
    [InlineData("প্রিয়", "wcÖq")]
    [InlineData("ক্ষমা", "¶gv")]
    [InlineData("বন্ধু", "eÜy")]
    [InlineData("তৈরি", "ˆZwi")]
    [InlineData("শিক্ষা", "wk¶v")]
    [InlineData("স্কুল", "¯‹yj")]
    [InlineData("আমি ভালো আছি।", "Avwg fv‡jv AvwQ|")]
    [InlineData("জ্যোৎস্না", "†R¨vrøv")] // ৎ + স্ন, not ৎস + ন
    [InlineData("উৎসব", "Drme")]
    [InlineData("মন্ত্রী", "gš¿x")]
    [InlineData("স্বাস্থ্য", "¯^v¯’¨")]
    public void Converts_to_bijoy(string unicode, string bijoy) =>
        Assert.Equal(bijoy, BijoyConverter.Convert(BijoyConverter.NormalizeNukta(unicode)));
}
