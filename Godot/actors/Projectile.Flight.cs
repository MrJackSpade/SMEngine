using Engine.Content;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

public partial class Projectile
{
    /// <summary>The update's move, and what it meets: held still once shot down, waiting while launched, or on its way.</summary>
    /// <param name="room">The room it moves in, whose view it is taken out for leaving where its settings say so.</param>
    protected virtual void MoveForUpdate(Room room)
    {
        // Shot down, it holds still and only meets what is where it lies.
        if (IsShotDown)
        {
            Velocity = PixelVelocity.Zero;
            Travel(room);
            return;
        }

        // One that leads with its edge is tried against the terrain where it was launched, before it first moves.
        if (Age == 1 && _settings.MeetsTerrainBy == ProjectileTerrainBy.FrontEdge && MeetTerrainAtLaunch(room))
            return;

        if (Age <= _settings.LaunchDelayUpdates)
        {
            // It waits where it was launched, meeting whatever is there, before it sets off.
            PixelVelocity launched = Velocity;
            Velocity = PixelVelocity.Zero;
            Travel(room);
            if (HasEnded)
                return;
            Velocity = launched;
        }
        else
        {
            BeforeTravel(room);
            if (HasEnded)
                return;
            Steer(room);
            Travel(room);
            if (HasEnded)
                return;
            GainSpeed();
        }

        if (_settings.LastsUpdates > 0)
        {
            _left = _left.Stepped();
            if (_left.IsOver)
            {
                End(room);
                return;
            }
        }

        if (_settings.ViewMargin >= 0)
        {
            PixelRect view = room.PlayView;
            int margin = _settings.ViewMargin;
            int below = _settings.ViewMarginBelow >= 0 ? _settings.ViewMarginBelow : margin;
            var allowed = new PixelRect(view.Left - margin, view.Top - margin, view.Width + margin * 2, view.Height + margin + below);

            // It is its middle that must lie within the margin, however wide or tall it is.
            if (!allowed.Contains(Position.X.Whole, Position.Y.Whole))
                Leave(room);
        }
        else if (_settings.ViewMarginBelow >= 0)
        {
            // It may go anywhere but too far below the view, by its middle.
            PixelRect view = room.PlayView;
            if (Position.Y.Whole >= view.Top + view.Height + _settings.ViewMarginBelow)
                Leave(room);
        }
    }

    /// <summary>Called each update before the projectile changes speed and travels. A projectile of its own class acts here.</summary>
    /// <param name="room">The room it is in.</param>
    protected virtual void BeforeTravel(Room room)
    {
    }

    /// <summary>
    /// Whether the projectile's own class moves it (in <see cref="BeforeTravel"/>, as by
    /// <see cref="MoveAgainstTerrain"/>), so that its speed carries it nowhere of itself: it then only meets what is
    /// where its class left it. Its speed is still its speed, for whatever reads it.
    /// </summary>
    protected virtual bool MovesItself => false;

    /// <summary>Sets the way the projectile goes this update, for a motion that decides it before moving.</summary>
    /// <param name="room">The room whose nearest enemy, or whose player, one that homes goes toward.</param>
    protected virtual void Steer(Room room)
    {
        if (_settings.Course is { } course)
        {
            Velocity = course.SpeedFor(new CourseMoment(_flown, Position, Velocity, _launchedAt, _launchedWith, _launcher?.Position));
            _flown++;
        }

        switch (_settings.Motion)
        {
            case ProjectileMoves.Straight:
            case ProjectileMoves.Accelerating:
            case ProjectileMoves.Falling:
                break;
            case ProjectileMoves.Still:
                Velocity = PixelVelocity.Zero;
                break;
            case ProjectileMoves.Homing:
                PixelPosition target = Side == HitSide.Player ? NearestEnemy(room) ?? Position : room.Player.Position;
                Velocity = new PixelVelocity(Toward(Velocity.X, target.X - Position.X), Toward(Velocity.Y, target.Y - Position.Y));
                break;
            default:
                throw new InvalidOperationException($"Undefined projectile motion {_settings.Motion}.");
        }
    }

