using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Web.Models;

/// <summary>What players read when the game refuses something: what happened and what to do about it.</summary>
public static class GameMessages
{
    public const string RoomNotFound = "الأوضة دي مش موجودة أو خلصت. ابدأ لعبة جديدة.";
    public const string SlowDown = "على مهلك شوية. استنى ثانية وجرّب تاني.";
    public const string TryAgain = "حصلت حاجة في نفس اللحظة. جرّب تاني.";

    public static string For(GameError error, GameLimits limits) => error switch
    {
        GameError.InvalidSettings => "الاختيارات دي مش راكبة على بعض. راجعها وجرّب تاني.",
        GameError.NotHost => "صاحب الأوضة بس اللي يقدر يعمل كده.",
        GameError.WrongPhase => "الجولة اتحركت. دي آخر حالة ليها.",
        GameError.SessionOver => "اللعبة خلصت.",
        GameError.TooFewPlayers => $"لازم {limits.MinPlayers} على الأقل عشان تبدأوا.",
        GameError.TooManyPlayers or GameError.RoomFull => $"الأوضة كاملة. أقصى عدد {limits.MaxPlayers}.",
        GameError.NoQuestions => "مفيش أسئلة مناسبة للاختيارات دي. غيّر الجو أو الجرأة.",
        GameError.JoinClosed => "دي آخر جولة. استنى اللعبة الجاية.",
        GameError.Kicked => "صاحب الأوضة شالك من اللعبة دي.",
        GameError.NicknameInvalid => $"اكتب اسم من حرف لـ {Nickname.MaxLength} حرف.",
        GameError.NicknameTaken => "فيه حد بالاسم ده. زوّد حرف أو لقب.",
        GameError.CannotKickSelf => "مينفعش تشيل نفسك.",
        GameError.NotInRound => "اللاعب ده هيدخل من الجولة الجاية.",
        GameError.AlreadyVoted => "الصوت ده متسجل خلاص.",
        GameError.VotingClosed => "وقت التصويت خلص.",
        GameError.InvalidChoice => "اختار حاجة من الموجود.",
        GameError.DeckFull => "اللعبة دي اتضاف لها كفاية أسئلة.",
        GameError.QuestionAlreadyInGame => "السؤال ده موجود في اللعبة دي.",
        GameError.QuestionAlreadyOwned => "السؤال ده موجود في أسئلتك.",
        GameError.TooManyOwnQuestions => $"أقصى عدد لأسئلتك {limits.MaxOwnQuestions}. امسح حاجة من «أسئلتي» الأول.",
        _ => TryAgain,
    };
}
