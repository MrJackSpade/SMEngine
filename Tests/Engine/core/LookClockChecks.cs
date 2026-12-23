using Engine.Actors;
using Engine.Core;
using Engine.Input;
using Engine.World;

namespace Engine.Tests.Core;

/// <summary>Checks of the look clock (<see cref="GameSession.PlayedUpdates"/>, #5311): it runs with play and holds while play is held.</summary>
public sealed class LookClockChecks
{
    /// <summary>Three updates of play move it on by three, and its seconds are its updates over sixty.</summary>
    [Check]
    public void ItCountsEachUpdateOfPlayInSixtiethsOfASecond()
    {
        using var game = new StandInGame();
        game.Step(1);
        long before = game.Session.PlayedUpdates;
        game.Step(3);
        Expect.Equal(before + 3, game.Session.PlayedUpdates);
        Expect.Equal(game.Session.PlayedUpdates / 60f, game.Session.PlaySeconds);
    }

    /// <summary>Five updates of the pause do not move it, and those of play after it do.</summary>
    [Check]
    public void ItHoldsThroughThePauseAndRunsAgainAfter()
    {
        using var game = new StandInGame();
        game.Press(GameAction.Pause);
        Expect.True(game.Mode is PausedMode, $"the pause is in control, not {game.Mode.GetType().Name}");
        long held = game.Session.PlayedUpdates;
        game.Step(5);
        Expect.Equal(held, game.Session.PlayedUpdates);

        game.Press(GameAction.Pause);
        long resumed = game.Session.PlayedUpdates;
        game.Step(2);
        Expect.Equal(resumed + 2, game.Session.PlayedUpdates);
    }

    /// <summary>Updates of play in which the player's state holds the room's surroundings do not move it.</summary>
    [Check]
    public void ItHoldsWhilePlayHoldsTheRoomsSurroundingsStill()
    {
        using var game = new StandInGame();
        game.Step(2);
        game.Session.Player.ChangeState(new HoldingTheRoom());
        game.Step(1);
        long held = game.Session.PlayedUpdates;
        game.Step(4);
        Expect.Equal(held, game.Session.PlayedUpdates);
    }

    /// <summary>It moves on with each update of a mode that is no play, as a menu's.</summary>
    [Check]
    public void ItRunsOnWithNoRoomInPlay()
    {
        using var game = new StandInGame(static () => new StandInMode());
        game.Step(1);
        long before = game.Session.PlayedUpdates;
        game.Step(4);
        Expect.Equal(before + 4, game.Session.PlayedUpdates);
    }

    /// <summary>The seconds last given to the shaders are its own with a room in play, and none were ever given in a mode without one.</summary>
    [Check]
    public void TheShadersAreGivenItWithARoomInPlayAndNotWithNone()
    {
        static object? Given(GameSession session) =>
            typeof(GameSession).GetField("_lookClockGiven", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(session);
        using var game = new StandInGame();
        game.Step(3);
        Expect.True(game.Session.PlaySeconds > 0, "it runs");
        Expect.Equal((object)game.Session.PlaySeconds, Given(game.Session));

        using var menus = new StandInGame(static () => new StandInMode());
        menus.Step(3);
        Expect.True(menus.Session.PlaySeconds > 0, "it runs with no room in play too");
        Expect.True(Given(menus.Session) is null, "and no shader is given it");
    }

    /// <summary>A state that holds the room's surroundings still, as a pose of the player's in a cinematic does.</summary>
    private sealed class HoldingTheRoom : PlayerState
    {
        /// <summary>The room's surroundings, which is all that makes the state what it is.</summary>
        public override Stopped Stops => Stopped.Surroundings;

        /// <summary>Does nothing: the player stays where they are, in this state.</summary>
        /// <param name="owner">The player, unmoved.</param>
        public override PlayerState? Move(Player owner) => null;
    }
}