    /// <summary>
    /// Changes the projectile's speed once it has moved this update, for a motion that gains speed: it leaves at the
    /// speed it was launched with, and the change is felt from the next update.
    /// </summary>
    protected virtual void GainSpeed()
    {
        switch (_settings.Motion)
        {
            // One given another speed since goes on by that, not back to its heading.
            case ProjectileMoves.Accelerating when _heading is { } sent && Velocity == sent.Along.Velocity(sent.Speed):
                _heading = (sent.Along, Limit(sent.Speed + _settings.Acceleration));
                Velocity = sent.Along.Velocity(_heading.Value.Speed);
                break;
            case ProjectileMoves.Accelerating:
                Velocity = new PixelVelocity(Faster(Velocity.X, _fired.Across), Faster(Velocity.Y, _fired.Down));
                break;
            case ProjectileMoves.Falling:
                bool wasRising = Velocity.Y.IsNegative;
                // The limit is on how fast it falls; however fast it was thrown up, it rises as it was thrown.
                Pixels falling = Velocity.Y + _settings.Acceleration;
                if (!_settings.SpeedLimit.IsZero && falling > _settings.SpeedLimit)
                    falling = _settings.SpeedLimit;
                Velocity = Velocity.WithY(falling);
                if (wasRising && !Velocity.Y.IsNegative && _settings.FallingTimeline.Length > 0 && _visual is not null)
                    PlayTimeline(_settings.FallingTimeline);
                break;
        }
    }

    /// <summary>Moves the projectile for this update a pixel at a time, meeting terrain and targets as it goes.</summary>
    /// <param name="room">The room whose terrain and targets it meets.</param>
    protected virtual void Travel(Room room)
    {
        // One whose own class moves it goes nowhere here, and only meets what is where it lies.
        PixelOffset offset = MovesItself ? default : Velocity.OverOneUpdate;
        if (LeadsIntoTerrain)
        {
            TravelLeadingWithEdge(room, offset);
            return;
        }

        // A move of no whole pixel meets what is where it lies.
        PixelPosition target = Position + offset;
        if (target.X.Whole == Position.X.Whole && target.Y.Whole == Position.Y.Whole && !Arrive(room, Position))
            return;
        room.Mover.MoveAlong(BodyToMove(), offset, ThroughRoom(room));
    }

    /// <summary>
    /// How the room's mover moves a shot through the room: nothing stops it but what it meets itself at each pixel
    /// it comes to (<see cref="Arrive"/>), which says whether it carries on.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <returns>The options of the move, with where it stands now as where its next pixel is come to from.</returns>
    protected virtual MoveOptions ThroughRoom(Room room)
    {
        _movesIn = room;
        _cameFrom = Position;
        return _throughRoom ??= new MoveOptions
        {
            StoppedByTerrain = false, StoppedBySolids = false, LandsFlush = false,
            AtEachPixel = () =>
            {
                bool carriesOn = Arrive(_movesIn!, _cameFrom);
                _cameFrom = Position;
                return carriesOn;
            },
        };
    }

    /// <summary>The options of its moves through the room (<see cref="ThroughRoom"/>), once made.</summary>
    private MoveOptions? _throughRoom;

    /// <summary>The room the move under way is in.</summary>
    private Room? _movesIn;

    /// <summary>Where it stood before the pixel it has come to, in the move under way.</summary>
    private PixelPosition _cameFrom;

    /// <summary>
    /// Moves a projectile that meets terrain where each move ends: the whole of its move across, then, if nothing
    /// stopped it, the whole of its move down. Along each it meets solids and targets a pixel at a time, and the
    /// terrain once, by its leading edge or its middle, where the move ended.
    /// </summary>
    /// <param name="room">The room whose terrain and targets it meets.</param>
    /// <param name="offset">The update's whole move, across and down.</param>
    protected virtual void TravelLeadingWithEdge(Room room, PixelOffset offset)
    {
        if (offset.X.IsZero && offset.Y.IsZero)
        {
            // Holding still, it only meets what is where it lies.
            Arrive(room, Position);
            return;
        }

        if (!offset.X.IsZero && !MoveLeadingWithEdge(room, offset.X, across: true))
            return;
        if (!offset.Y.IsZero)
            MoveLeadingWithEdge(room, offset.Y, across: false);
    }

    /// <summary>Moves the projectile the whole of <paramref name="distance"/> along one axis and tries its leading edge there. Returns whether it carries on.</summary>
    /// <param name="room">The room whose terrain and targets it meets.</param>
    /// <param name="distance">How far; less than nothing for left or up.</param>
    /// <param name="across">Whether it moves across; otherwise down.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MoveLeadingWithEdge(Room room, Pixels distance, bool across)
    {
        PixelPosition from = Position;
        Pixels along = across ? from.X : from.Y;

        // A move of no whole pixel meets what is where it lies.
        if ((along + distance).Whole == along.Whole && !Arrive(room, Position))
            return false;
        Collider body = BodyToMove();
        MoveOptions options = ThroughRoom(room);
        if ((across ? room.Mover.MoveAcross(body, distance, options) : room.Mover.MoveDown(body, distance, options)).EndedWhenAsked)
            return false;
        bool carriesOn = _settings.MeetsTerrainBy switch
        {
            ProjectileTerrainBy.FrontEdge => !MeetTerrainWithEdge(room, across, backward: distance.IsNegative),
            ProjectileTerrainBy.Middle => !MeetTerrainAtMiddle(room),
            _ => !MeetTerrainWithSide(room, across, backward: distance.IsNegative, from),
        };
        OnMovedToMeetTerrain(room, across, distance);
        return carriesOn && !HasEnded;
    }

