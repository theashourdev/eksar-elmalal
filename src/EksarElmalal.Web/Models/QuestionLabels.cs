using System.Text.Json;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Web.Models;

/// <summary>How questions are named and shown on the pages.</summary>
public static class QuestionLabels
{
    public static readonly (QuestionType Type, string Name, string Help)[] Types =
    [
        (QuestionType.WhoAmongYou, "مين فيكم؟", "كل واحد هيختار حد من اللاعيبة. مثلًا: مين فيكم أكتر حد بيتأخر؟"),
        (QuestionType.WhoKnowsBest, "مين يعرف التاني أكتر؟", "لاعب هيجاوب عن نفسه والباقي يخمّنوا. اكتب {الاسم} مكان اسمه: إيه الأكلة المفضلة عند {الاسم}؟"),
        (QuestionType.Scenario, "مواقف واختيارات", "موقف وكام اختيار. مثلًا: لقيت محفظة في الشارع، تعمل إيه؟"),
        (QuestionType.YesNo, "أه ولا لأ", "الإجابة أه أو لأ. مثلًا: عمرك نمت في المواصلات؟"),
        (QuestionType.Icebreaker, "كسر رتم", "تحدي أو طلب سريع من غير تصويت. مثلًا: قلّدوا بعض دقيقة."),
    ];

    public static readonly (Vibes Value, string Name)[] Vibes =
        [(Domain.Questions.Vibes.Friends, "صحاب"), (Domain.Questions.Vibes.Family, "عيلة"), (Domain.Questions.Vibes.Engaged, "مخطوبين")];

    public static readonly (Boldness Value, string Name)[] Levels =
        [(Boldness.Light, "خفيف"), (Boldness.Bold, "جريء"), (Boldness.VeryBold, "جريء أوي")];

    /// <summary>The name used in JSON, scripts and styles, such as whoAmongYou.</summary>
    public static string Key(QuestionType type) => JsonNamingPolicy.CamelCase.ConvertName(type.ToString());

    public static string NameOf(QuestionType type) => Types.First(t => t.Type == type).Name;

    /// <summary>As its writer typed it, with the Arabic placeholder.</summary>
    public static string TextOf(Question question) =>
        question.Text.Replace(QuestionRules.SubjectPlaceholder, QuestionRules.ArabicSubjectPlaceholder, StringComparison.Ordinal);
}
