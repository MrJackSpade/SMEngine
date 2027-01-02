using Engine.Actors;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Content;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A station: it holds the player while it works, then grants or records its result. What it does is a setting: save
/// the game, reveal the area's map, or refill listed inventory amounts. How the player comes to use it is another:
/// standing in it, or running against one of its sides. It may ask first, show itself working, and say when it is
/// done.
/// </summary>
/// <remarks>
/// A station the player runs against is solid: the solid collider of its scene is given the station's own area.
/// </remarks>
[ModOverridable]
public partial class Station : RoomObject, IShowsWork
{
    /// <summary>What a station does when it has finished working.</summary>
    public enum Does
    {
        /// <summary>It asks for the game to be saved, resuming at this station.</summary>
        Saves,

        /// <summary>It reveals the map of the room's area.</summary>
        RevealsMap,

        /// <summary>It fills the listed inventory amounts.</summary>
        Refills,
    }

    /// <summary>How the player comes to use a station.</summary>
    public enum Use
    {
        /// <summary>
        /// Standing still with their middle inside it. The station puts the player at the middle of its width and turns
        /// them to face out while it works. Used, it cannot be used again until the room is entered anew, nor when the
        /// room was entered at the place its saved games resume at. Refused, or after a save made without asking is
        /// left, stepping out of the station and back in is enough, unless the game has a no hold for the visit
        /// (<see cref="SaveEase.NoHoldsForVisit"/>).
        /// </summary>
        StandingIn,

        /// <summary>Running against its left or right side, facing it and aiming straight ahead.</summary>
        RunningAgainst,
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A refilling station's data file gives what it fills and whether it takes one who is full already; one with no
    /// data file fills nothing.
    /// </remarks>
    public override StationValues Values => (StationValues)base.Values;

    /// <inheritdoc/>
    protected override StationValues NewValues() => new();

    /// <inheritdoc/>
    /// <exception cref="ContentException">
    /// It names an amount to fill that is not written as an amount's name is, lower-case words joined by underscores,
    /// or one amount twice.
    /// </exception>
    protected override void ReadValues(ContentLibrary content)
    {
        base.ReadValues(content);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (string amount in Values.Refills)
        {
            if (!StationWords.AmountName().IsMatch(amount) || !named.Add(amount))
            {
                throw new ContentException(DataFile,
                    $"refills \"{amount}\": each amount it fills is named once, as an amount's name is written.");
            }
        }
    }

    /// <summary>What the station does.</summary>
    [Export]
    public virtual Does Kind { get; set; }

    /// <summary>How the player comes to use it.</summary>
    [Export]
    public virtual Use HowUsed { get; set; }

    /// <summary>
    /// Whether one who stands in it is taken on the update after the one they first stood plainly in it on, not on
    /// that update: for a station that is a floor their movement touches, and that answers the touch on its next
    /// turn. Read only by a station used by standing in it.
    /// </summary>
    [Export]
    public virtual bool TakesOnUpdateAfter { get; set; }

    /// <summary>The station's width and height, in pixels; its top-left is where it stands.</summary>
    [Export]
    public virtual Vector2I Size { get; set; } = new(32, 48);

    /// <summary>How many updates the station works for.</summary>
    [Export]
    public virtual int WorkUpdates { get; set; } = 60;

    /// <summary>
    /// For a station that saves, how many updates it works for in place of <see cref="WorkUpdates"/> where the game has
    /// its saves made fast.
    /// </summary>
    [Export]
    public virtual int FastSaveUpdates { get; set; } = 60;

    /// <summary>
    /// For a station that saves: the entry point of its room a game saved here resumes at. Empty for the station
    /// itself.
    /// </summary>
    [Export]
    public virtual string ResumesAt { get; set; } = "";

    /// <summary>The message that asks whether to use it, by name, answered yes or no; empty when it does not ask.</summary>
    [Export]
    public virtual string AsksFirst { get; set; } = "";

    /// <summary>The message shown once it has finished, by name; empty for none.</summary>
    [Export]
    public virtual string DoneMessage { get; set; } = "";

