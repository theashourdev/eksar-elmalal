using EksarElmalal.Domain.Questions;
using EksarElmalal.Domain.Sessions;
using static EksarElmalal.Domain.Tests.TestGame;

namespace EksarElmalal.Domain.Tests;

public class LobbyTests
{
    [Fact]
    public void Starting_needs_the_minimum_number_of_players()
    {
        var game = new TestGame(players: 1);
        Refused(GameError.TooFewPlayers, () => game.Start(QuestionType.YesNo));
        Assert.Equal(SessionStatus.Lobby, game.Session.Status);
        Assert.Empty(game.Session.Rounds);
    }

    [Fact]
    public void The_room_stops_at_the_maximum_number_of_players()
    {
        var game = new TestGame(players: 10);
        Refused(GameError.RoomFull, () => game.Join(11));
        game.Session.Leave(game[4], game.Now);
        game.Join(11);
    }

    [Fact]
    public void Lowering_the_configured_maximum_blocks_a_start_that_exceeds_it()
    {
        var game = new TestGame(players: 5);
        Refused(GameError.TooManyPlayers, () => game.Session.Start(
            game.Host, [Question(QuestionType.YesNo)], Limits with { MaxPlayers = 4 }, game.Now));
    }

    [Fact]
    public void Only_the_host_starts_and_an_empty_deck_is_refused()
    {
        var game = new TestGame(players: 3);
        Refused(GameError.NotHost, () => game.Session.Start(game[2], [Question(QuestionType.YesNo)], Limits, game.Now));
        Refused(GameError.NoQuestions, () => game.Start());
        game.Start(QuestionType.YesNo);
        Refused(GameError.WrongPhase, () => game.Start(QuestionType.YesNo));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("\u200F\u202E")]
    [InlineData("اسم طويل جدًا جدًا أكتر من اللازم")]
    public void Unusable_nicknames_are_refused(string? nickname) =>
        Refused(GameError.NicknameInvalid, () => new TestGame(1).Join(2, nickname ?? "\t"));

    [Theory]
    [InlineData("أحمد", "احمد")]
    [InlineData("أحمد", "  أَحـــمد ")]
    [InlineData("أحمد", "أح\u200Fمد")]
    [InlineData("Mona", "mona")]
    [InlineData("😀", "😀")]
    public void Look_alike_nicknames_are_refused(string first, string second)
    {
        var game = new TestGame(0);
        game.Join(1, first);
        Refused(GameError.NicknameTaken, () => game.Join(2, second));
    }

    [Fact]
    public void Different_emoji_are_different_names()
    {
        var game = new TestGame(0);
        game.Join(1, "😀");
        Assert.Equal("😎", game.Join(2, "😎").Nickname);
    }

    [Fact]
    public void Only_the_host_device_adds_players_in_pass_and_play()
    {
        var session = Session.Create(Settings(PlayMode.PassAndPlay), "ABC123", Limits, DateTimeOffset.UtcNow);
        session.Join("منى", 1, Limits, DateTimeOffset.UtcNow);
        session.Join("كريم", 1, Limits, DateTimeOffset.UtcNow);
        Refused(GameError.NotHost, () => session.Join("دخيل", 2, Limits, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Leaving_the_lobby_frees_the_name_and_passes_on_the_host()
    {
        var game = new TestGame(players: 3);
        game.Session.Leave(game[1], game.Now);
        Assert.Equal(2, game.Host.Seat);
        Assert.Equal("لاعب 1", game.Join(9, "لاعب 1").Nickname);
    }

    [Fact]
    public void An_empty_lobby_is_abandoned()
    {
        var game = new TestGame(players: 1);
        game.Session.Leave(game[1], game.Now);
        Assert.Equal(SessionStatus.Abandoned, game.Session.Status);
        Refused(GameError.SessionOver, () => game.Join(2));
    }

    [Fact]
    public void A_kicked_player_cannot_return_under_another_name()
    {
        var game = new TestGame(players: 3);
        Refused(GameError.NotHost, () => game.Session.Kick(game[2], game[3], game.Now));
        Refused(GameError.CannotKickSelf, () => game.Session.Kick(game.Host, game.Host, game.Now));
        game.Session.Kick(game.Host, game[3], game.Now);
        Refused(GameError.Kicked, () => game.Join(3, "اسم تاني"));
    }

    [Fact]
    public void The_host_phone_can_re_add_someone_it_removed()
    {
        var game = new TestGame(players: 2);
        var shared = game.Join(1, "بطارية فاضية");
        game.Session.Kick(game.Host, shared, game.Now);
        Assert.Same(shared, game.Join(1, "بطارية فاضية"));
        Assert.True(shared.IsActive);
    }

    [Theory]
    [InlineData(SessionPreset.Family, Boldness.VeryBold, Vibes.None, false)]
    [InlineData(SessionPreset.Family, Boldness.Bold, Vibes.None, true)]
    [InlineData(SessionPreset.Custom, Boldness.VeryBold, Vibes.Family | Vibes.Friends, false)]
    [InlineData(SessionPreset.Custom, Boldness.VeryBold, Vibes.Friends, true)]
    [InlineData(SessionPreset.Custom, Boldness.Light, Vibes.None, false)]
    [InlineData(SessionPreset.Friends, Boldness.Light, Vibes.Engaged, false)]
    [InlineData(SessionPreset.Mix, Boldness.VeryBold, Vibes.None, true)]
    [InlineData((SessionPreset)9, Boldness.Light, Vibes.Friends, false)]
    public void Preset_and_boldness_must_go_together(SessionPreset preset, Boldness boldness, Vibes custom, bool valid) =>
        Assert.Equal(valid, new SessionSettings(PlayMode.MultiDevice, preset, boldness, 10, custom).AreValid(Limits));

    [Fact]
    public void Other_settings_are_checked()
    {
        Assert.False((Settings() with { QuestionCount = 4 }).AreValid(Limits));
        Assert.False((Settings() with { QuestionCount = 31 }).AreValid(Limits));
        Assert.False(Settings(PlayMode.PassAndPlay, useTimer: true).AreValid(Limits));
        Assert.True(Settings(useTimer: true).AreValid(Limits));
        Refused(GameError.InvalidSettings, () =>
            Session.Create(Settings() with { QuestionCount = 0 }, "ABC123", Limits, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Default_limits_are_valid_and_bad_ones_are_caught()
    {
        Assert.True(Limits.AreValid());
        Assert.False((Limits with { MinPlayers = 1 }).AreValid());
        Assert.False((Limits with { MaxPlayers = 1 }).AreValid());
        Assert.False((Limits with { RoomCodeLength = 11 }).AreValid());
    }

    [Theory]
    [InlineData("abc123", "ABC123")]
    [InlineData(" ab-c1 23 ", "ABC123")]
    [InlineData("OIL123", "011123")]
    [InlineData("AB", null)]
    [InlineData("ABC12!", null)]
    [InlineData("١٢٣٤٥٦", null)]
    [InlineData(null, null)]
    public void Room_codes_forgive_typing(string? input, string? expected) =>
        Assert.Equal(expected, RoomCode.Clean(input));

    [Fact]
    public void New_room_codes_are_already_clean()
    {
        var code = RoomCode.New(6);
        Assert.Equal(6, code.Length);
        Assert.Equal(code, RoomCode.Clean(code));
    }
}