    /// <summary>
    /// Moves the projectile by <paramref name="distance"/>, across or down, and tries the side it then leads with
    /// against the terrain as one that meets terrain by its leading side is tried
    /// (<see cref="ProjectileTerrainBy.LeadingSide"/>): a move of no distance tries the side where it lies.
    /// Stopped, it rests against the tile on whole pixels, no further back than where it began; it does not end, its
    /// hit lands on nothing and nothing is told. What stands as part of the room stops the side as a tile of its
    /// terrain does: a way out of the room, a wall to all but the player who leaves by it, and a solid that stands
    /// as terrain, as a door's cap does. For a projectile whose own class moves it so and says what meeting terrain
    /// then does. Returns whether it was stopped.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for left or up.</param>
    /// <param name="across">Whether it moves across; otherwise down.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool MoveAgainstTerrain(Room room, Pixels distance, bool across)
    {
        ArgumentNullException.ThrowIfNull(room);
        Collider body = BodyToMove();
        return (across ? room.Mover.MoveAcross(body, distance, AgainstTerrain) : room.Mover.MoveDown(body, distance, AgainstTerrain)).Blocked;
    }

    /// <summary>
    /// What of the projectile the room's mover moves: a body shaped as its area is now
    /// (<see cref="Area"/>), which nothing else meets.
    /// </summary>
    /// <returns>The body, where the projectile stands.</returns>
    protected virtual Collider BodyToMove()
    {
        if (_body is null)
        {
            _body = new Collider { Name = "Body", Role = ColliderRole.Body };
            AddChild(_body);
        }

        _body.Rect = Area.MovedBy(-Position.X.Whole, -Position.Y.Whole);
        return _body;
    }

    /// <summary>
    /// Meets what is where the projectile has come to, a pixel on from <paramref name="previous"/> or the same place.
    /// Returns whether it carries on travelling this update.
    /// </summary>
    /// <param name="room">The room it is in.</param>
    /// <param name="previous">Where it stood before, which it is put back to by what stops it.</param>
    /// <returns>True while it carries on.</returns>
    protected virtual bool Arrive(Room room, PixelPosition previous)
    {
        PixelPosition next = Position;
        PixelRect area = Area;
        bool passes = _settings.MeetingTerrain is ProjectileTerrain.PassesThrough or ProjectileTerrain.PassesThroughAndHits;
        bool hitsTerrain = StrikesTerrainNow;

        // One that leads with its edge or its side meets the terrain where its move ends, not along the way.
        if (!LeadsIntoTerrain)
        {
            if (passes && hitsTerrain)
                room.Terrain.TakeHit(Hit, TerrainArea);

            if (!passes && TerrainStops(room))
                return StopAgainst(room, previous, next, hitsTerrain);
        }

        // A solid that stands as part of the room may be the very thing the shot is for, as a door's cap is. So what
        // is there is hit first, and only then does the solid stop the shot.
        // No other solid is a wall to a shot: it is solid to the player alone, and stops a shot only by what it does
        // when the shot hits it.
        // One that meets such things where its move ends, as it meets terrain, neither hits nor is stopped by them here.
        // Any other meets them by what of it meets terrain: its middle point alone, for one tried by its middle.
        PixelRect meetsStanding = TerrainArea;
        bool meetsSolid = !passes && !MeetsStandingThingsAtEnd && StandingSolidIn(room, meetsStanding);

        // An enemy's shot is not tried against what it harms as it moves: the room tries each where it stands once
        // all have moved. The player's shot meets what it comes upon as it moves, but for enemies and their shots:
        // each enemy tries the shots against itself in its own turn, and the room tries them against the enemies'
        // shots once all have moved. An enemy that takes its turn with the room's objects is a fitting of the room
        // and is met as the shot moves, as they are: it may lie within something of the room that stops the shot, as
        // the eye of a door that watches lies within the door, and the shot would be gone before that enemy's turn
        // came.
        if (!HarmsNow || Side == HitSide.Enemies)
            return !meetsSolid || StopAgainst(room, previous, next, hitsTerrain);
        // What belongs to the room is met as its blocks are, a thing that stands as part of it and an enemy that
        // takes its turn with its objects alike. Such an enemy is reached as the shot moves: by its body, by a shot
        // that leads with its edge, and by what of it meets terrain, by any other. A thing that stands as part of
        // the room is reached here only by a shot that does not meet such things where its moves end.
        // One that touches nothing of the room reaches none of them at all.
        bool byTerrainArea = _settings.MeetsTerrainBy != ProjectileTerrainBy.FrontEdge && _settings.MeetsRoomThings;
        if (!MeetTargets(room, area, target => target is not IMeetsShots { MetAsShotsMove: false } && !StandsAsPartOfRoom(target)
            && !((byTerrainArea || !_settings.MeetsRoomThings) && target is IMeetsShots)).CarriesOn)
        {
            return false;
        }

        if (byTerrainArea && !MeetTargets(
            room, meetsStanding, target => (!MeetsStandingThingsAtEnd && StandsAsPartOfRoom(target)) || target is IMeetsShots { MetAsShotsMove: true }).CarriesOn)
        {
            return false;
        }

        return !meetsSolid || StopAgainst(room, previous, next, hitsTerrain);
    }

