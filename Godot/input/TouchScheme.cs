using Engine.Core;
using Godot;
using Engine.Shared;

namespace Engine.Input;

/// <summary>What a control laid over play is shaped as, and so what it gives.</summary>
public enum TouchShape
{
    /// <summary>A round button, held while a finger is on it.</summary>
    Round,

    /// <summary>A long button, wide enough for its words.</summary>
    Long,

    /// <summary>A d-pad: the inputs up, down, left and right, pushed any of eight ways from its middle.</summary>
    Pad,

    /// <summary>A stick, pulled some way from its middle, and so far.</summary>
    Stick,
}

/// <summary>Where a control laid over play stands until the player moves it (<see cref="Ui.TouchLayout"/>), and what it is.</summary>
/// <param name="Name">The control's name: the input it gives, but for a pad, and for the buttons of a scheme that is mapped.</param>
/// <param name="Words">The words on it: the name of some of the game's words, or the words themselves; empty for none.</param>
/// <param name="Shape">What it is shaped as.</param>
/// <param name="Corner">Where on the display's edge it is placed from.</param>
/// <param name="At">How far its middle is from there, across and down or up, inward, in the display's pixels.</param>
/// <param name="Size">How wide it is, and how tall but for a long one.</param>
/// <param name="Rings">For a stick, the rings drawn on it, each by its share of the stick's reach.</param>
public sealed record TouchPlace(string Name, string Words, TouchShape Shape, ScreenCorner Corner, Vector2 At, float Size, IReadOnlyList<float>? Rings = null);

/// <summary>
/// A way to play by a touch screen (#4814, #5088): a control scheme with controls of its own laid over play
/// (<see cref="Ui.TouchOverlay"/>). It is read beside the scheme the player's buttons go by, and what both want is wanted.
/// </summary>
public abstract class TouchScheme : ControlScheme
{
    /// <summary>The controls it lays over play.</summary>
    public abstract IReadOnlyList<TouchPlace> Screen { get; }

    /// <summary>Whether the player puts what they like on its buttons, on a page of the game's that maps them.</summary>
    public virtual bool IsMapped => false;

    /// <summary>The inputs its control <paramref name="control"/> gives now, as <paramref name="session"/>'s player has them: the one of its own name, unless it is mapped.</summary>
    /// <param name="session">The game, for the player's settings.</param>
    /// <param name="control">The control's name (<see cref="TouchPlace.Name"/>).</param>
    public virtual IEnumerable<string> InputsOf(GameSession session, string control) => [control];
}

/// <summary>What an intent is newly asked for by: held now and not in the update before. For a scheme whose answers are no input's own.</summary>
public sealed class HeldIntents
{
    /// <summary>The intents held in the update before.</summary>
    private HashSet<GameAction> _before = [];

    /// <summary>Answers each of <paramref name="now"/> in <paramref name="intents"/>, held, and newly pressed where it was not held in the update before.</summary>
    /// <param name="intents">What the player wants, which the answers are written into.</param>
    /// <param name="now">The intents held on this update.</param>
    public void Give(SchemeIntents intents, IEnumerable<GameAction> now)
    {
        ArgumentNullException.ThrowIfNull(intents);
        HashSet<GameAction> held = [.. now];
        foreach (GameAction intent in held)
            intents.Give(intent, new InputState(Held: true, Pressed: !_before.Contains(intent)));
        _before = held;
    }
}

/// <summary>The eight ways a finger can push from a middle, each 45 degrees about its own (#4814).</summary>
public static class TouchWays
{
    /// <summary>The way <paramref name="push"/> points, counted round from right: 0 right, 1 up and right, 2 up, on to 7 down and right.</summary>
    /// <param name="push">How far it is pushed each way, right and down being more; only its direction counts.</param>
    public static int Of(Vector2 push) => ((int)Mathf.Round(Mathf.Atan2(-push.Y, push.X) / (Mathf.Pi / 4)) + 8) % 8;

    /// <summary>The player's directions a way holds, as a d-pad held that way does.</summary>
    /// <param name="way">The way, from 0 to 7, as <see cref="Of"/> counts them.</param>
    public static IEnumerable<GameAction> Directions(int way) => way switch
    {
        0 => [GameAction.Right],
        1 => [GameAction.Right, GameAction.Up],
        2 => [GameAction.Up],
        3 => [GameAction.Left, GameAction.Up],
        4 => [GameAction.Left],
        5 => [GameAction.Left, GameAction.Down],
        6 => [GameAction.Down],
        _ => [GameAction.Right, GameAction.Down],
    };
}
