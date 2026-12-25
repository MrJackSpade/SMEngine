using Engine.Actors;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A platform: a solid that moves along a line and takes whoever stands on it along. What sets it off is a setting:
/// nothing at all, a time passing, the player coming near, being stood on, or being told. It goes to the far end of its
/// line at one pace, may rest there, and comes home at that pace or another, and may rest there before it goes again.
/// It has no health and nothing hits it: one that is hit, frozen or destroyed is an enemy.
/// </summary>
/// <remarks>
/// Its solid is its collider of that role. A lift that shuttles is one set off at once that rests at each end; a
/// crusher is one set off by the player coming near that goes fast and comes home slowly; a platform that sinks under
/// weight is one set off by being stood on that comes home when it is left (<see cref="ReturnsWhenLeft"/>). Told
/// "start" it sets off from whichever end it waits at, whatever else sets it off. It carries its rider in its own
/// turn: taking its turn with the enemies (<see cref="RoomObject.TurnsWithEnemies"/>), before the player has moved, what
/// it gives is part of the player's own move of that update; otherwise the player is moved at once.
/// </remarks>
[ModOverridable]
public partial class Platform : RoomObject, ITriggerTarget
{
    /// <summary>What sets a platform moving.</summary>
    public enum Beginning
    {
        /// <summary>Nothing: it moves at once.</summary>
        AtOnce,

        /// <summary>A set number of updates passing.</summary>
        AfterUpdates,

        /// <summary>The player coming within a set distance across.</summary>
        PlayerNear,

        /// <summary>The player standing on it.</summary>
        StoodOn,

        /// <summary>Being told "start", and nothing else.</summary>
        Told,
    }

    /// <summary>What a platform is doing.</summary>
    public enum Doing
    {
        /// <summary>Waiting at its home to be set off.</summary>
        Waiting,

        /// <summary>Going to the far end of its line.</summary>
        Going,

        /// <summary>At the far end.</summary>
        AtFarEnd,

        /// <summary>Coming home.</summary>
        Returning,

        /// <summary>At its home, resting before it waits again.</summary>
        RestingAtHome,
    }

    /// <summary>The word that sets it off.</summary>
    public const string Start = "start";

    /// <summary>What sets it moving.</summary>
    [Export]
    public virtual Beginning Begins { get; set; }

    /// <summary>For one set off by time, how many updates pass; for one that waits for the player, how near they must come, in pixels across.</summary>
    [Export]
    public virtual int BeginsAt { get; set; }

    /// <summary>How far, and which way, the far end of its line lies from its home, in pixels.</summary>
    [Export]
    public virtual Vector2I Travels { get; set; } = new(0, -32);

    /// <summary>How fast it goes, in pixels an update.</summary>
    [Export]
    public virtual double Speed { get; set; } = 1;

    /// <summary>How fast it comes home, in pixels an update; at the pace it goes, where this is nothing.</summary>
    [Export]
    public virtual double ReturnSpeed { get; set; }

    /// <summary>How many updates it rests at the far end before coming home; negative to stay there until told.</summary>
    [Export]
    public virtual int RestsAtFarEnd { get; set; } = -1;

    /// <summary>How many updates it rests at its home before it waits to be set off again; negative to stay there until told.</summary>
    [Export]
    public virtual int RestsAtHome { get; set; } = -1;

    /// <summary>Whether, on its way out or at the far end, it comes home as soon as no one stands on it.</summary>
    [Export]
    public virtual bool ReturnsWhenLeft { get; set; }

    /// <summary>How many pixels over its top a rider's feet may be while they still stand on it (<see cref="Riders.IsRidden"/>).</summary>
    [Export]
    public virtual int RiderReach { get; set; }

    /// <summary>What it is doing.</summary>
    public virtual Doing Does { get; private set; }

    /// <summary>The end of its line it was placed at.</summary>
    private PixelPosition _home;
    /// <summary>The updates left of its rest at an end of its line.</summary>
    private Countdown _wait;
    /// <summary>Whether its rest is one it stays in, going no further.</summary>
    private bool _stays;

    /// <summary>Whether the player stands on it.</summary>
    public virtual bool IsRidden => Riders.IsRidden(Solid, Room.Player, RiderReach);

