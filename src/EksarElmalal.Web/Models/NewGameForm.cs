using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;

namespace EksarElmalal.Web.Models;

public sealed class NewGameForm
{
    public string? Nickname { get; set; }
    public PlayMode Mode { get; set; } = PlayMode.MultiDevice;
    public SessionPreset Preset { get; set; } = SessionPreset.Friends;
    public Vibes[] CustomVibes { get; set; } = [];
    public Boldness Boldness { get; set; } = Boldness.Bold;
    public int QuestionCount { get; set; } = 10;
    public QuestionMix QuestionMix { get; set; } = QuestionMix.BankOnly;
    public bool RevealScenarioVoters { get; set; }
    public bool UseTimer { get; set; }

    public SessionSettings ToSettings() => new(
        Mode, Preset, Boldness, QuestionCount,
        Preset == SessionPreset.Custom ? CustomVibes.Aggregate(Vibes.None, (all, vibe) => all | vibe) : Vibes.None,
        RevealScenarioVoters,
        UseTimer && Mode == PlayMode.MultiDevice,
        QuestionMix);
}
