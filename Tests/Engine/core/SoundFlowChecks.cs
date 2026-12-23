using Engine.Core;
using Engine.World;

namespace Engine.Tests.Core;

/// <summary>Checks of the plain way with sound: what is let in, what holds its channel, and what the music does.</summary>
public sealed class SoundFlowChecks
{
    private static readonly ClosingSoundWork NoMusicTurn = new(MusicTurn: false, SoundTurns: 0);

    [Check]
    public void WithNoRulesEverySoundIsLetInAtOnce()
    {
        var flow = new ImmediateSoundFlow();
        Expect.True(flow.Ask("roar", "voice", SoundPriority.Normal, null).Admitted);
        Expect.True(flow.Ask("step", "voice", SoundPriority.Low, null).Admitted);
        Expect.True(flow.TakeStarted().Select(started => started.Sound).SequenceEqual(["roar", "step"]));
    }

    [Check]
    public void ASoundThatHoldsItsChannelTurnsLesserOnesAwayUntilItsHoldIsOver()
    {
        var flow = new ImmediateSoundFlow(new SoundRulesValues
        {
            Holds = { ["roar"] = new SoundHoldData { Updates = 3, Rank = 2 }, ["alarm"] = new SoundHoldData { Updates = 1, Rank = 2 } },
        });
        Expect.True(flow.Ask("roar", "voice", SoundPriority.Normal, null).Admitted);

        // A lesser sound is turned away on that channel and heard on another.
        Expect.False(flow.Ask("step", "voice", SoundPriority.Normal, null).Admitted);
        Expect.True(flow.Ask("step", "feet", SoundPriority.Normal, null).Admitted);
        flow.CloseUpdate(NoMusicTurn);
        flow.CloseUpdate(NoMusicTurn);
        Expect.False(flow.Ask("step", "voice", SoundPriority.Normal, null).Admitted);

        // The hold is over after its three updates.
        flow.CloseUpdate(NoMusicTurn);
        Expect.True(flow.Ask("step", "voice", SoundPriority.Normal, null).Admitted);
        Expect.True(flow.TakeStarted().Select(started => started.Sound).SequenceEqual(["roar", "step", "step"]));
    }

    [Check]
    public void ASoundOfTheHoldersRankCutsInAndTakesTheChannel()
    {
        var flow = new ImmediateSoundFlow(new SoundRulesValues
        {
            Holds = { ["roar"] = new SoundHoldData { Updates = 10, Rank = 2 }, ["alarm"] = new SoundHoldData { Updates = 1, Rank = 2 } },
        });
        flow.Ask("roar", "voice", SoundPriority.Normal, null);
        Expect.True(flow.Ask("alarm", "voice", SoundPriority.Normal, null).Admitted);

        // The channel is the alarm's now, for the alarm's one update and no longer.
        Expect.False(flow.Ask("step", "voice", SoundPriority.Normal, null).Admitted);
        flow.CloseUpdate(NoMusicTurn);
        Expect.True(flow.Ask("step", "voice", SoundPriority.Normal, null).Admitted);
    }

    [Check]
    public void SilenceEndsEveryHold()
    {
        var flow = new ImmediateSoundFlow(new SoundRulesValues { Holds = { ["roar"] = new SoundHoldData { Updates = 10, Rank = 2 } } });
        flow.Ask("roar", "voice", SoundPriority.Normal, null);
        flow.AskSilence(SoundPriority.Normal);
        Expect.True(flow.Ask("step", "voice", SoundPriority.Normal, null).Admitted);
    }

    [Check]
    public void MusicAskedForPlaysInTurnAndAFanfareGivesTheMusicBack()
    {
        var flow = new ImmediateSoundFlow();
        flow.AskMusic("cave", 0);
        Expect.Equal("cave", flow.Music);

        // Two pieces asked for with waits play one after the other.
        flow.AskMusic("boss", 2);
        flow.AskMusic("victory", 1);
        Expect.True(flow.HasWaitingMusic);
        flow.OpenUpdate(musicTurn: true);
        Expect.Equal("cave", flow.Music);
        flow.OpenUpdate(musicTurn: true);
        Expect.Equal("boss", flow.Music);
        flow.OpenUpdate(musicTurn: true);
        Expect.Equal("victory", flow.Music);
        Expect.False(flow.HasWaitingMusic);

        flow.AskFanfare("item");
        Expect.Equal("item", flow.Music);
        flow.EndFanfare();
        Expect.Equal("victory", flow.Music);
    }

    [Check]
    public void ARoomThatNamesNoMusicPlaysItsAreas()
    {
        using var game = new StandInGame();
        Room room = ((PlayingMode)game.Mode).Room;
        string area = game.Session.Layout.Places[room.Scene].Area;
        Expect.Equal("", room.Version?.Music ?? "");

        var flow = new ImmediateSoundFlow(new SoundRulesValues { AreaMusic = { [area] = "cave" } });
        flow.EnterRoom(room);
        Expect.Equal("cave", flow.Music);

        // With no rules it is silent.
        var plain = new ImmediateSoundFlow();
        plain.AskMusic("before", 0);
        plain.EnterRoom(room);
        Expect.Equal("", plain.Music);
    }
}