    /// <summary>
    /// Moves the projectile across by <paramref name="distance"/> a pixel at a time, stopping short of terrain. For a
    /// projectile of its own class that moves itself and meets terrain its own way. Returns whether terrain stopped it.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for leftward.</param>
    /// <returns>True where terrain stopped it.</returns>
    protected virtual bool MoveAcrossMeetingTerrain(Room room, Pixels distance) => MoveShortOfTerrain(room, distance, across: true);

    /// <summary>
    /// Moves the projectile down by <paramref name="distance"/>, upward when negative, a pixel at a time, stopping short
    /// of terrain. Returns whether terrain stopped it.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for upward.</param>
    /// <returns>True where terrain stopped it.</returns>
    protected virtual bool MoveDownMeetingTerrain(Room room, Pixels distance) => MoveShortOfTerrain(room, distance, across: false);

    /// <summary>
    /// Moves the projectile along one axis until terrain is in the way, a solid that stands as part of the room
    /// (<see cref="StandingSolidIn"/>), or what is open to the player alone (<see cref="CollisionWorld.OpenToPlayerAloneOver"/>):
    /// a way out of the room, or the block an item holds. A doorway is a wall to every shot, so a shot that meets the
    /// room this way stops at a doorway as at the wall about it, whether its door is shut or open.
    /// </summary>
    /// <param name="room">The room it moves in.</param>
    /// <param name="distance">How far; less than nothing for left or up.</param>
    /// <param name="across">Whether it moves across; otherwise down.</param>
    /// <returns>Whether something stopped it short.</returns>
    protected virtual bool MoveShortOfTerrain(Room room, Pixels distance, bool across)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (_shortOfTerrain is null || !ReferenceEquals(_shortOfTerrain.PassesStandingOf, _launcher))
        {
            _shortOfTerrain = new MoveOptions
            {
                Slopes = SlopeTreatment.Wall, StoppedBySolids = false, StoppedByWaysOut = true, LandsFlush = false, PassesStandingOf = _launcher,
            };
        }

        Collider body = BodyToMove();
        if (!(across ? room.Mover.MoveAcross(body, distance, _shortOfTerrain) : room.Mover.MoveDown(body, distance, _shortOfTerrain)).Blocked)
            return false;

        // It rests against what stopped it, with nothing left over either way.
        Position = PixelPosition.FromWhole(Position.X.Whole, Position.Y.Whole);
        return true;
    }

    /// <summary>A speed along one axis, gained on the way it was fired along that axis, whichever way it now goes.</summary>
    /// <param name="speed">The speed, in pixels an update.</param>
    /// <param name="fired">The way it was fired along the axis: -1, 1, or 0 for an axis it was not fired along, whose speed stays.</param>
    /// <returns>The speed gained.</returns>
    protected virtual Pixels Faster(Pixels speed, int fired)
    {
        Pixels gain = _fired.Across != 0 && _fired.Down != 0 ? _settings.DiagonalAcceleration ?? _settings.Acceleration : _settings.Acceleration;
        return fired == 0 ? speed : Limit(fired < 0 ? speed - gain : speed + gain);
    }

    /// <summary>A speed along one axis, steered toward where its target lies along that axis.</summary>
    /// <param name="speed">The speed, in pixels an update.</param>
    /// <param name="toTarget">How far off the target is along the axis; less than nothing for left or up, and at nothing the speed is kept.</param>
    /// <returns>The speed after the steering.</returns>
    protected virtual Pixels Toward(Pixels speed, Pixels toTarget) =>
        toTarget.IsZero ? speed : Limit(toTarget.IsNegative ? speed - _settings.Acceleration : speed + _settings.Acceleration);

    /// <summary>A speed along one axis, held to the settings' limit.</summary>
    /// <param name="speed">The speed, in pixels an update, held as fast either way; a limit of nothing holds none.</param>
    /// <returns>The speed, no faster than the limit.</returns>
    protected virtual Pixels Limit(Pixels speed)
    {
        Pixels limit = _settings.SpeedLimit;
        if (limit.IsZero)
            return speed;
        return speed > limit ? limit : speed < -limit ? -limit : speed;
    }
}
