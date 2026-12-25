using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Tests;

public class QuestionTests
{
    [Theory]
    [InlineData("مين فيكم أكتر حد بيتأخر؟", "مين فيكم اكتر حد بيتاخر")]
    [InlineData("عُمرك كَذَبت؟", "عمرك كدبت", false)]
    [InlineData("عُمـــرك نِمت؟!", "عمرك نمت")]
    [InlineData("مكتبة  على   الشط", "مكتبه علي الشط")]
    [InlineData("عد لحد ٢٠", "عد لحد 20")]
    [InlineData("ok YES", "OK yes")]
    public void Spelling_variants_count_as_the_same_text(string a, string b, bool same = true) =>
        Assert.Equal(same, ArabicText.Normalize(a) == ArabicText.Normalize(b));

    [Fact]
    public void Valid_questions_pass()
    {
        Assert.Empty(QuestionRules.Validate(QuestionType.YesNo, "عمرك نمت في المواصلات؟", Vibes.All, Boldness.Bold, []));
        Assert.Empty(QuestionRules.Validate(QuestionType.Scenario, "تختار إيه؟", Vibes.Friends, Boldness.VeryBold, ["أ", "ب"]));
        Assert.Empty(QuestionRules.Validate(QuestionType.WhoKnowsBest, "أكلة {player}؟", Vibes.Family, Boldness.Light, ["أ", "ب"]));
    }

    [Theory]
    [InlineData(QuestionType.YesNo, " ", Vibes.All, Boldness.Light, 0, QuestionError.TextMissing)]
    [InlineData(QuestionType.YesNo, "؟؟!!", Vibes.All, Boldness.Light, 0, QuestionError.TextMissing)]
    [InlineData(QuestionType.YesNo, "س", Vibes.None, Boldness.Light, 0, QuestionError.VibesMissing)]
    [InlineData(QuestionType.YesNo, "س", (Vibes)8, Boldness.Light, 0, QuestionError.VibesMissing)]
    [InlineData(QuestionType.YesNo, "س", Vibes.All, Boldness.VeryBold, 0, QuestionError.TooBoldForFamily)]
    [InlineData(QuestionType.YesNo, "س", Vibes.All, (Boldness)9, 0, QuestionError.UnknownBoldness)]
    [InlineData(QuestionType.YesNo, "س", Vibes.All, Boldness.Light, 2, QuestionError.OptionsNotAllowed)]
    [InlineData(QuestionType.YesNo, "س {player}", Vibes.All, Boldness.Light, 0, QuestionError.SubjectPlaceholderNotAllowed)]
    [InlineData(QuestionType.WhoKnowsBest, "س", Vibes.All, Boldness.Light, 2, QuestionError.SubjectPlaceholderMissing)]
    [InlineData(QuestionType.Scenario, "س", Vibes.All, Boldness.Light, 1, QuestionError.WrongOptionCount)]
    [InlineData(QuestionType.Scenario, "س", Vibes.All, Boldness.Light, 5, QuestionError.WrongOptionCount)]
    [InlineData((QuestionType)99, "س", Vibes.All, Boldness.Light, 0, QuestionError.UnknownType)]
    public void Invalid_questions_report_why(
        QuestionType type, string text, Vibes vibes, Boldness boldness, int optionCount, QuestionError expected)
    {
        var options = Enumerable.Range(1, optionCount).Select(i => $"اختيار {i}").ToList();
        Assert.Equal([expected], QuestionRules.Validate(type, text, vibes, boldness, options));
    }

    [Fact]
    public void Repeated_options_are_rejected() =>
        Assert.Equal([QuestionError.OptionInvalid],
            QuestionRules.Validate(QuestionType.Scenario, "س", Vibes.All, Boldness.Light, ["أ", "أ"]));
}
