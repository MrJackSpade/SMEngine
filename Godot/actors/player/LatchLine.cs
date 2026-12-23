using Engine.Collision;
using Engine.Shared;
using Engine.World;

namespace Engine.Actors;

/// <summary>
/// A line that reaches out and latches: fired a way, its end goes further from where it is held each update, takes
/// hold of the first thing there that can be latched onto (<see cref="ILatchable"/>), and is given up where it meets
/// the room's solid ground or has reached as far as it goes. What it holds is told as it is taken hold of and let go.
/// Whoever fires it says where it is held from each update, and what hanging from it does to them
/// (<see cref="LineSwing"/>).
/// </summary>
/// <param name="reach">How far the line goes at most, in pixels.</param>
/// <param name="speed">How much longer it gets each update, in pixels.</param>
public sealed class LatchLine(int reach, double speed)
{
    /// <summary>The way it was fired, across and down, a length of one.</summary>
    private double _across, _down;

    /// <summary>Whether it is out: fired, and neither given up nor let go.</summary>
    public bool IsOut { get; private set; }

    /// <summary>How long it is now, in pixels.</summary>
    public double Length { get; private set; }

    /// <summary>What it has hold of; null while it holds nothing.</summary>
    public ILatchable? Held { get; private set; }

    /// <summary>Whether it has hold of something.</summary>
    public bool IsLatched => Held is not null;

    /// <summary>Where its end was as it last reached out, in the room.</summary>
    public PixelPosition Tip { get; private set; }

    /// <summary>Where its end is: where what it holds says a line holds it, or where it last reached.</summary>
    public PixelPosition End => Held?.LatchPoint ?? Tip;

    /// <summary>Fires it a way, from no length. One already out is let go first.</summary>
    /// <param name="across">How far across the way goes, more than nothing for right.</param>
    /// <param name="down">How far down the way goes, less than nothing for up.</param>
    /// <exception cref="ArgumentException">The way goes nowhere.</exception>
    public void Fire(double across, double down)
    {
        double size = Math.Sqrt(across * across + down * down);
        if (size == 0)
            throw new ArgumentException("A line is fired some way.");
        Release();
        (_across, _down, Length, IsOut) = (across / size, down / size, 0, true);
    }

    /// <summary>
    /// Plays one update of a line that is out and holds nothing: it gets longer, and its end takes hold of what can
    /// be latched onto there, or is given up in solid ground or at its full reach.
    /// </summary>
    /// <param name="collision">The room's colliders, among whose hurtboxes and solids what can be latched onto is looked for.</param>
    /// <param name="terrain">The room's terrain, whose solid ground stops it.</param>
    /// <param name="origin">Where it is held from on this update, in the room.</param>
    /// <param name="from">Whoever fired it, which it never takes hold of.</param>
    /// <returns>Whether it has hold of something.</returns>
    public bool Extend(CollisionWorld collision, Terrain terrain, PixelPosition origin, ICollisionOwner? from = null)
    {
        ArgumentNullException.ThrowIfNull(collision);
        ArgumentNullException.ThrowIfNull(terrain);
        if (!IsOut || IsLatched)
            return IsLatched;
        Length += speed;
        if (Length >= reach)
        {
            Release();
            return false;
        }

        Tip = PixelPosition.FromWhole(origin.X.Whole + (int)Math.Round(_across * Length), origin.Y.Whole + (int)Math.Round(_down * Length));
        var around = PixelRect.Around(Tip.X.Whole, Tip.Y.Whole, 2, 2);
        ILatchable? found = collision.Overlapping(around, ColliderRole.Hurtbox, except: from)
            .Concat(collision.Overlapping(around, ColliderRole.Solid, except: from))
            .Select(collider => collider.CollisionOwner as ILatchable)
            .FirstOrDefault(latchable => latchable is { CanBeLatched: true });
        if (found is not null)
        {
            Held = found;
            found.Latched(Tip);
            return true;
        }

        if (terrain.IsSolidIn(new PixelRect(Tip.X.Whole, Tip.Y.Whole, 1, 1), SlopeTreatment.Wall))
            Release();
        return false;
    }

    /// <summary>Lets go of what it holds, which is told, and is out no more.</summary>
    public void Release()
    {
        Held?.Unlatched();
        (Held, IsOut) = (null, false);
    }
}
