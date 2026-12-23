using Engine.Core;
using Engine.Input;
using Engine.Shared;

namespace Engine.Tests.Core;

/// <summary>Checks of the engine's own modes: play, the change of rooms, pausing, messages, death, loading and cinematics.</summary>
public sealed class ModeChecks
{
    /// <summary>Play begun at an entry point has the player there, and counts each of its updates.</summary>
    [Check]
    public void PlayStartsInItsRoomAtItsEntryPoint()
    {
        using var game = new StandInGame();
        var playing = (PlayingMode)game.Mode;
        Expect.Equal(PixelPosition.FromWhole(40, 80), game.Session.Player.Position);
        game.Step(3);
        Expect.Equal(3L, game.Session.Progress.PlayUpdates);
    }

    /// <summary>Pause pressed lays the pause over play, which counts no updates under it; pressed again, the same play goes on, the pause gone from the screen.</summary>
    [Check]
    public void AWayOutEnteredCutsToTheRoomItLeadsTo()
    {
        using var game = new StandInGame();
        GameMode playing = game.Mode;

        // The stand-in rooms' way in stands in their floor: the player is put on it to walk.
        game.Session.Player.Position = PixelPosition.FromWhole(40, 60);
        game.StepUntil(() => ((PlayingMode)playing).Room.Scene == "b", GameAction.Right);

        // Play goes on in the room arrived in, at the place the way in there gives, facing as the player was.
        Expect.True(ReferenceEquals(playing, game.Mode));
        Expect.Equal(40, game.Session.Player.Position.X.Whole);
        Expect.Equal(Engine.Shared.Facing.Right, game.Session.Player.Facing);
        long played = game.Session.Progress.PlayUpdates;
        game.Step(2);
        Expect.Equal(played + 2, game.Session.Progress.PlayUpdates);
    }

    [Check]
    public void PausingStopsPlayUntilItIsPressedAgain()
    {
        using var game = new StandInGame();
        GameMode playing = game.Mode;

        game.Press(GameAction.Pause);
        Expect.True(game.Mode is PausedMode);
        long played = game.Session.Progress.PlayUpdates;
        game.Step(5);
        Expect.Equal(played, game.Session.Progress.PlayUpdates);

        game.Press(GameAction.Pause);
        Expect.True(ReferenceEquals(playing, game.Mode));
        Expect.Equal(1, game.Loop.Picture.GetChildren().OfType<GameMode>().Count());
        game.Step(2);
        Expect.Equal(played + 2, game.Session.Progress.PlayUpdates);
    }

    /// <summary>Five updates of the pause are five of the game's and none of play's.</summary>
    [Check]
    public void TheGameIsCountedUnderWayThroughThePauseThoughPlayIsNot()
    {
        using var game = new StandInGame();
        game.Step(3);
        Expect.Equal(3L, game.Session.Progress.GameUpdates);
        game.Press(GameAction.Pause);
        Expect.True(game.Mode is PausedMode);
        (long played, long underWay) = (game.Session.Progress.PlayUpdates, game.Session.Progress.GameUpdates);
        game.Step(5);
        Expect.Equal(played, game.Session.Progress.PlayUpdates);
        Expect.Equal(underWay + 5, game.Session.Progress.GameUpdates);
    }

    /// <summary>A save asked for is not written at once but in the next update, with the room in play for one that names none.</summary>
    [Check]
    public void ASaveAskedForDuringPlayIsWrittenToTheSessionsSlot()
    {
        using var game = new StandInGame();
        game.Session.Progress.Record("before the save");
        game.Session.RequestSave("", "Start");
        Expect.False(game.Saves.Has(1));
        game.Step(1);

        SaveData save = game.Saves.Read(1);
        Expect.Equal("a", save.Room);
        Expect.Equal("Start", save.EntryPoint);
        Expect.True(save.Facts.Contains("before the save"));
    }

    /// <summary>After a death play begins anew with a new player, the old one freed, and what was recorded before the save and not after it.</summary>
    [Check]
    public void DyingReloadsTheSaveAndForgetsWhatCameAfterIt()
    {
        using var game = new StandInGame();
        GameMode firstPlay = game.Mode;
        var firstPlayer = game.Session.Player;
        game.Session.Progress.Record("before the save");
        game.Session.RequestSave("", "Start");
        game.Step(1);
        game.Session.Progress.Record("after the save");

        firstPlayer.TakeHit(new Hit(500, HitSide.Enemies, HitKind.Contact), firstPlayer.Hurtbox);
        game.StepUntil(() => game.Mode is PlayingMode && !ReferenceEquals(game.Mode, firstPlay));

        Expect.True(game.Session.Progress.Has("before the save"));
        Expect.False(game.Session.Progress.Has("after the save"));
        Expect.False(ReferenceEquals(firstPlayer, game.Session.Player));
        Expect.False(Godot.GodotObject.IsInstanceValid(firstPlayer));
        Expect.Equal(1, game.Loop.Picture.GetChildren().OfType<GameMode>().Count());
    }

    /// <summary>A death with nothing in the slot begins the game from its start, with nothing recorded.</summary>
    [Check]
    public void DyingWithNoSaveStartsTheGameAgain()
    {
        using var game = new StandInGame();
        GameMode firstPlay = game.Mode;
        game.Session.Progress.Record("something happened");
        game.Session.Player.TakeHit(new Hit(500, HitSide.Enemies, HitKind.Contact), game.Session.Player.Hurtbox);
        game.StepUntil(() => game.Mode is PlayingMode && !ReferenceEquals(game.Mode, firstPlay));

        Expect.False(game.Session.Progress.Has("something happened"));
        Expect.Equal(PixelPosition.FromWhole(40, 80), game.Session.Player.Position);
    }

    /// <summary>A pause that hands over to a mode of another kind leaves that mode alone on screen, the play it was laid over gone with it.</summary>
    [Check]
    public void LeavingAModeLaidOverPlayForAnotherEndsPlayToo()
    {
        using var game = new StandInGame();
        game.Press(GameAction.Pause);
        var definition = (TwoRoomDefinition)game.Session.Definition;
        Expect.Equal(2, game.Loop.Picture.GetChildren().OfType<GameMode>().Count());

        // A game's own pause screen may quit to its title; the engine's hand-over then ends the play beneath it.
        definition.QuitFromPause = true;
        game.Press(GameAction.Cancel);
        Expect.True(game.Mode is StandInMode);
        Expect.Equal(1, game.Loop.Picture.GetChildren().OfType<GameMode>().Count());
    }

    /// <summary>A cinematic four updates long plays each of them once, in order, and has handed over as the fourth ends.</summary>
    [Check]
    public void ACinematicPlaysToItsEndThenHandsOver()
    {
        using var game = new StandInGame(() => new StandInCinematic { Length = 4 });
        var cinematic = (StandInCinematic)game.Mode;
        game.Step(3);
        Expect.True(ReferenceEquals(cinematic, game.Mode));
        game.Step(1);
        Expect.True(game.Mode is StandInMode);
        Expect.True(cinematic.Played.SequenceEqual([0, 1, 2, 3]));
    }
}
