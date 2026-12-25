using EksarElmalal.Domain.Questions;

namespace EksarElmalal.Domain.Sessions;

public sealed record SessionSettings(
    PlayMode Mode,
    SessionPreset Preset,
    Boldness MaxBoldness,
    int QuestionCount,
    Vibes CustomVibes = Vibes.None,
    bool RevealScenarioVoters = false,
    bool UseTimer = false,
    QuestionMix QuestionMix = QuestionMix.BankOnly)
{
    public Vibes Vibes => Preset switch
    {
        SessionPreset.Friends => Vibes.Friends,
        SessionPreset.Family => Vibes.Family,
        SessionPreset.Engaged => Vibes.Engaged,
        SessionPreset.Mix => Vibes.All,
        _ => CustomVibes,
    };

    public bool AreValid(GameLimits limits) =>
        Enum.IsDefined(Mode) && Enum.IsDefined(Preset) && Enum.IsDefined(MaxBoldness) && Enum.IsDefined(QuestionMix)
        && QuestionCount >= limits.MinQuestions && QuestionCount <= limits.MaxQuestions
        && Vibes != Vibes.None && (Vibes & ~Vibes.All) == 0
        && (Preset == SessionPreset.Custom || CustomVibes == Vibes.None)
        && !(MaxBoldness == Boldness.VeryBold && IsForFamily)
        // One countdown cannot be shared by people taking turns on a single phone.
        && !(UseTimer && Mode == PlayMode.PassAndPlay);

    // Mix is a deliberate choice of everything, so only عيلة and a custom mix that names it are restricted.
    private bool IsForFamily =>
        Preset == SessionPreset.Family || (Preset == SessionPreset.Custom && CustomVibes.HasFlag(Vibes.Family));
}