    /// <summary>What it is stood on by; a platform with no solid collider is an error.</summary>
    protected virtual Collider Solid => EntityNode.ColliderOf(this, ColliderRole.Solid)
        ?? throw new InvalidOperationException($"The platform \"{Name}\" has no solid collider to be stood on.");

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        _home = Position;
        WaitAtHome();
    }

    /// <summary>Told a word by a trigger of the room, a rule or another thing of it.</summary>
    /// <param name="what">The word; one it does not know is an error.</param>
    public virtual void Triggered(string what)
    {
        if (what != Start)
            throw new InvalidOperationException($"The platform \"{Name}\" is told to \"{what}\", which it does not know.");
        if (Does is Doing.Waiting or Doing.RestingAtHome)
            Does = Doing.Going;
        else if (Does == Doing.AtFarEnd)
            Does = Doing.Returning;
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        switch (Does)
        {
            case Doing.Waiting:
                if (IsSetOff())
                    Does = Doing.Going;
                break;

            case Doing.Going:
                if (ReturnsWhenLeft && !IsRidden)
                    Does = Doing.Returning;
                else if (MoveToward(_home + PixelOffset.FromWhole(Travels.X, Travels.Y), Speed))
                    Rest(Doing.AtFarEnd, RestsAtFarEnd);
                break;

            case Doing.AtFarEnd:
                if (ReturnsWhenLeft ? !IsRidden : !_stays && Rested())
                    Does = Doing.Returning;
                break;

            case Doing.Returning:
                if (ReturnsWhenLeft && Begins == Beginning.StoodOn && IsRidden)
                    Does = Doing.Going;
                else if (MoveToward(_home, ReturnSpeed > 0 ? ReturnSpeed : Speed))
                    Rest(Doing.RestingAtHome, RestsAtHome);
                break;

            case Doing.RestingAtHome:
                if (!_stays && Rested())
                    WaitAtHome();
                break;

            default:
                throw new InvalidOperationException($"A platform has no step {Does}.");
        }
    }

    /// <summary>Waits at its home to be set off, counting from now where it is set off by time.</summary>
    protected virtual void WaitAtHome()
    {
        Does = Doing.Waiting;
        _wait = Countdown.Of(Begins == Beginning.AfterUpdates ? BeginsAt : 0);
    }

    /// <summary>Whether what sets it off has come.</summary>
    /// <returns>True once it has.</returns>
    protected virtual bool IsSetOff()
    {
        switch (Begins)
        {
            case Beginning.AtOnce:
                return true;
            case Beginning.AfterUpdates:
                return Rested();
            case Beginning.PlayerNear:
                return Math.Abs(Room.Player.Position.X.Whole - Position.X.Whole) < BeginsAt;
            case Beginning.StoodOn:
                return IsRidden;
            case Beginning.Told:
                return false;
            default:
                throw new InvalidOperationException($"A platform has no beginning {Begins}.");
        }
    }

    /// <summary>Begins a rest of <paramref name="updates"/> at an end of its line; a negative rest is one it stays in.</summary>
    /// <param name="at">Which rest it is, by the end it is at.</param>
    /// <param name="updates">How many updates it lasts; less than nothing for one it stays in.</param>
    protected virtual void Rest(Doing at, int updates)
    {
        Does = at;
        _stays = updates < 0;
        _wait = Countdown.Of(Math.Max(updates, 0));
    }

    /// <summary>Counts its wait down by one update, and returns whether it is over.</summary>
    /// <returns>True once it is over.</returns>
    protected virtual bool Rested()
    {
        _wait = _wait.Stepped();
        return _wait.IsOver;
    }

    /// <summary>
    /// Moves it one update's way toward <paramref name="goal"/> and returns whether it has arrived. Whoever stood on it
    /// before it moved goes with it by the whole pixels it moved.
    /// </summary>
    /// <param name="goal">Where it is going.</param>
    /// <param name="pace">How fast it goes, in pixels an update.</param>
    /// <returns>True once it has arrived.</returns>
    protected virtual bool MoveToward(PixelPosition goal, double pace)
    {
        bool ridden = IsRidden;
        PixelPosition before = Position;
        PixelOffset left = goal - Position;
        PixelOffset by = Heading.Of(left).Velocity(Pixels.FromNumber(pace)).OverOneUpdate;
        bool arrives = left.X.Abs() <= by.X.Abs() && left.Y.Abs() <= by.Y.Abs();
        Position = arrives ? goal : Position + by;
        if (ridden)
            Riders.Carry(Room.Player, PixelOffset.FromWhole(Position.X.Whole - before.X.Whole, Position.Y.Whole - before.Y.Whole));
        ShowPosition();
        return arrives;
    }
}
