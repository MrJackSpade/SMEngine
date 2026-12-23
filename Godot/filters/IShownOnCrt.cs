using Godot;

namespace Engine.Filters;

/// <summary>A mode that may be shown on a television's tube of old (<see cref="CrtFilter"/>) in place of the player's filter.</summary>
public interface IShownOnCrt
{
    /// <summary>Whether it is shown on the tube now.</summary>
    bool ShownOnCrt { get; }

    /// <summary>What is reflected on the tube's glass now, over all the tube shows; null for nothing.</summary>
    GlassReflection? Reflection { get; }
}

/// <summary>
/// A picture reflected on the tube's glass (#4679): laid over what the tube shows, not drawn by it, at
/// <paramref name="At"/> in the game's picture, in its pixels, adding its light at <paramref name="Strength"/>
/// (none to all of it).
/// </summary>
/// <param name="Picture">The picture, stretched to the place it lies at; where it is clear it adds nothing.</param>
/// <param name="At">Where it lies, in the game's pixels from the top left of the game's picture.</param>
/// <param name="Strength">How much of its light is added, 0 for none to 1 for all of it.</param>
public sealed record GlassReflection(Texture2D Picture, Rect2 At, float Strength);