    /// <summary>How many updates that message stays up before it can be dismissed.</summary>
    [Export]
    public virtual int MessageHoldUpdates { get; set; }

    /// <summary>
    /// Whether the game pauses, on its pause screen, once that message has been dismissed. The station then keeps
    /// hold of the player until that pause has ended.
    /// </summary>
    [Export]
    public virtual bool PausesAfter { get; set; }

    /// <summary>
    /// For one that pauses the game, how many updates it waits before it does where its message is not shown
    /// (<see cref="Engine.Core.GameDefinition.ShowsDoneMessage"/>), keeping hold of the player meanwhile.
    /// </summary>
    [Export]
    public virtual int PauseWaitUpdates { get; set; }

    /// <summary>The data file of the timeline its visuals show at rest; empty for none.</summary>
    [Export(PropertyHint.File)]
    public virtual string RestTimeline { get; set; } = "";

    /// <summary>
    /// The data file of the timeline its visuals show while it works; empty for a station whose display at rest runs
    /// on unbroken through its work.
    /// </summary>
    [Export(PropertyHint.File)]
    public virtual string WorkingTimeline { get; set; } = "";

    /// <summary>
    /// The data file of the timeline its visuals show at rest once it has nothing more to do: a map station whose
    /// area's map is revealed. Empty for the one it shows at rest.
    /// </summary>
    [Export(PropertyHint.File)]
    public virtual string DoneTimeline { get; set; } = "";

    /// <summary>The data file of the timeline of an effect it leaves as it starts to work; empty for none.</summary>
    [Export(PropertyHint.File)]
    public virtual string WorkingEffect { get; set; } = "";

    /// <summary>
    /// The data file of the timeline of the effect it leaves instead when the player uses it from its right side;
    /// empty for the same one.
    /// </summary>
    [Export(PropertyHint.File)]
    public virtual string WorkingEffectOnRight { get; set; } = "";

    /// <summary>Where that effect is left, in pixels from where the station stands.</summary>
    [Export]
    public virtual Vector2I WorkingEffectAt { get; set; }

    /// <summary>
    /// Whether that effect holds one of the room's places for what its enemies launch and leave, and so is not left
    /// when none is free (<see cref="Room.Spawn(Node2D, IRoomEntity)"/>). It does not, unless the station says.
    /// </summary>
    [Export]
    public virtual bool WorkingEffectHoldsPlace { get; set; }

    /// <summary>The sound of it starting to work, by name; empty for none.</summary>
    [Export]
    public virtual string StartSound { get; set; } = "";

    /// <summary>
    /// The sound that cuts its start sound short, by name, asked for as its work ends before that sound would have: as
    /// a save made unasked is left, or a fast save is done (<see cref="SaveEase"/>). Empty for none.
    /// </summary>
    [Export]
    public virtual string StopSound { get; set; } = "";

    /// <summary>The sound of it finishing, by name; empty for none.</summary>
    [Export]
    public virtual string DoneSound { get; set; } = "";

    /// <summary>How many updates after it has finished that sound is asked for; none for the update it finishes on.</summary>
    [Export]
    public virtual int DoneSoundAfter { get; set; }

    /// <summary>How many updates after it has finished it takes no one: until it has come back to rest.</summary>
    [Export]
    public virtual int RestUpdates { get; set; }

    /// <summary>The updates left before the sound of its finishing is asked for; over when none is waiting.</summary>
    private Countdown _doneSoundWait = Countdown.Over;

    /// <summary>The updates left before it takes anyone again.</summary>
    private Countdown _resting = Countdown.Over;

    /// <summary>Whether its work was finished on its last update.</summary>
    private bool _finished;

    /// <summary>What it is doing: waiting to take someone, before its question, asking, at work, or about to pause the game; none before it is in a room.</summary>
    private Engine.Actors.Components.StateMachine<Station>? _stage;

    /// <summary>
    /// Whether one stood in has been used or refused since the room was set up, or the room was entered in it, so that it takes
    /// no one until the room is entered anew.
    /// </summary>
    private bool _usedThisVisit;

