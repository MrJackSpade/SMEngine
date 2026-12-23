using Godot;

namespace Engine.World;

/// <summary>
/// How fast a light may change while SOFT FLASHES is on (<see cref="WorldLight.SoftensFlashes"/>): by a fifth of its peak an
/// update at most, so a flash rises and falls over several updates and a flicker is narrowed to a fifth of its peak about
/// where it stands; a colour by a fifth of a full channel, each channel apart. Presentation alone: nothing of play reads it.
/// </summary>
public static class SoftFlashes
{
    /// <summary>The most a light changes in an update, as a share of its peak; the most a channel of a colour changes, as a share of a full one.</summary>
    public const float MostChange = 0.2f;

    /// <summary>
    /// The strength a light shows now, wanting <paramref name="wanted"/> where it showed <paramref name="shown"/>: moved
    /// toward it by <see cref="MostChange"/> of <paramref name="peak"/> at most.
    /// </summary>
    /// <param name="shown">The strength it showed an update ago.</param>
    /// <param name="wanted">The strength it would show were it not steadied.</param>
    /// <param name="peak">The strongest it ever wants to be, which says how far it may move at once.</param>
    public static float Steadied(float shown, float wanted, float peak)
    {
        float most = MostChange * Math.Abs(peak);
        return Math.Clamp(wanted, shown - most, shown + most);
    }

    /// <summary>
    /// The colour a light shows now, wanting <paramref name="wanted"/> where it showed <paramref name="shown"/>: each
    /// channel, how opaque it is among them, moved toward it by <see cref="MostChange"/> of a full channel at most.
    /// </summary>
    /// <param name="shown">The colour it showed an update ago.</param>
    /// <param name="wanted">The colour it would show were it not steadied.</param>
    public static Color Steadied(Color shown, Color wanted) => new(
        Steadied(shown.R, wanted.R, 1), Steadied(shown.G, wanted.G, 1), Steadied(shown.B, wanted.B, 1), Steadied(shown.A, wanted.A, 1));
}
