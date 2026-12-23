using Godot;

namespace Engine.World;

/// <summary>
/// One light that flashes, flickers or pulses, steadied while SOFT FLASHES is on (<see cref="WorldLight.SoftensFlashes"/>):
/// asked each frame drawn what it shows, it moves only once for each update of the look clock
/// (<see cref="Core.GameSession.PlayedUpdates"/>), by <see cref="SoftFlashes"/>, so that a faster display steadies it no
/// faster and a held game holds it. With SOFT FLASHES off it shows what is wanted, at once. It keeps what it showed last,
/// so a light switched to soft flashes goes on from where it stood.
/// </summary>
public sealed class SteadyLight
{
    /// <summary>The updates of the look clock its strength and its colour last moved on; -1 before either has.</summary>
    private long _energyAt = -1, _colourAt = -1;

    /// <summary>The strength it showed last; zero while it is dark.</summary>
    private float _energy;

    /// <summary>The colour it showed last; null while it is dark, so that it comes back in whatever colour it then has.</summary>
    private Color? _colour;

    /// <summary>
    /// The strength the light shows at update <paramref name="update"/> of the look clock, wanting <paramref name="wanted"/>,
    /// <paramref name="peak"/> at its strongest: what it wants with SOFT FLASHES off; with it on, moved toward that once
    /// that update and held after.
    /// </summary>
    /// <param name="world">The world's light, which knows whether SOFT FLASHES is on.</param>
    /// <param name="update">The look clock's count now (<see cref="Core.GameSession.PlayedUpdates"/>).</param>
    /// <param name="wanted">The strength it would show were it not steadied.</param>
    /// <param name="peak">The strongest it ever wants to be, which says how far it may move at once.</param>
    public float Energy(WorldLight world, long update, float wanted, float peak)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.SoftensFlashes)
            return _energy = wanted;
        if (update != _energyAt)
            (_energyAt, _energy) = (update, SoftFlashes.Steadied(_energy, wanted, peak));
        return _energy;
    }

    /// <summary>
    /// The colour the light shows at update <paramref name="update"/> of the look clock, wanting <paramref name="wanted"/>,
    /// as <see cref="Energy"/>: a light that comes on, or comes out of the dark (<see cref="Dark"/>), shows its colour as it
    /// is, and moves from there.
    /// </summary>
    /// <param name="world">The world's light, which knows whether SOFT FLASHES is on.</param>
    /// <param name="update">The look clock's count now (<see cref="Core.GameSession.PlayedUpdates"/>).</param>
    /// <param name="wanted">The colour it would show were it not steadied.</param>
    public Color Colour(WorldLight world, long update, Color wanted)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.SoftensFlashes || _colour is not { } shown)
        {
            (_colourAt, _colour) = (update, wanted);
            return wanted;
        }

        if (update != _colourAt)
            (_colourAt, _colour) = (update, SoftFlashes.Steadied(shown, wanted));
        return _colour.Value;
    }

    /// <summary>The light has gone out with what throws it: it comes back from the dark, in its colour as it is then.</summary>
    public void Dark() => (_energy, _colour) = (0, null);
}