    /// <summary>
    /// Whether the player left a save made unasked and is still to step out of the station before it takes them again.
    /// </summary>
    private bool _toStepOut;

    /// <summary>
    /// Whether one who stands in it stood plainly in it on the update before: one that takes on the update after
    /// (<see cref="TakesOnUpdateAfter"/>) takes them then.
    /// </summary>
    private bool _stoodInLastUpdate;

    /// <summary>
    /// The side of a station run against that took hold of the player as their run met it, asking nothing first;
    /// its work begins on its own turn (<see cref="OnStep"/>). Null while it holds no one so.
    /// </summary>
    private Facing? _heldAt;
    /// <summary>
    /// Where a save's notice may still be up: whether the player has stepped out of the station since; null where
    /// no such notice is.
    /// </summary>
    private bool? _noticeUp;

    /// <summary>Whether its first update in the room is still to come: what it showed as the room was set up stands through that one.</summary>
    private bool _beforeFirstUpdate;

    /// <summary>How much of its work it has done, from 0 to 1; none while it is not working.</summary>
    public virtual float? WorkDone => _finished ? 1 : _stage?.Current is Working working ? 1 - working.Remaining / (float)working.Length : null;

    /// <summary>The region of the room the station covers.</summary>
    public virtual PixelRect Area => new(Position.X.Whole, Position.Y.Whole, Size.X, Size.Y);

    /// <summary>
    /// Has it take no one until its room is entered again, as one used, or resumed at, takes no one: for a room set up
    /// to stand as it stood elsewhere, where the player had already used it or resumed a game at it.
    /// </summary>
    public virtual void HoldForTheVisit() => _usedThisVisit = true;

    /// <summary>
    /// Whether the player's feet met its floor on this update, for a station that is a floor their movement touches
    /// (<see cref="TakesOnUpdateAfter"/>). Its floor is the block beneath it half its width back of where it stands: the
    /// cartridge's station is the block whose column holds the player's middle less half a block ($84:B5B7).
    /// <list type="bullet">
    /// <item>A player whose moves are tried where they end, as the cartridge's are (<see cref="WayTried.WhereItEnds"/>),
    /// meets it where the tile that stopped their move down is that block (<see cref="Player.TileStoodOn"/>): the
    /// cartridge tries the reaction only of the first block beneath them that their move down meets, the scan going from
    /// one side or the other by the update ($94:9775).</item>
    /// <item>One whose moves are tried at every pixel has no one tile that stopped them, and meets it where their body reaches
    /// over that block ($84:B5C8).</item>
    /// </list>
    /// </summary>
    /// <param name="player">Who stands in it.</param>
    /// <returns>Whether their feet met it.</returns>
    protected virtual bool FeetMetFloor(Player player) => player.BodyMoves.Tries == WayTried.WhereItEnds
        ? player.TileStoodOn is { } tile && tile.Left == Position.X.Whole - Size.X / 2 && tile.Top == Position.Y.Whole + Size.Y
        : player.BodyRect.Left < Position.X.Whole + Size.X / 2;

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        _stage = new Engine.Actors.Components.StateMachine<Station>(this, new Idle());
        _finished = false;
        (_noticeUp, _toStepOut) = (null, false);
        (_doneSoundWait, _resting) = (Countdown.Over, Countdown.Over);
        // A game that resumes at a station begins with the player standing in it.
        _usedThisVisit = HowUsed == Use.StandingIn && Room.Entry is { } entry && entry.EntryPoint == (ResumesAt.Length > 0 ? ResumesAt : Name);
        if (HowUsed == Use.RunningAgainst)
        {
            Collider solid = EntityNode.ColliderOf(this, ColliderRole.Solid)
                ?? throw new InvalidOperationException($"The station \"{Name}\" is run against, and its scene has no solid collider.");
            solid.Rect = new PixelRect(0, 0, Size.X, Size.Y);
        }

        ShowAtRest();
        _beforeFirstUpdate = true;
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        Player player = Room.Player;
        _finished = false;

