using Engine.Actors;
using Engine.Shared;

namespace Engine.Input;

/// <summary>How a player stands, as the manners of a scheme go by it (<see cref="SchemeManners"/>).</summary>
public enum SchemeStance
{
    /// <summary>Doing anything else, in which the player is asked as ever.</summary>
    Other,

    /// <summary>On their feet and not going anywhere: standing, or turning about.</summary>
    Standing,

    /// <summary>Running.</summary>
    Running,

    /// <summary>Crouched.</summary>
    Crouching,

    /// <summary>In the air and upright: a jump, a fall, a turn in the air.</summary>
    Airborne,

    /// <summary>In the air and spinning, which a shot straightens out.</summary>
    Spinning,
}

/// <summary>The two intents an aim's diagonal is asked by.</summary>
/// <param name="Up">The one that aims up at an angle.</param>
/// <param name="Down">The one that aims down at an angle.</param>
public readonly record struct AngleIntents(GameAction Up, GameAction Down);

/// <summary>
/// Manners of control any game may offer, each a part a scheme may use as it settles the player's intents
/// (<see cref="ControlScheme.Settle"/>): running unasked, one button that uses a thing, standing still to aim, and
/// keeping to an aim's diagonal. Each asks its question of what any player has (<see cref="SchemeSituation"/>); the
/// intents that are a game's own it is told.
/// </summary>
public static class SchemeManners
{
    /// <summary>How a player in <paramref name="state"/> stands, by the states every player has. A game with states of its own says how those stand before asking this.</summary>
    /// <param name="state">The player's state; none with no player.</param>
    public static SchemeStance StanceOf(PlayerState? state) => state switch
    {
        StandingState or TurningState => SchemeStance.Standing,
        RunningState => SchemeStance.Running,
        CrouchingState => SchemeStance.Crouching,
        JumpingState or FallingState or AirTurningState => SchemeStance.Airborne,
        WallJumpingState => SchemeStance.Spinning,
        _ => SchemeStance.Other,
    };

