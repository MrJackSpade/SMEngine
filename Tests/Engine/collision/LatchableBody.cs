using Engine.Shared;
using Engine.World;

namespace Engine.Tests.Collision;

/// <summary>A stand-in body a line can latch onto, which notes what it is told.</summary>
public partial class LatchableBody : StandInBody, ILatchable
{
    /// <summary>Where the line's end was as it last took hold; null before any has.</summary>
    public PixelPosition? LatchedAt { get; private set; }

    /// <summary>Whether a line has hold of it.</summary>
    public bool IsHeld { get; private set; }

    /// <inheritdoc/>
    public bool CanBeLatched { get; set; } = true;

    /// <inheritdoc/>
    public PixelPosition LatchPoint => Position;

    /// <inheritdoc/>
    public void Latched(PixelPosition at) => (LatchedAt, IsHeld) = (at, true);

    /// <inheritdoc/>
    public void Unlatched() => IsHeld = false;
}