        // Its first picture is the one its first update shows; its display moves on from the update after.
        if (_beforeFirstUpdate)
            _beforeFirstUpdate = false;
        else
            StepLookWithNoCues();

        // The sound of its finishing comes a set time after it, and until it is back at rest it takes no one.
        if (_doneSoundWait.IsRunning)
        {
            _doneSoundWait = _doneSoundWait.Stepped();
            if (_doneSoundWait.IsOver)
                Sound(DoneSound);
        }

        _resting = _resting.Stepped();
        _stage?.Step();
    }

    /// <summary>
    /// It holds no one at work: it waits for someone it has something to do for to stand in it or run against it, and
    /// takes them.
    /// </summary>
    private sealed class Idle : Engine.Actors.Components.State<Station>
    {
        /// <inheritdoc/>
        public override Engine.Actors.Components.State<Station> Step(Station owner)
        {
            Room room = owner.Room;
            Player player = room.Player;

            // One who steps out of a station whose notice is up and back in has it put away.
            if (owner._noticeUp is { } left)
            {
                bool inside = owner.Area.Contains(player.Position.X.Whole, player.Position.Y.Whole);
                if (left && inside)
                    room.DismissNotice(owner.DoneMessage);
                owner._noticeUp = left && inside ? null : left || !inside;
            }

            // One who left a save made unasked at a station run against has stepped out once no longer against it.
            if (owner.HowUsed == Use.RunningAgainst)
                owner._toStepOut &= owner.Beside(player);
            // Until it is back at rest it takes no one.
            if (owner._resting.IsRunning || !owner.CanBeUsed(player))
                return this;
            string effect;
            if (owner.HowUsed == Use.StandingIn)
            {
                // Only one who stands plainly is taken: not settling from a landing, and aiming straight ahead as they
                // moved, as a station that is a block their movement reaches in the pose they had then. It takes them on
                // that update, or on the update after where it answers the touch of its floor on its next turn.
                bool stoodBefore = owner._stoodInLastUpdate;
                bool inside = owner.Area.Contains(player.Position.X.Whole, player.Position.Y.Whole);
                // One who jumped out of a save is out only once they stand outside it, not while the jump carries them over it.
                owner._toStepOut &= inside || !player.IsOnGround;
                owner._stoodInLastUpdate = !owner._usedThisVisit && !owner._toStepOut && player.State is StandingState { StandsSettled: true }
                    && player.AimAsUpdateBegan == Aim.Forward && inside;
                // Taken on the update after, they are taken whatever that update's input has them do, where their feet
                // met its floor then: the cartridge's station block is touched by the standing movement made in the pose
                // they stood in, before the pose their input asks for is taken up ($90:A3CA, $91:EB88).
                bool taken = owner.TakesOnUpdateAfter ? stoodBefore && owner.FeetMetFloor(player) : owner._stoodInLastUpdate;
                if (!taken || owner._usedThisVisit)
                    return this;
                owner._stoodInLastUpdate = false;
                effect = owner.WorkingEffect;
            }
            else
            {
                // One that asks nothing first took hold of the player as their run met it (OnMeetPlayer).
                Facing? met = owner.Asks ? owner.SideRunAgainst(player) : owner._heldAt;
                owner._heldAt = null;
                if (met is not { } side)
                    return this;
                effect = side == Facing.Right && owner.WorkingEffectOnRight.Length > 0 ? owner.WorkingEffectOnRight : owner.WorkingEffect;
            }

            Engine.Actors.Components.StateMachine<Station> stage = owner._stage!;
            if (owner.Asks || owner.SkipsQuestion)
            {
                // One that does something with the player before it asks takes hold of them first, and plays its first
                // update of it on the update it took them; it asks on the update it is done.
                if (owner.HowUsed == Use.StandingIn && owner.PreludeFor(player) is { } first)
                {
                    owner.Hold(player);
                    if (first.Continues())
                        return new BeforeAsking(first, effect);
                    owner.AskOrBegin(effect, held: true);
                    return stage.Current;
                }

                // One run against that asks nothing took hold of the player as their run met it.
                owner.AskOrBegin(effect, held: !owner.Asks && owner.HowUsed == Use.RunningAgainst);
                return stage.Current;
            }

            if (owner.HowUsed == Use.StandingIn)
                owner.Hold(player);
            owner.BeginWork(effect);
            return stage.Current;
        }
    }

