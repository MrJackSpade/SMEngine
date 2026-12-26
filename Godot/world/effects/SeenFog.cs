using Engine.Mods;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The game's fog through a room, or its low haze over the room's floors, as a look that takes its place sees it (#5311,
/// <c>load_real_fog</c>): whether it is a low haze, how it drifts, as its data file has it, and where the ground lies beneath each
/// tile, as the game works that out for a low haze; and nothing to change.
/// </summary>
/// <param name="low">Whether it is a low haze lying over the room's floor, not fog through the whole room.</param>
/// <param name="drift">How far it drifts each second, in the room's pixels.</param>
/// <param name="room">The room it lies in.</param>
[ModKind("seen_fog", ForLooks = true)]
public sealed partial class SeenFog(bool low, Vector2 drift, Room room)
{
    /// <summary>Where the ground lies beneath each tile of the room, once asked.</summary>
    private Vector3[,]? _grounds;

    /// <summary>Whether it is a low haze lying over the room's floors, thick over the ground and gone a little way up, not fog through the whole room.</summary>
    [ForMods]
    private bool Low => low;

    /// <summary>How far it drifts across each second, in the room's pixels: the drift of the fog's own picture, as its
    /// data file gives it.</summary>
    [ForMods]
    private double DriftX => drift.X;

    /// <summary>How far it drifts down each second, in the room's pixels.</summary>
    [ForMods]
    private double DriftY => drift.Y;

    /// <summary>How many of the room's pixels a tile is across.</summary>
    [ForMods]
    private int TileSize => room.Terrain.TileSize;

    /// <summary>
    /// Where the ground lies beneath a tile of the room, as the game lays a low haze over it: the top of the first solid tile below
    /// it in its column, or for a solid tile the top of the rock it is part of, a slope's top as its surface falls across it; worked
    /// out for the whole room the first time it is asked, as the room stands then. Nil where there is none, as over a pit, and where the game
    /// lays no haze on it, as in a passage one tile high or behind the front of its tiles.
    /// </summary>
    /// <param name="column">The tile's column, from nought at the room's left.</param>
    /// <param name="row">The tile's row, from nought at the room's top.</param>
    /// <returns>Where the ground lies.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The room has no such tile.</exception>
    [ForMods]
    private FogGround? GroundAt(int column, int row)
    {
        Vector3[,] grounds = _grounds ??= RealFog.GroundsOf(room.Terrain);
        if (column < 0 || row < 0 || column >= grounds.GetLength(0) || row >= grounds.GetLength(1))
            throw new ArgumentOutOfRangeException(nameof(column), $"The room has no tile at column {column}, row {row}.");
        Vector3 ground = grounds[column, row];
        return ground.X == HazeLook.NoGround || ground.Z > 0 ? null : new FogGround(ground.X, ground.Y);
    }
}

/// <summary>Where the ground lies beneath a tile of a room, as a low haze is laid over it (<see cref="SeenFog"/>).</summary>
/// <param name="Top">How far down the room the ground lies at the tile's first pixel across.</param>
/// <param name="Fall">How far further down it lies for each pixel across, along a slope's surface; nought for level ground.</param>
[ModRecord("fog_ground")]
public sealed record FogGround(double Top, double Fall);
