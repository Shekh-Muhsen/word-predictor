using WordPredictor.Core;
using Xunit;

namespace WordPredictor.Tests;

public class WordEngineTests
{
    private static readonly WordEngine Real = WordEngine.LoadEmbedded();

    private static WordEngine Small() => new(
    [
        ("the", 1000, 'B'), ("there", 500, 'B'), ("their", 400, 'B'), ("theory", 50, 'B'),
        ("colour", 30, 'G'), ("color", 80, 'U'), ("colourful", 5, 'G'), ("colorful", 9, 'U'),
        ("London", 60, 'B'), ("NASA", 40, 'B'), ("don't", 300, 'B'),
    ]);

    [Fact]
    public void RanksByFrequency_AndSkipsTheExactWord()
    {
        var e = Small();
        Assert.Equal(["there", "their", "theory"], e.Suggest("the", 5));
    }

    [Fact]
    public void UsMode_HidesBritishSpellings_AndUkModeHidesAmerican()
    {
        var e = Small();
        e.Region = DictionaryRegion.US;
        Assert.Equal(["color", "colorful"], e.Suggest("col", 5));
        e.Region = DictionaryRegion.UK;
        Assert.Equal(["colour", "colourful"], e.Suggest("col", 5));
        e.Region = DictionaryRegion.Both;
        Assert.Equal(4, e.Suggest("col", 5).Count);
    }

    [Theory]
    [InlineData("the", "there", "there")]
    [InlineData("The", "there", "There")]
    [InlineData("THE", "there", "THERE")]
    [InlineData("lon", "London", "London")]
    [InlineData("na", "NASA", "NASA")]
    public void ApplyCase_FollowsWhatWasTyped(string typed, string word, string expected) =>
        Assert.Equal(expected, WordEngine.ApplyCase(typed, word));

    [Fact]
    public void Complete_TypesOnlyTheMissingLetters()
    {
        Assert.Equal(new Completion(0, "re", "there"), WordEngine.Complete("the", "there"));
        Assert.Equal(new Completion(0, "RE", "THERE"), WordEngine.Complete("THE", "THERE"));
    }

    [Fact]
    public void Complete_RetypesTheWordWhenCaseMustChange()
    {
        Assert.Equal(new Completion(3, "London", "London"), WordEngine.Complete("lon", "London"));
    }

    [Fact]
    public void Apostrophes_IncludingCurlyOnes_Match()
    {
        var e = Small();
        Assert.Contains("don't", e.Suggest("don", 5));
        Assert.Contains("don't", e.Suggest("don’", 5));
    }

    [Fact]
    public void UsedWords_MoveUp()
    {
        var e = Small();
        for (int i = 0; i < 6; i++) e.RecordWord("theory", learnNewWords: false);
        Assert.Equal("theory", e.Suggest("the", 3)[0]);
    }

    [Fact]
    public void NewWords_AreOnlyLearnedWhenAllowed_AndAfterThreeUses()
    {
        var e = Small();
        for (int i = 0; i < 5; i++) e.RecordWord("thingamajig", learnNewWords: false);
        Assert.DoesNotContain("thingamajig", e.Suggest("thing", 5));
        e.RecordWord("thingamajig", true);
        e.RecordWord("thingamajig", true);
        Assert.DoesNotContain("thingamajig", e.Suggest("thing", 5));
        e.RecordWord("thingamajig", true);
        Assert.Contains("thingamajig", e.Suggest("thing", 5));
    }

    [Fact]
    public void CustomWords_AreSuggestedFirst()
    {
        var e = Small();
        e.SetCustomWords(["Thetaflow"]);
        Assert.Equal("Thetaflow", e.Suggest("the", 3)[0]);
    }

    [Fact]
    public void EmbeddedDictionary_Loads_WithBothSpellings()
    {
        Assert.True(Real.WordCount > 80_000);
        Real.Region = DictionaryRegion.UK;
        var uk = Real.Suggest("colo", 9);
        Real.Region = DictionaryRegion.US;
        var us = Real.Suggest("colo", 9);
        Assert.Contains("colour", uk);
        Assert.DoesNotContain("color", uk);
        Assert.Contains("color", us);
        Assert.DoesNotContain("colour", us);
    }

    [Fact]
    public void EmbeddedDictionary_CommonWordsComeFirst()
    {
        Real.Region = DictionaryRegion.US;
        Assert.Equal("because", Real.Suggest("beca", 1)[0]);
        Assert.Equal("people", Real.Suggest("peo", 1)[0]);
    }

    [Theory]
    [InlineData("helo", "hello")]
    [InlineData("thier", "their")]
    [InlineData("recieve", "receive")]
    [InlineData("becuase", "because")]
    [InlineData("goverment", "government")]
    [InlineData("hte", "the")]
    public void Misspelt_words_still_get_suggestions(string typed, string expected)
    {
        Real.Region = DictionaryRegion.US;
        Assert.Contains(expected, Real.Suggest(typed, 5));
    }

    [Fact]
    public void Misspelt_suggestion_replaces_the_typed_letters()
    {
        var c = WordEngine.Complete("thier", "their");
        Assert.Equal(new Completion(5, "their", "their"), c);
    }
}