    /// <summary>What it does with the player it holds before it asks goes on until it is done, and then it asks.</summary>
    /// <param name="prelude">What it does with them.</param>
    /// <param name="effect">The effect its work leaves, kept from the update it took the player on.</param>
    private sealed class BeforeAsking(IStationPrelude prelude, string effect) : Engine.Actors.Components.State<Station>
    {
        /// <inheritdoc/>
        public override Engine.Actors.Components.State<Station> Step(Station owner)
        {
            if (prelude.Continues())
                return this;
            owner.AskOrBegin(effect, held: true);
            return owner._stage!.Current;
        }
    }

    /// <summary>Its question has been asked for and not yet answered: it is answered as it hands back, not on a turn of the station's.</summary>
    private sealed class Asking : Engine.Actors.Components.State<Station>
    {
        /// <inheritdoc/>
        public override Engine.Actors.Components.State<Station> Step(Station owner) => this;
    }

    /// <summary>At work, from its work's beginning until it has finished or been left.</summary>
    /// <param name="length">How many updates the work lasts in all.</param>
    /// <param name="unasked">Whether it saves as it ends, unasked, and may be left before then with nothing saved.</param>
    /// <param name="tellsInNotice">Whether that it is done is told in a notice play goes on under.</param>
    /// <param name="effect">The effect it left, put away where the work is cut short; it may have played out already. Null for none.</param>
    private sealed class Working(int length, bool unasked, bool tellsInNotice, Effect? effect) : Engine.Actors.Components.State<Station>
    {
        /// <summary>The updates of its work still to come.</summary>
        private Countdown _working = Countdown.Of(length);

        /// <summary>How many updates the work lasts in all, which how far along it is is told by (<see cref="WorkDone"/>).</summary>
        public int Length => length;

        /// <summary>The updates of its work still to come.</summary>
        public int Remaining => _working.Remaining;

        /// <summary>Whether it saves as it ends, unasked.</summary>
        public bool Unasked => unasked;

        /// <summary>The effect it left and has not put away; null for none.</summary>
        public Effect? Effect { get; private set; } = effect;

        /// <summary>Gives up the effect it left, for whoever puts it away.</summary>
        /// <returns>The effect; null for none.</returns>
        public Effect? TakeEffect()
        {
            Effect? left = Effect;
            Effect = null;
            return left;
        }

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<Station> Step(Station owner)
        {
            Room room = owner.Room;
            Player player = room.Player;
            if (unasked && owner.LeavesUnaskedSave(player))
            {
                // Nothing is saved: the station stops as it was, and takes the player again once they have stepped out
                // and back in.
                owner._toStepOut = true;
                owner.CutWorkShort();
                owner.ShowAtRest();
                if (player.State is UsingStationState)
                    player.Release();
                return new Idle();
            }

            _working = _working.Stepped();
            if (_working.IsRunning)
                return this;
            (owner._finished, owner._usedThisVisit) = (true, true);
            if (length < owner.WorkUpdates)
                owner.CutWorkShort();
            owner.Finish(player);
            owner.ShowAtRest();
            // The sound of its finishing comes a set time after it, and until it is back at rest it takes no one.
            if (owner.DoneSoundAfter > 0)
                owner._doneSoundWait = Countdown.Of(owner.DoneSoundAfter);
            else
                owner.Sound(owner.DoneSound);
            owner._resting = Countdown.Of(owner.RestUpdates);
            bool told = owner.DoneMessage.Length > 0 && room.Definition.ShowsDoneMessage(room.Session, owner.DoneMessage);
            // A save may say so in a notice play goes on under, not a message the player must dismiss.
            if (told && tellsInNotice)
            {
                room.RequestNotice(owner.DoneMessage);
                owner._noticeUp = false;
            }
            else if (told)
            {
                room.RequestMessage(owner.DoneMessage, holdUpdates: owner.MessageHoldUpdates);
            }

            // A station that pauses the game keeps hold of the player through the pause, and lets them go as it ends.
            // One a pause has let go of meanwhile is not taken from what they now do.
            if (owner.PausesAfter && !told && owner.PauseWaitUpdates > 0)
                return new BeforePausing(owner.PauseWaitUpdates);
            if (owner.PausesAfter)
                room.RequestPause(Engine.Core.PauseAsker.Room, whenOver: player.Release);
            else if (player.State is UsingStationState)
                player.Release();
            return new Idle();
        }
    }