    /// <summary>Whether the player runs without holding anything for it: as the scheme answered <paramref name="asks"/>, where it did, and else as the player has <paramref name="set"/> it.</summary>
    /// <param name="input">The scheme's answer.</param>
    /// <param name="asks">The intent a scheme says it by.</param>
    /// <param name="set">What the player's settings say, where the scheme says nothing.</param>
    public static bool RunsUnasked(GameInput input, GameAction asks, bool set)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.Answers(asks) ? input.IsHeld(asks) : set;
    }

    /// <summary><paramref name="input"/> with <paramref name="means"/> held and pressed as <paramref name="intent"/> is: one button that uses a thing at once.</summary>
    /// <param name="input">The commands as settled so far.</param>
    /// <param name="intent">What is asked for, which stays in the input.</param>
    /// <param name="means">The command it comes to, added to the input.</param>
    public static GameInput Meaning(GameInput input, GameAction intent, GameAction means)
    {
        ArgumentNullException.ThrowIfNull(input);
        bool held = input.IsHeld(intent), pressed = input.WasPressed(intent);
        return held || pressed ? input.With(held ? [means] : [], pressed ? [means] : []) : input;
    }

    /// <summary>Whether <paramref name="input"/> has a way across held.</summary>
    /// <param name="input">The commands as settled so far.</param>
    public static bool GoesAcross(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input.IsHeld(GameAction.Left) || input.IsHeld(GameAction.Right);
    }

    /// <summary>Whether the player is on the ground and on their feet, where they can stand still: not crawling, nor in the air, nor in another's hands.</summary>
    /// <param name="situation">The player as they stand.</param>
    public static bool StandsOnFeet(SchemeSituation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        return situation.OnGround && situation.State is not CrawlingState && !situation.InAnothersHands;
    }

    /// <summary><paramref name="input"/> with the ways held as the player stands still: turning them, and aiming with up or down, and never walking them.</summary>
    /// <param name="input">The commands as settled so far.</param>
    /// <param name="angles">The intents a diagonal is aimed by.</param>
    public static GameInput StandingStill(GameInput input, AngleIntents angles)
    {
        ArgumentNullException.ThrowIfNull(input);
        bool left = input.IsHeld(GameAction.Left), right = input.IsHeld(GameAction.Right);
        if (left != right)
        {
            input = Meaning(input, left ? GameAction.Left : GameAction.Right, left ? GameAction.FaceLeft : GameAction.FaceRight);
            if (input.IsHeld(GameAction.Up))
                input = Meaning(input, GameAction.Up, angles.Up).Without(GameAction.Up);
            else if (input.IsHeld(GameAction.Down))
                input = Meaning(input, GameAction.Down, angles.Down).Without(GameAction.Down);
        }

        return input.Without(GameAction.Left).Without(GameAction.Right);
    }

    /// <summary>
    /// <paramref name="input"/> as the player keeps to the diagonal it asks for, as games with one button for aiming do: up
    /// and down are only the choosing of the diagonal, which is the scheme's, but for a press of the way aimed already. That
    /// one crouches the player, or stands them up; with a way held it does not crouch a runner. In the air they do nothing.
    /// A spin goes on, until a shot or up or down with no way across straightens it out on the diagonal. Crawling, both
    /// diagonals are held. Doing anything else, the player is asked as ever.
    /// </summary>
    /// <param name="input">The commands as settled so far.</param>
    /// <param name="situation">The player as they stand.</param>
    /// <param name="stance">How they stand (<see cref="StanceOf"/>, or the game's own word on its own states).</param>
    /// <param name="angles">The intents a diagonal is aimed by.</param>
    public static GameInput KeepingAngle(GameInput input, SchemeSituation situation, SchemeStance stance, AngleIntents angles)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(situation);
        if (situation.Form == Player.Crawling)
            return input.With([angles.Up, angles.Down], []);
        switch (stance)
        {
            case SchemeStance.Standing:
                return PressedAlone(PressedAlone(input, GameAction.Up, counts: true), GameAction.Down, counts: situation.Aim == Aim.DiagonalDown);
            case SchemeStance.Running:
                return PressedAlone(PressedAlone(input, GameAction.Up, counts: true), GameAction.Down, counts: !GoesAcross(input));
            case SchemeStance.Crouching:
                return PressedAlone(PressedAlone(input, GameAction.Up, counts: situation.Aim == Aim.DiagonalUp), GameAction.Down, counts: situation.Aim == Aim.DiagonalDown);
            case SchemeStance.Airborne:
                return input.Without(GameAction.Up).Without(GameAction.Down);
            case SchemeStance.Spinning:
                bool straightens = input.WasPressed(GameAction.Attack) || (!GoesAcross(input) && (input.IsHeld(GameAction.Up) || input.IsHeld(GameAction.Down)));
                input = input.Without(GameAction.Up).Without(GameAction.Down);
                return straightens ? input : input.Without(angles.Up).Without(angles.Down);
            default:
                return input;
        }
    }

    /// <summary><paramref name="input"/> with <paramref name="way"/> not held, and pressed only where a press of it <paramref name="counts"/>.</summary>
    /// <param name="input">The commands as settled so far.</param>
    /// <param name="way">Up or down.</param>
    /// <param name="counts">Whether a press of it is let through.</param>
    private static GameInput PressedAlone(GameInput input, GameAction way, bool counts)
    {
        bool pressed = counts && input.WasPressed(way);
        input = input.Without(way);
        return pressed ? input.With([], [way]) : input;
    }
}

/// <summary>
/// The way away from a wall, held for a player launched from it: for some played updates after, the way they then face is
/// held in place of whatever the player holds across, so that a hold toward the wall, which a thumb on a stick cannot let
/// go of in time, does not steer them back into it (#4854). A scheme keeps one, and asks it once each played update.
/// </summary>
/// <param name="updates">For how many played updates the way away is held.</param>
public sealed class HeldAway(int updates)
{
    /// <summary>The way away from the wall last launched from, and the played updates left that it is held for.</summary>
    private (Facing Away, int Updates) _held;

    /// <summary><paramref name="input"/> while the way away is held; asked once each played update, which counts the hold down.</summary>
    /// <param name="input">The commands as settled so far.</param>
    /// <param name="launched">The way the player was launched away from a wall as this update began; none where they were not.</param>
    public GameInput In(GameInput input, Facing? launched)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (launched is { } away)
            _held = (away, updates);
        if (_held.Updates <= 0)
            return input;
        _held.Updates--;
        GameAction held = _held.Away == Facing.Right ? GameAction.Right : GameAction.Left;
        return input.Without(GameAction.Left).Without(GameAction.Right).With([held], []);
    }
}
