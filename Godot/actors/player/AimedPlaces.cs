using Engine.Shared;
using Godot;
using Engine.Values;

namespace Engine.Actors;

/// <summary>
/// Places from a player's own, in pixels, by how they stand, the way they face and their aim: where a shot leaves an
/// arm, where something shown at its end lies. A data file writes them stance by stance:
/// <code>
/// { "standing": { "right": { "forward": { "x": 11, "y": -1 }, "up": { "x": 2, "y": -19 } } } }
/// </code>
/// The stances are the game's to name; the facings and aims are named by their words.
/// </summary>
public sealed class AimedPlaces
{
    /// <summary>The places, by stance, the facing's word and the aim's.</summary>
    private readonly Dictionary<(string Stance, string Facing, string Aim), Vector2I> _places = [];

    /// <summary>No places at all.</summary>
    public static AimedPlaces None { get; } = new();

    /// <summary>The places <paramref name="given"/> writes.</summary>
    /// <param name="given">The places as a data file writes them, by stance, facing and aim; null for none.</param>
    public static AimedPlaces From(Dictionary<string, Dictionary<string, Dictionary<string, Point>>>? given)
    {
        var read = new AimedPlaces();
        foreach ((string stance, Dictionary<string, Dictionary<string, Point>> facings) in given ?? [])
        {
            foreach ((string facing, Dictionary<string, Point> aims) in facings)
            {
                foreach ((string aim, Point offset) in aims)
                    read._places[(stance, facing, aim)] = new Vector2I(offset.X, offset.Y);
            }
        }

        return read;
    }

    /// <summary>The place for <paramref name="stance"/>, <paramref name="facing"/> and <paramref name="aim"/>, right and down of the player's own; null where none is given.</summary>
    /// <param name="stance">How the player stands, as the game names it.</param>
    /// <param name="facing">The way faced.</param>
    /// <param name="aim">The aim.</param>
    public Vector2I? At(string stance, Facing facing, Aim aim) => _places.TryGetValue((stance, facing.Word(), aim.Word()), out Vector2I place) ? place : null;
}