    /// <summary>Its work is done, its message not shown, and it waits before it pauses the game.</summary>
    /// <param name="updates">How many updates it waits.</param>
    private sealed class BeforePausing(int updates) : Engine.Actors.Components.State<Station>
    {
        private Countdown _wait = Countdown.Of(updates);

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<Station> Step(Station owner)
        {
            _wait = _wait.Stepped();
            if (!_wait.IsOver)
                return this;
            owner.Room.RequestPause(Engine.Core.PauseAsker.Room, whenOver: owner.Room.Player.Release);
            return new Idle();
        }
    }

    /// <summary>
    /// What the station does with the player it has taken before it asks whether to be used, one update at a time:
    /// nothing, unless a station of the game says. It holds them through it.
    /// </summary>
    /// <param name="player">Who stands in it and is about to be held, as they stand.</param>
    /// <returns>What goes on until it is done, and only then the question; null for a station that asks at once.</returns>
    protected virtual IStationPrelude? PreludeFor(Player player) => null;

    /// <summary>
    /// Whether the station asks before it works: one that has a question, unless it saves and the game has its saves
    /// made without one (<see cref="SaveEase.NoPrompt"/>).
    /// </summary>
    protected virtual bool Asks => AsksFirst.Length > 0 && !Eases(SaveEase.NoPrompt);

    /// <summary>
    /// Whether the station has a question and the game has it skipped (<see cref="SaveEase.NoPrompt"/>).
    /// </summary>
    protected virtual bool SkipsQuestion => AsksFirst.Length > 0 && Eases(SaveEase.NoPrompt);

    /// <summary>
    /// Whether it saves, and the game eases its saves so now (<see cref="Engine.Core.GameDefinition.SaveEaseOf"/>).
    /// </summary>
    /// <param name="ease">One way a save may be eased, as that it is made without its question.</param>
    /// <returns>True where it does.</returns>
    protected virtual bool Eases(SaveEase ease) => Kind == Does.Saves && Room.Definition.SaveEaseOf(Room.Session).HasFlag(ease);

    /// <summary>
    /// Whether the player, held by a save made unasked, asks to leave it on this update: a press of left, right or
    /// jump. A held player plays nothing and so reads no input of their own; by the objects' turn the room has had them
    /// see this update's (<see cref="Player.SeeInput"/>).
    /// </summary>
    /// <param name="player">Who it holds, asked for the input they were shown on this update.</param>
    /// <returns>True where they ask to.</returns>
    protected virtual bool LeavesUnaskedSave(Player player)
    {
        GameInput input = player.InputBefore;
        return input.WasPressed(GameAction.Left) || input.WasPressed(GameAction.Right) || input.WasPressed(GameAction.Jump);
    }

    /// <summary>
    /// Asks first where it does; otherwise takes hold of the player, if it has not, and begins its work.
    /// </summary>
    /// <param name="effect">The data file of the effect its work is to leave; empty for none.</param>
    /// <param name="held">Whether it holds the player already.</param>
    protected virtual void AskOrBegin(string effect, bool held)
    {
        if (Asks)
        {
            Ask(effect, held);
            return;
        }

        if (!held)
            Hold(Room.Player);
        BeginWork(effect);
    }

