using Godot;

namespace Engine.World;

/// <summary>
/// A liquid that chases the player out, leftward. Entering the room, the liquid will rise once its wait is over; once
/// the player has come far enough left it waits no longer, and at each line they pass it is brought up to a height and
/// made faster. When they have passed them all the liquid has been outrun, and the chase is over.
/// </summary>
public partial class ChasingLiquid : RoomSequence
{
    /// <summary>The equipment the player must have collected for there to be a chase, by name; empty for a chase whatever they have.</summary>
    [Export]
    public string Needs { get; set; } = "";

    /// <summary>How far across the room the player must have come, going left, before the liquid moves, in pixels.</summary>
    [Export]
    public int StartsMovingAt { get; set; }

    /// <summary>How fast the liquid rises to begin with, as a number of pixels an update.</summary>
    [Export]
    public double StartSpeed { get; set; }

    /// <summary>
    /// The lines the player passes, in order: how far across the room each is, the height the liquid is brought up to
    /// there if it lies lower, and how fast it rises from then on in 256ths of a pixel an update.
    /// </summary>
    [Export]
    public Godot.Collections.Array<Vector3I> Rises { get; set; } = [];

    /// <summary>Whether the player has come far enough for the liquid to have been set moving.</summary>
    private bool _moving;

    /// <summary>Whether there is no chase, as the player had not what it needs when the room began to be played.</summary>
    private bool _idle;

    /// <summary>How many of the lines of <see cref="Rises"/> the player has passed; with all of them passed the chase is over.</summary>
    private int _passed;

    /// <inheritdoc/>
    protected override bool Play(Room room, int elapsed)
    {
        Liquid liquid = room.Liquid ?? throw new InvalidOperationException($"The room \"{room.Name}\" has no liquid to chase the player.");
        int player = room.Player.Position.X.Whole;
        if (elapsed == 0)
        {
            // Without what it needs there is no chase, and nothing to have outrun.
            (_moving, _passed, _idle) = (false, 0, Needs.Length > 0 && !room.Player.Inventory.Collected(Needs));
            // The liquid is given its speed, toward the height and after the wait its room gives it.
            if (!_idle)
                liquid.HeadFor(liquid.HighSurface, StartSpeed, liquid.MoveDelay);
            return false;
        }

        if (_idle)
            return false;

        if (!_moving)
        {
            if (player > StartsMovingAt)
                return false;
            _moving = true;
            liquid.EndWait();
            return false;
        }

        if (_passed == Rises.Count)
            return true;
        Vector3I rise = Rises[_passed];
        if (player > rise.X)
            return false;
        if (liquid.Surface.Whole > rise.Y)
            liquid.PutAt(rise.Y);
        liquid.MoveSpeed = rise.Z / 256.0;
        _passed++;
        return false;
    }
}
