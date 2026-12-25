using Engine.Actors;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// Something that carries the player: a lift, a platform that takes them across, a vehicle. It takes the player when
/// they stand in its area, at once or when they ask, holds them at a place on itself, moves along a line at a pace,
/// and at the line's end lets them go or hands them to a way out. Left at its far end, it carries them back the
/// next time.
/// </summary>
/// <remarks>
/// A carrier that hands the player to a way out starts a ride that outlasts the room (<see cref="CarriedRide"/>), by
/// the name its <see cref="Ride"/> gives: the carrier of that name in the room reached begins at the far end of its
/// own line with the player on it, comes to its home, and lets them go there.
/// </remarks>
[ModOverridable]
public partial class Carrier : RoomObject
{
    /// <summary>How a carrier comes to take the player.</summary>
    public enum Taking
    {
        /// <summary>As soon as they stand in its area.</summary>
        StoodOn,

        /// <summary>When they stand in its area and press what it is asked by (<see cref="AskedBy"/>).</summary>
        Asked,
    }

    /// <summary>What a carrier is doing.</summary>
    public enum Doing
    {
        /// <summary>Waiting, at its home or at its line's far end.</summary>
        Waiting,

        /// <summary>Carrying the player along its line.</summary>
        Carrying,
    }

    /// <summary>The size of the area the player stands in to be taken, in pixels, about its place.</summary>
    [Export]
    public virtual Vector2I Size { get; set; } = new(32, 16);

    /// <summary>How it comes to take the player.</summary>
    [Export]
    public virtual Taking Takes { get; set; } = Taking.StoodOn;

    /// <summary>The action that asks it, by its name, where it takes the player when asked.</summary>
    [Export]
    public virtual string AskedBy { get; set; } = "up";

    /// <summary>Where the player's place is held, from the carrier's own, in pixels.</summary>
    [Export]
    public virtual Vector2I HoldsAt { get; set; }

    /// <summary>Its line: where its far end lies from its home, in pixels.</summary>
    [Export]
    public virtual Vector2I Travels { get; set; } = new(0, -64);

    /// <summary>How far it goes each update, in pixels.</summary>
    [Export]
    public virtual float Speed { get; set; } = 1;

    /// <summary>The way out it hands the player to at its line's far end; empty for one that lets them go there.</summary>
    [Export]
    public virtual NodePath Exit { get; set; } = new();

    /// <summary>The name of the ride it shares with the carrier in the room its way out leads to; empty for one that begins and ends no ride.</summary>
    [Export]
    public virtual string Ride { get; set; } = "";

    /// <summary>What it is doing.</summary>
    public virtual Doing Does { get; private set; }

    /// <summary>Whether it stands at its line's far end, and not at its home.</summary>
    public virtual bool IsAtFarEnd { get; private set; }

    /// <summary>The end of its line it began at, and the end it is on its way to.</summary>
    private PixelPosition _home, _goal;

    /// <summary>The area the player stands in to be taken.</summary>
    public virtual PixelRect Area => new(Position.X.Whole - Size.X / 2, Position.Y.Whole - Size.Y / 2, Size.X, Size.Y);

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        _home = Position;
        Does = Doing.Waiting;
        IsAtFarEnd = false;
        if (Ride.Length == 0 || !Room.Session.Service<CarriedRide>().Arrives(Ride))
            return;

        // The ride ends here: it begins at its far end with the player on it, and comes home.
        Position = FarEnd;
        IsAtFarEnd = true;
        Take(Room.Player);
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        Player player = Room.Player;
        if (Does == Doing.Waiting)
        {
            bool asked = Takes == Taking.StoodOn || player.Input.WasPressed(new GameAction(AskedBy));
            if (asked && player.State.InControl && player.IsOnGround && player.Reaches(Area))
                Take(player);
            return;
        }

        PixelOffset left = _goal - Position;
        PixelOffset by = Heading.Of(left).Velocity(Pixels.FromNumber(Speed)).OverOneUpdate;
        bool arrives = left.X.Abs() <= by.X.Abs() && left.Y.Abs() <= by.Y.Abs();
        Position = arrives ? _goal : Position + by;
        player.Position = Position + PixelOffset.FromWhole(HoldsAt.X, HoldsAt.Y);
        ShowPosition();
        if (!arrives)
            return;
        Does = Doing.Waiting;
        IsAtFarEnd = !IsAtFarEnd;
        if (IsAtFarEnd && !Exit.IsEmpty)
        {
            if (Ride.Length > 0)
                Room.Session.Service<CarriedRide>().Leave(Ride);
            Room.EnterExit(GetNode<RoomExit>(Exit));
            return;
        }

        player.Release();
    }

    /// <summary>Where its line's far end is.</summary>
    protected virtual PixelPosition FarEnd => _home + PixelOffset.FromWhole(Travels.X, Travels.Y);

    /// <summary>Takes hold of the player and sets off for the other end of its line.</summary>
    /// <param name="player">The player, who is held until it is there.</param>
    protected virtual void Take(Player player)
    {
        player.Hold();
        player.Position = Position + PixelOffset.FromWhole(HoldsAt.X, HoldsAt.Y);
        _goal = IsAtFarEnd ? _home : FarEnd;
        Does = Doing.Carrying;
    }
}