    /// <summary>
    /// Ends what its work began before they would have ended on their own: puts away the effect its work showed, where
    /// it showed one and it is still shown, and cuts its start sound short (<see cref="StopSound"/>).
    /// </summary>
    protected virtual void CutWorkShort()
    {
        Sound(StopSound);
        if ((_stage?.Current as Working)?.TakeEffect() is { } effect && IsInstanceValid(effect) && !effect.IsQueuedForDeletion() && !Room.IsLeaving(effect))
            Room.Remove(effect);
    }

    /// <summary>
    /// Asks whether to be used. The answer is acted on as the question hands back, in the update that asked it and
    /// before the rest of that update is played: a yes takes hold of the player, if the station does not hold them
    /// already, and begins the work there; a no lets go of one it holds.
    /// </summary>
    /// <param name="effect">The data file of the effect its work is to leave after a yes; empty for none.</param>
    /// <param name="held">Whether it holds the player already, and so lets go of them after a no.</param>
    protected virtual void Ask(string effect, bool held)
    {
        _stage?.ChangeTo(new Asking());
        Room.RequestQuestion(AsksFirst, yes =>
        {
            _stage?.ChangeTo(new Idle());
            if (!yes)
            {
                // A no holds until the player steps out, or, where the game says, for the visit.
                if (Room.Definition.SaveEaseOf(Room.Session).HasFlag(SaveEase.NoHoldsForVisit))
                    _usedThisVisit = true;
                else
                    _toStepOut = true;
                if (held && Room.Player.State is UsingStationState)
                    Room.Player.Release();
                return;
            }

            if (!held)
                Hold(Room.Player);
            BeginWork(effect);
        });
    }

    /// <summary>
    /// A station run against that asks nothing first takes hold of the player as their run meets it, at once; its work
    /// waits for its own turn, and while the room's objects are held still that never comes, and they stay held.
    /// </summary>
    protected override void OnMeetPlayer()
    {
        if (HowUsed != Use.RunningAgainst || Asks || _toStepOut || _heldAt is not null || _stage?.Current is Working or Asking || _resting.Stepped().IsRunning)
            return;
        Player player = Room.Player;
        if (!CanBeUsed(player) || SideRunAgainst(player) is not { } side)
            return;
        Hold(player);
        _heldAt = side;
    }

    /// <summary>
    /// Which side of the station the player has run against, or null when they have not: on the ground, having
    /// moved through this update as one who has run into a wall (<see cref="Player.MovedAgainstWall"/>), facing the
    /// station and against it, aiming straight ahead.
    /// </summary>
    /// <param name="player">Who may have run into it, their move of this update made.</param>
    /// <returns>The side; none when they have not.</returns>
    protected virtual Facing? SideRunAgainst(Player player)
    {
        if (!player.MovedAgainstWall || player.Aim != Aim.Forward)
            return null;
        PixelRect area = Area, body = player.BodyRect;
        if (body.Bottom <= area.Top || area.Bottom <= body.Top)
            return null;
        if (body.Right == area.Left && player.Facing == Facing.Right)
            return Facing.Left;
        if (body.Left == area.Right && player.Facing == Facing.Left)
            return Facing.Right;
        return null;
    }

    /// <summary>Whether the player stands against either side of the station, whatever they do there.</summary>
    /// <param name="player">Whose body is looked at: whether its left or right edge meets the station's, level with it.</param>
    /// <returns>True while they do.</returns>
    protected virtual bool Beside(Player player)
    {
        PixelRect area = Area, body = player.BodyRect;
        return body.Bottom > area.Top && body.Top < area.Bottom && (body.Right == area.Left || body.Left == area.Right);
    }

    /// <summary>
    /// Takes hold of the player; one who stands in the station is put at the middle of its width, facing out. One who
    /// runs against it is held as they stood against it, and goes on so as they are let go.
    /// </summary>
    /// <param name="player">Who is to use it, put in the state of one using a station until they are let go.</param>
    protected virtual void Hold(Player player)
    {
        bool standsIn = HowUsed == Use.StandingIn;
        // Only the whole of their place across is moved, to its middle: what they had of a pixel is kept, across and down.
        if (standsIn)
            player.BeMovedTo(new PixelPosition(player.Position.X.WithWhole(Position.X.Whole + Size.X / 2), player.Position.Y));
        player.UseStation(facingOut: standsIn, overWhatTheyDo: !standsIn);
    }

