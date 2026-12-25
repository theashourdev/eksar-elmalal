namespace EksarElmalal.Domain.Questions;

// Stored as numbers: never renumber existing members.

public enum QuestionType : byte
{
    /// <summary>مين فيكم؟ Vote for a player.</summary>
    WhoAmongYou = 1,

    /// <summary>مين يعرف التاني أكتر؟ One player answers about themselves and the others guess.</summary>
    WhoKnowsBest = 2,

    /// <summary>مواقف واختيارات. Pick one of several options.</summary>
    Scenario = 3,

    /// <summary>أه ولا لأ.</summary>
    YesNo = 4,

    /// <summary>كسر رتم. A quick dare or prompt without a vote.</summary>
    Icebreaker = 5,
}

[Flags]
public enum Vibes : byte
{
    None = 0,
    Friends = 1,
    Family = 2,
    Engaged = 4,
    All = Friends | Family | Engaged,
}

public enum Boldness : byte
{
    Light = 1,
    Bold = 2,
    VeryBold = 3,
}

public enum QuestionSource : byte
{
    Bank = 1,
    Custom = 2,
    Import = 3,
    Ai = 4,
}
