namespace EksarElmalal.Domain.Sessions;

/// <summary>Why the game refused an action. The UI turns each value into an Egyptian Arabic message.</summary>
public enum GameError
{
    InvalidSettings,
    NotHost,
    WrongPhase,
    SessionOver,
    TooFewPlayers,
    TooManyPlayers,
    NoQuestions,
    RoomFull,
    JoinClosed,
    Kicked,
    NicknameInvalid,
    NicknameTaken,
    CannotKickSelf,
    NotInRound,
    AlreadyVoted,
    VotingClosed,
    InvalidChoice,
    DeckFull,
    QuestionAlreadyInGame,
    QuestionAlreadyOwned,
    TooManyOwnQuestions,
}

public sealed class GameRuleException(GameError error) : Exception($"The game refused the action: {error}.")
{
    public GameError Error { get; } = error;
}
