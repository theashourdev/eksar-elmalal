using EksarElmalal.Application.Questions;
using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Web.Models;

/// <summary>What people read when a question or a file is refused, and how to fix it.</summary>
public static class QuestionMessages
{
    public const string FileMissing = "اختار ملف JSON الأول.";
    public const string FileTooLarge = "الملف كبير. أقصى حجم 2 ميجا.";

    public static string For(QuestionError error) => error switch
    {
        QuestionError.TextMissing => "اكتب السؤال الأول.",
        QuestionError.TextTooLong => $"السؤال طويل. أقصى حد {QuestionRules.MaxTextLength} حرف.",
        QuestionError.UnknownType => "اختار نوع السؤال من الموجود.",
        QuestionError.UnknownBoldness => "اختار درجة الجرأة من الموجود.",
        QuestionError.VibesMissing => "اختار السؤال ينفع مع مين.",
        QuestionError.TooBoldForFamily => "«جريء أوي» مينفعش مع العيلة. قلّل الجرأة أو شيل العيلة.",
        QuestionError.WrongOptionCount => $"النوع ده محتاج من {QuestionRules.MinOptions} لـ {QuestionRules.MaxOptions} اختيارات.",
        QuestionError.OptionInvalid => $"الاختيارات لازم تبقى مختلفة، وكل واحد لحد {QuestionRules.MaxOptionLength} حرف.",
        QuestionError.OptionsNotAllowed => "النوع ده مالوش اختيارات.",
        QuestionError.SubjectPlaceholderMissing => $"حط {QuestionRules.ArabicSubjectPlaceholder} في السؤال مكان اسم اللاعب.",
        QuestionError.SubjectPlaceholderNotAllowed => $"{QuestionRules.ArabicSubjectPlaceholder} بتشتغل مع «مين يعرف التاني أكتر؟» بس.",
        _ => GameMessages.TryAgain,
    };

    public static string For(QuestionPackException e) => e.Error switch
    {
        QuestionPackError.UnsupportedVersion => "الملف من إصدار اللعبة دي متعرفوش.",
        QuestionPackError.InvalidQuestion => $"مفيش حاجة اتضافت. السؤال رقم {e.QuestionNumber} في الملف فيه مشكلة: {For(e.Reason!.Value)}",
        QuestionPackError.DuplicateQuestion => $"مفيش حاجة اتضافت. السؤال رقم {e.QuestionNumber} متكرر في الملف.",
        _ => "الملف ده مش حزمة أسئلة سليمة. ابدأ من المثال وعدّل عليه.",
    };
}