    /// <summary>Begins its work: the save asked for, unless it is one made unasked, its working look and sound begun, and its effect left.</summary>
    /// <param name="effect">The data file of the effect's timeline; empty for none.</param>
    protected virtual void BeginWork(string effect)
    {
        // A save is made as the work begins, its question answered: what the work
        // then shows and sounds comes after it, and a game ended meanwhile is saved all the same.
        // One made unasked is saved as its work ends instead, so that a player who leaves before then saves nothing.
        bool unasked = SkipsQuestion, tellsInNotice = Eases(SaveEase.NoPause);
        if (Kind == Does.Saves && !unasked)
            RequestSave();
        int length = Eases(SaveEase.Fast) ? FastSaveUpdates : WorkUpdates;
        if (WorkingTimeline.Length > 0)
            Show(WorkingTimeline);
        Sound(StartSound);
        Effect? left = null;
        if (effect.Length > 0)
        {
            left = Effect.Of(FrameTimeline.Read(Room.Content, effect), Position + PixelOffset.FromWhole(WorkingEffectAt.X, WorkingEffectAt.Y),
                holdsPlace: WorkingEffectHoldsPlace);
            Room.Spawn(left);
        }

        _stage?.ChangeTo(new Working(length, unasked, tellsInNotice, left));
    }

    /// <summary>Asks for the game to be saved, to resume at this station or at the entry point it names.</summary>
    protected virtual void RequestSave() => Room.RequestSave(Room.SceneFilePath, ResumesAt.Length > 0 ? ResumesAt : Name);

    /// <summary>
    /// Whether the station has anything to do for the player: a refill station does nothing for one who is full,
    /// unless its data says it works for them all the same, and a map station nothing once its area's map is
    /// revealed.
    /// </summary>
    /// <param name="player">Who would use it, whose inventory says whether they are full.</param>
    /// <returns>True where it has something to do.</returns>
    protected virtual bool CanBeUsed(Player player) => Kind switch
    {
        Does.Refills => Values.WorksWhenFull || Values.Refills.Any(amount => !player.Inventory.IsFull(amount)),
        Does.RevealsMap => !MapIsRevealed,
        _ => true,
    };

    /// <summary>Whether the map of the area the room lies in has been revealed.</summary>
    protected virtual bool MapIsRevealed => Room.Place.Area.Length > 0 && Room.Progress.Has(StationWords.MapRevealedFact(Room.Place.Area));

    /// <summary>Shows the station at rest: as one with nothing more to do, where it has a look for that and it is so.</summary>
    protected virtual void ShowAtRest() =>
        Show(DoneTimeline.Length > 0 && Kind == Does.RevealsMap && MapIsRevealed ? DoneTimeline : RestTimeline);

    /// <summary>Grants or records the station's result.</summary>
    /// <param name="player">Who used it, whose inventory a refill fills.</param>
    protected virtual void Finish(Player player)
    {
        switch (Kind)
        {
            case Does.Saves:
                // Saved as its work began, unless it was made unasked.
                if (_stage?.Current is Working { Unasked: true })
                    RequestSave();
                break;
            case Does.RevealsMap:
                if (Room.Place.Area.Length == 0)
                    throw new InvalidOperationException($"The map station \"{Name}\" is in a room that is in no area.");
                Room.Progress.Record(StationWords.MapRevealedFact(Room.Place.Area));
                break;
            case Does.Refills:
                foreach (string amount in Values.Refills)
                    player.Inventory.Fill(amount);
                break;
            default:
                throw new InvalidOperationException($"Undefined station kind {Kind}.");
        }
    }

    /// <summary>Starts its visuals on a timeline; empty leaves them as they are.</summary>
    /// <param name="timeline">The timeline's data file, played from its start.</param>
    protected virtual void Show(string timeline)
    {
        if (timeline.Length == 0)
            return;
        ShowLook(FrameTimeline.Read(Room.Content, timeline));
    }
}
