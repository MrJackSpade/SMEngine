using Engine.Actors.Components;
using Engine.Collision;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A solid object with health that only certain damage wears down, or that opens when told to. It stands wherever
/// something must be got through and knows nothing about exits. Door caps, gates, shutters, breakable walls and the
/// shell around a held item are all barriers with different settings. It can be told to "open" and "close", and can
/// tell others when it opens.
/// </summary>
/// <remarks>
/// Its data may name the timelines that show it: "closed", "sealed" (while its condition holds it shut), "hurt"
/// (played once when a hit wears it down without opening it), "opening", "open" and "closing", and "sealing"
/// (played once as the room is entered while it is held shut, before "sealed"). One that a condition holds open
/// (<see cref="HeldOpenBy"/>) shows "held_open" over and over while it is held, and "let_go" once it is not, which
/// ends in its being shut. One with an "opening" timeline goes
/// on blocking until that has played. A look's steps may say how the barrier stands in the way from that step on:
/// "passable" and "blocking", and "solid_height:" with how many pixels down from its top its solid part reaches, for
/// one that comes down or goes up bit by bit; what the first step of "open" or "closed" says holds from the moment
/// that look is taken up. A step of "let_go" says where the barrier is shut ("shut"): until then it stands open
/// as it did while held. One the player has just come in through (<see cref="ClosesBehindEntry"/>) stands open as
/// the room is set up and plays "closing_behind", a step of which says where it is shut with no sound
/// ("shut_unheard") and another where its closing is heard ("close_sound"). Shut, one playing "closing" or "closing_behind"
/// stops what strikes it, and opens to no hit until the look is over. Any step of any look may ask for a sound
/// by its name ("sound:" and the name), as an enemy's may, once: the first step of a look it rests in as it is taken
/// up. Its data may also name its "open_sound", "close_sound", "hurt_sound" and "sealed_sound", and its
/// "refused_sound" for a hit of no kind that wears it down. One that opens when the player is
/// near (<see cref="OpensWhenNear"/>) rests in its "closed", "open" and "sealed" looks, none of which loops: it looks
/// how near the player is, and whether it is held shut, each time one of them has played through. One that is plain, having once been opened and remembered so, shows the timeline named with
/// "plain_" before each of those names where its data has one, and is opened by the kinds its data lists under
/// "plain_opened_by", or by any hit where it lists none: a red door's cap comes back as a blue one.
/// </remarks>
[ModOverridable]
public partial class Barrier : RoomObject, IHittable, ITakesLastHit, ICover, ITriggerTarget, Engine.Actors.Components.IDarkened, ISetInRock
{
    /// <inheritdoc/>
    public override BarrierValues Values => (BarrierValues)base.Values;

    /// <inheritdoc/>
    protected override BarrierValues NewValues() => new();

    /// <summary>What an open barrier does.</summary>
    public enum ComesBackWhen
    {
        /// <summary>It stays open.</summary>
        Never,

        /// <summary>It closes once the player has gone through and is clear of it.</summary>
        AfterPassing,

        /// <summary>It is closed again when its room is next set up.</summary>
        NextSetup,

        /// <summary>It never opens: a hit that would open it only tells whom it tells, every time. A switch.</summary>
        AtOnce,
    }

    /// <summary>How a barrier that was opened and remembered is set up afterwards.</summary>
    public enum RememberedAsWhat
    {
        /// <summary>Already open.</summary>
        Open,

        /// <summary>Closed, but as a plain barrier any hit opens and no condition holds shut.</summary>
        Plain,
    }

    /// <summary>The amount each accepted hit kind takes off, by the kind's name. A kind not listed does nothing.</summary>
    public virtual Dictionary<string, int> DamagedBy { get; protected set; } = [];

    /// <summary>The sound of a hit it does not take, by name; empty for none.</summary>
    public virtual string RefusedSound { get; protected set; } = "";

    /// <summary>A condition that holds the barrier shut while it is false; null when nothing does.</summary>
    [Export]
    public virtual Condition? HeldShutBy { get; set; }

    /// <summary>
    /// A condition that holds the barrier open while it is true, from the room's setting up on: it stands open,
    /// nothing remembered and no one told, showing its "held_open" look over and over. The condition is looked at
    /// each time that look has played through: no longer held, the barrier plays its "let_go" look, standing open
    /// still until a step of that shuts it. Null when nothing holds it open. A door's cap that does not shut behind
    /// the player until something has happened is held so.
    /// </summary>
    [Export]
    public virtual Condition? HeldOpenBy { get; set; }

    /// <summary>
    /// Whether one let go (<see cref="HeldOpenBy"/>) waits to be shut until the player is clear of where it stands, so
    /// that it never shuts on them.
    /// </summary>
    [Export]
    public virtual bool ShutsOnceClear { get; set; }

    /// <summary>What an open barrier does.</summary>
    [Export]
    public virtual ComesBackWhen ComesBack { get; set; } = ComesBackWhen.NextSetup;

    /// <summary>How the barrier is set up once it has been opened and remembered.</summary>
    [Export]
    public virtual RememberedAsWhat Remembered { get; set; }

    /// <summary>The fact that, once recorded, has it set up plain, as one opened and remembered so (<see cref="RememberedAsWhat.Plain"/>); empty for none.</summary>
    [Export]
    public virtual string PlainOnce { get; set; } = "";

    /// <summary>
    /// Makes it what the world's layout says stands at its exit, before it is set up: of that kind, held shut and open
    /// by nothing, and remembered plainly.
    /// </summary>
    /// <param name="dataFile">The kind's data file.</param>
    /// <param name="rememberedAs">What its opening is remembered as; empty for nothing.</param>
    /// <param name="plainOnce">What, once so, leaves it plain; empty for nothing.</param>
    public virtual void StandAsHead(string dataFile, string rememberedAs, string plainOnce)
    {
        (DataFile, RememberedAs, PlainOnce) = (dataFile, rememberedAs, plainOnce);
        (HeldShutBy, HeldOpenBy, Remembered) = (null, null, RememberedAsWhat.Plain);
    }

    /// <summary>Has it be there whenever its room is, before it is set up, whatever it was there by.</summary>
    public virtual void BeThereAlways() => PresentWhen = null;

    /// <summary>The things told when it opens.</summary>
    [Export]
    public virtual Godot.Collections.Array<NodePath> TellsWhenOpened { get; set; } = [];

    /// <summary>What they are told.</summary>
    [Export]
    public virtual string TellsWhat { get; set; } = "open";

    /// <summary>
    /// The entry point of its room whose use has it stand open as the room is set up and close behind the player:
    /// arriving there they have come through it, and it plays its "closing_behind" look, open and letting through
    /// until the step of that look that shuts it. One that is open anyway stays open. Empty for none.
    /// </summary>
    [Export]
    public virtual string ClosesBehindEntry { get; set; } = "";

    /// <summary>
    /// How near the player must come, in whole pixels both across and down from where it stands, for it to open by
    /// itself; it closes again once they are farther. Zero for one that does not. One held shut stays shut however
    /// near they are. It does not look on every update: it looks each time the look it rests in, shut, held shut or
    /// open, has played through, and the look that follows is played from that very update. As its room is set up it
    /// stands open and unseen; looking for the first time it stays so, or is shut at once with no closing shown, or,
    /// held shut, shows itself shutting.
    /// </summary>
    [Export]
    public virtual int OpensWhenNear { get; set; }

    /// <summary>
    /// Whether it is drawn nowhere, what lies about it showing in its place: it stands, answers hits and sounds as any does,
    /// as a door's cap the rock a room shows over its doorway covers.
    /// </summary>
    [Export]
    public virtual bool DrawnNowhere { get; set; }

    /// <summary>What it is doing, which is what it shows; none before it is in a room.</summary>
    private Engine.Actors.Components.StateMachine<Barrier>? _stage;

    /// <summary>What it has left before it opens; full again each time it is shut, and 1 while it is plain.</summary>
    private int _health;

    /// <summary>Whether it was set up plain, as one opened before and remembered so (<see cref="RememberedAsWhat.Plain"/>).</summary>
    private bool _plain;

    /// <summary>For one that closes once the player has gone through: whether they were in it, or touching it, on the update before.</summary>
    private bool _playerWasInside;

    /// <summary>The timelines its data names, one for each look it has.</summary>
    private TimelineSet _timelines = TimelineSet.None;

    /// <summary>What plays the look it shows now; null while it shows nothing.</summary>
    private TimelinePlayer? _showing;

    /// <summary>
    /// Whether it has ended a move to open or shut and has yet to show where the move ended through one whole update:
    /// it comes to rest only then, and until it does a toggle is lost on it (<see cref="TakeUp"/>).
    /// </summary>
    private bool _settling;

    /// <summary>Whether one that opens when the player is near has yet to look how near they are since its room was set up.</summary>
    private bool _appearing;

    /// <summary>Whether its solid part, done blocking, stands out the update it let go on (<see cref="LetThrough"/>).</summary>
    private bool _solidStandsOut;

    /// <summary>
    /// What it was last told while the room's objects were held still, which it takes up at the start of its first
    /// turn after (<see cref="Triggered"/>); null when it holds nothing told.
    /// </summary>
    private string? _toldWhileHeld;

    /// <summary>
    /// The damage that has come to it and has not yet been taken (<see cref="TakeLastHit"/>): of every hit since, or,
    /// where the game's barriers take only the last (<see cref="Core.PlayRules.BarrierTakesOnlyLastHit"/>), of the
    /// last alone, a later hit taking the place of an earlier one whatever either does. None when no hit waits.
    /// </summary>
    private int? _lastHit;

    /// <summary>The kinds of hit that open it once it is plain; none listed when any hit does.</summary>
    private readonly HashSet<HitKind> _plainOpenedBy = [];

    /// <summary>Whether the barrier is open.</summary>
    public virtual bool IsOpen { get; private set; }

    /// <summary>Whether the barrier is open and has finished showing itself opening.</summary>
    public virtual bool HasOpened => IsOpen && _stage?.Current is not Opening;

    /// <summary>Whether the barrier's solid part, where it stands, lies over any of <paramref name="area"/>, blocking just now or not.</summary>
    /// <param name="area">A part of the room, in its pixels, as what an item takes up or the player's body.</param>
    /// <returns>True where it lies over any of it.</returns>
    public virtual bool Covers(PixelRect area) => EntityNode.ColliderOf(this, ColliderRole.Solid) is { } solid && solid.RoomRect.Overlaps(area);

    /// <summary>Whether the barrier is held shut by its condition right now.</summary>
    public virtual bool IsSealed => !IsOpen && ConditionHoldsShut;

    /// <summary>Whether what of it gives off light gives none now: while it is held shut, unless its kind says otherwise.</summary>
    public virtual bool IsDark => IsSealed;

    /// <summary>
    /// Whether its condition would hold it shut right now, open or not. One set up plain, opened once and
    /// remembered, is held by no condition any more.
    /// </summary>
    protected virtual bool ConditionHoldsShut => !_plain && HeldShutBy is not null && !HeldShutBy.IsTrue(Room);

    /// <inheritdoc/>
    protected override void ReadValues(ContentLibrary content)
    {
        base.ReadValues(content);
        _timelines = TimelineSet.From(DataFile, Values.Timelines);
        _plainOpenedBy.Clear();
        _plainOpenedBy.UnionWith((Values.PlainOpenedBy ?? []).Select(kind => new HitKind(kind)));
        _reactions = Reactions.From(Values.Reactions);
        if (Values.DamagedBy is { } damagedBy)
            DamagedBy = new Dictionary<string, int>(damagedBy);
        RefusedSound = Values.RefusedSound;
    }

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        _health = Values.MaxHealth;
        IsOpen = false;
        _plain = false;
        _stage = new Engine.Actors.Components.StateMachine<Barrier>(this, new Unseen(showsOnFirstTurn: false));
        (_showing, _appearing, _toldWhileHeld, _lastHit, _settling) = (null, false, null, null, false);
        _solidWhole = EntityNode.ColliderOf(this, ColliderRole.Solid)?.Rect;
        SetSolid(true);
        Visible = !DrawnNowhere;
        if (IsRemembered)
        {
            if (Remembered == RememberedAsWhat.Open)
                StandOpen();
            else
            {
                _plain = true;
                _health = 1;
            }
        }

        if (PlainOnce.Length > 0 && Room.Progress.Has(PlainOnce))
            (_plain, _health) = (true, 1);

        // One its condition holds open stands open for now: it is not gone, and nothing is remembered or told.
        if (!IsOpen && HeldOpenBy is not null && HeldOpenBy.IsTrue(Room))
        {
            if (!_timelines.Has("held_open") || !_timelines.Has("let_go"))
                throw new InvalidOperationException($"The barrier \"{Name}\" is held open by a condition, and its data has no \"held_open\" and \"let_go\" looks to show it by.");
            IsOpen = true;
            SetSolid(false);
            Show("held_open");
            return;
        }

        // One the player has just come in through stands open, and closes behind them as its look says.
        if (!IsOpen && ClosesBehindEntry.Length > 0 && Room.Entry?.EntryPoint == ClosesBehindEntry)
        {
            if (!_timelines.Has("closing_behind"))
                throw new InvalidOperationException($"The barrier \"{Name}\" closes behind whoever comes in at \"{ClosesBehindEntry}\", and its data has no \"closing_behind\" look to show it by.");
            IsOpen = true;
            SetSolid(false);
            Show("closing_behind");
            return;
        }

        if (OpensWhenNear > 0)
        {
            foreach (string resting in (string[])["closed", "open", "sealed"])
            {
                if (resting == "sealed" && !_timelines.Has(resting))
                    continue;
                if (!_timelines.Has(resting) || _timelines.Get(resting).LoopsTo is not null)
                    throw new InvalidOperationException($"The barrier \"{Name}\" opens when the player is near, and looks about it each time its \"{resting}\" look has played through: its data must give that look, and it must not loop.");
            }

            // It stands open and unseen until it first looks about it.
            if (!IsOpen)
            {
                (IsOpen, _appearing) = (true, true);
                SetSolid(false);
                Show("open");
                return;
            }
        }

        // One that shows itself on its first turn stands aside, unseen, until then.
        if (!IsOpen && Values.ShownOnFirstTurn)
        {
            Stage.Of(this).ChangeTo(new Unseen(showsOnFirstTurn: true));
            SetSolid(false);
            foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
                visual.SetShown(false);
            return;
        }

        // One that is held shut as the room is entered may show itself shutting first.
        ShowAsItStands();
    }

    /// <summary>Shows the look it rests in as it stands: open, held shut (shutting first where it shows that), or closed.</summary>
    protected virtual void ShowAsItStands() => Show(IsOpen ? "open" : IsSealed ? _timelines.Has("sealing") ? "sealing" : "sealed" : "closed");

    /// <summary>
    /// What its data says of the hits that take no notice of it or that it swallows ("reactions", as an enemy's are
    /// written; <see cref="Reaction.Passes"/>, <see cref="Reaction.Swallows"/>). A barrier with none refuses or is
    /// worn by every hit that lands on it.
    /// </summary>
    private Reactions _reactions = Reactions.None;

    /// <summary>Whether hits of a side can land on it now: not the enemies', and none while it is open or not shown yet.</summary>
    /// <param name="side">Whose hit it is: the player's, the enemies' or the room's.</param>
    /// <returns>True where one can.</returns>
    public virtual bool IsHitBy(HitSide side) => side != HitSide.Enemies && !IsOpen && _stage?.Current is not Unseen { ShowsOnFirstTurn: true };

    /// <summary>Its blocks are the room's.</summary>
    public virtual bool IsOfTheRoom => true;

    /// <summary>Takes a hit that landed on it, which opens it, wears it down or does nothing, as its data says of the hit's kinds.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="part">The part of it the hit landed on.</param>
    /// <returns>What became of the hit.</returns>
    public virtual HitResult TakeHit(Hit hit, Collider part)
    {
        if (IsOpen)
            return HitResult.Ignored;

        // A hit its data's reactions let pass, or swallow, never comes to open it or be refused.
        Reaction reaction = _reactions.To(hit);
        if (reaction.Passes)
            return HitResult.Ignored;
        if (reaction.Swallows)
            return HitResult.Dud;

        // Shut and still closing, it stops what strikes it and nothing comes of it: it opens to a hit once it has closed, as the
        // cartridge's door, closing, looks for no shot until its closing is over.
        if (_stage?.Current is Closing or ClosingBehind)
            return HitResult.Absorbed;

        // Each hit that comes to it acts on it by a room object it raises, which takes one of the room's object places
        // until their next turn: with none free the hit is lost and the barrier untouched, sealed or not, and while the
        // room's objects are held still the places it takes stay held, as players see shots on a gate or a locked door
        // fill them then (#4108).
        if (!Room.ObjectPlaces.TakeForOneTurn())
            return HitResult.Absorbed;
        if (IsSealed)
        {
            Sound(Values.SealedSound);
            return HitResult.Absorbed;
        }

        // What the hit does waits until the hit is taken (TakeLastHit), and a later hit before then takes its place: a
        // refused one too, so that a door a great blast would open stays shut when another shot strikes it after
        // the blast (#4374). While the room's objects are held still it waits for their first turn after, so that no
        // door or gate opens until they are let go.
        int damage = !_plain ? DamageFrom(hit) : _plainOpenedBy.Count == 0 || hit.CarriesAny(_plainOpenedBy) ? 1 : 0;
        _lastHit = Room.Definition.PlayRules.BarrierTakesOnlyLastHit ? damage : Math.Max(0, _lastHit ?? 0) + Math.Max(0, damage);
        if (damage <= 0)
        {
            Sound(RefusedSound);
            return HitResult.Absorbed;
        }

        if (Room.HoldsStill(Stopped.Objects))
            return HitResult.Absorbed;
        return _health - damage > 0 ? HitResult.Hurt : HitResult.Destroyed;
    }

    /// <summary>
    /// Takes the last hit that came to it, if one waits: hurt by it, or opened once its health is gone. The room has it
    /// taken once the player's shots have all moved, before the player moves, and it takes one that came later as its
    /// own turn begins.
    /// </summary>
    public virtual void TakeLastHit()
    {
        if (_lastHit is > 0 and int damage && !IsOpen)
            TakeDamage(damage);
        _lastHit = null;
    }

    /// <summary>Takes <paramref name="damage"/> from the last hit that came to it: hurt by it, or opened once its health is gone.</summary>
    /// <param name="damage">How much of its health goes, above zero.</param>
    protected virtual void TakeDamage(int damage)
    {
        _health -= damage;
        if (_health > 0)
        {
            Sound(Values.HurtSound);
            Show("hurt");
            return;
        }

        Open();
    }

    /// <summary>
    /// Has the barrier stand open already, gone from the room, with no opening to show and nothing told or remembered:
    /// as one remembered open is set up, and as play begun in a room where it was opened before finds it.
    /// </summary>
    internal virtual void StandOpen()
    {
        IsOpen = true;
        SetSolid(false);
        Room.MarkGone(Name);
    }

    /// <summary>Opens the barrier: it stops blocking, is recorded as gone, and is remembered if it is one that is.</summary>
    public virtual void Open()
    {
        if (IsOpen)
            return;
        if (ComesBack == ComesBackWhen.AtOnce)
        {
            // A switch only tells, and is ready to be hit again.
            _health = Values.MaxHealth;
            Sound(Values.OpenSound);
            Tell();
            return;
        }

        IsOpen = true;
        _playerWasInside = false;
        Room.MarkGone(Name);
        Remember();
        Sound(Values.OpenSound);
        // One that shows itself opening goes on blocking until it has.
        if (_timelines.Has("opening"))
        {
            Show("opening");
        }
        else
        {
            SetSolid(false);
            Show("open");
        }

        Tell();
    }

    /// <summary>Tells everything it tells when it opens.</summary>
    protected virtual void Tell()
    {
        this.Tell(TellsWhenOpened, TellsWhat);
    }

    /// <summary>Closes the barrier at full strength.</summary>
    public virtual void Close()
    {
        if (!IsOpen)
            return;
        Shut();
        Show(_timelines.Has("closing") ? "closing" : "closed");
    }

    /// <summary>Shuts it where it stands, at full strength, whatever it goes on showing; its closing is heard unless <paramref name="heard"/> says not.</summary>
    /// <param name="heard">Whether its closing sound is asked for.</param>
    protected virtual void Shut(bool heard = true)
    {
        IsOpen = false;
        _health = _plain ? 1 : Values.MaxHealth;
        SetSolid(true);
        if (heard)
            Sound(Values.CloseSound);
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        // One yet to show itself does so as its first turn begins, and stands in the way from then on.
        if (_stage?.Current is Unseen { ShowsOnFirstTurn: true })
        {
            SetSolid(true);
            foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
                visual.SetShown(true);
            ShowAsItStands();
        }

        // What it was told while the room's objects were held still it takes up as its first turn after begins, and
        // the hits it took meanwhile.
        if (_toldWhileHeld is { } told)
        {
            _toldWhileHeld = null;
            TakeUp(told);
        }

        TakeLastHit();

        // A solid part left standing out the update it let go on is taken away as the next turn begins.
        if (_solidStandsOut)
            SetSolid(false);
        StepLook();

        if (Values.OpensAroundPlayer && !IsOpen && _stage?.Current is Closed && EntityNode.ColliderOf(this, ColliderRole.Solid) is { } around
            && around.RoomRect.Contains(Room.Player.Position.X.Whole, Room.Player.Position.Y.Whole))
        {
            Open();
        }

        // One that opens when the player is near closes by looking how near they are, as its looks play through.
        if (OpensWhenNear > 0)
            return;

        if (!IsOpen || ComesBack != ComesBackWhen.AfterPassing)
            return;
        Collider? solid = EntityNode.ColliderOf(this, ColliderRole.Solid);
        if (solid is null)
            return;
        bool inside = solid.RoomRect.OverlapsOrTouches(Room.Player.BodyRect);
        if (_playerWasInside && !inside)
            Close();
        _playerWasInside = inside;
    }

    /// <summary>Whether the player is nearer than <see cref="OpensWhenNear"/> both across and down, by the whole pixels each stands on.</summary>
    protected virtual bool PlayerIsNear =>
        Math.Abs(Room.Player.Position.X.Whole - Position.X.Whole) < OpensWhenNear &&
        Math.Abs(Room.Player.Position.Y.Whole - Position.Y.Whole) < OpensWhenNear;

    /// <summary>
    /// For one that opens when the player is near: goes on from a look that has played out, the look that follows
    /// played from this very update. Coming out of a look it rests in, it looks about it: shut, it opens if the
    /// player is near and nothing holds it shut; open, it closes if they are not near, or if it is held shut.
    /// </summary>
    protected virtual void FollowNearLook() => (Stage.Of(this).Current as Stage)?.FollowNear(this);

    /// <summary>
    /// What it is doing, which is also what it shows: each is named for its look. What follows a look that has played
    /// out, and what it does meanwhile, is the stage's to say; nothing reads a look's name to decide it.
    /// </summary>
    /// <param name="look">The name of the look it shows, without the "plain_" of a plain one; its data may have no timeline for it.</param>
    private abstract class Stage(string look) : Engine.Actors.Components.State<Barrier>
    {
        /// <summary>The name of the look it shows.</summary>
        public string Look => look;

        /// <summary>The stages of a barrier that is in a room.</summary>
        /// <param name="owner">The barrier.</param>
        /// <exception cref="InvalidOperationException">It is not in a room.</exception>
        public static Engine.Actors.Components.StateMachine<Barrier> Of(Barrier owner) =>
            owner._stage ?? throw new InvalidOperationException($"The barrier \"{owner.Name}\" is not in a room.");

        /// <summary>The stage of a look's name.</summary>
        /// <param name="look">The look's name; one the barrier itself gives no meaning is shown and nothing more.</param>
        public static Stage Showing(string look) => look switch
        {
            "closed" => new Closed(),
            "sealed" => new Sealed(),
            "sealing" => new Sealing(),
            "hurt" => new Hurt(),
            "opening" => new Opening(),
            "open" => new StandingOpen(),
            "closing" => new Closing(),
            "closing_behind" => new ClosingBehind(),
            "held_open" => new HeldOpen(),
            "let_go" => new LetGo(),
            _ => new Other(look),
        };

        /// <summary>Whether one that opens when the player is near goes on from it by looking about it (<see cref="FollowNear"/>), as its look has played through.</summary>
        protected virtual bool LooksAbout => false;

        /// <summary>Whether, shut, it changes between looking shut and looking held shut as its condition does.</summary>
        protected virtual bool ShowsItsHold => false;

        /// <summary>Goes on from its look, played out: nothing, for one it rests in.</summary>
        /// <param name="owner">The barrier.</param>
        protected virtual void Follow(Barrier owner)
        {
        }

        /// <summary>For one that opens when the player is near: goes on from its look, played out, the look that follows played from this very update.</summary>
        /// <param name="owner">The barrier.</param>
        public virtual void FollowNear(Barrier owner) => owner.Take(owner.IsSealed ? "sealed" : "closed");

        /// <inheritdoc/>
        public sealed override Engine.Actors.Components.State<Barrier> Step(Barrier owner)
        {
            TimelinePlayer showing = owner._showing ?? throw new InvalidOperationException($"The barrier \"{owner.Name}\" shows nothing to move on.");
            if (showing.IsOver && owner.OpensWhenNear > 0 && LooksAbout)
            {
                owner.FollowNearLook();
            }
            else if (showing.IsOver)
            {
                Follow(owner);
            }
            else if (!owner.WaitsToShut(showing))
            {
                // A look may say, step by step, how the barrier stands in the way meanwhile.
                owner.StandAs(showing.Step());
                if (owner.OpensWhenNear == 0 && ShowsItsHold)
                {
                    // Shut and held shut may look different, and it changes between them as its condition does. One
                    // that opens when the player is near looks at its condition as its looks play through.
                    string wanted = owner.IsSealed && owner._timelines.Has("sealed") ? "sealed" : "closed";
                    if (wanted != Look)
                        owner.Show(wanted);
                }
            }

            return Of(owner).Current;
        }
    }

    /// <summary>It has shown nothing yet since its room was set up.</summary>
    /// <param name="showsOnFirstTurn">Whether it is shut and has yet to show itself on its first turn (<see cref="Engine.Values.BarrierValues.ShownOnFirstTurn"/>), standing aside until then.</param>
    private sealed class Unseen(bool showsOnFirstTurn) : Stage("")
    {
        /// <summary>Whether it is shut and has yet to show itself on its first turn.</summary>
        public bool ShowsOnFirstTurn => showsOnFirstTurn;
    }

    /// <summary>It shows a look the barrier itself gives no meaning.</summary>
    /// <param name="look">The look's name.</param>
    private sealed class Other(string look) : Stage(look);

    /// <summary>Shut. One that opens when the player is near opens for them, where nothing holds it shut.</summary>
    private sealed class Closed() : Stage("closed")
    {
        /// <inheritdoc/>
        protected override bool LooksAbout => true;

        /// <inheritdoc/>
        protected override bool ShowsItsHold => true;

        /// <inheritdoc/>
        public override void FollowNear(Barrier owner)
        {
            if (!owner.PlayerIsNear || owner.IsSealed)
            {
                base.FollowNear(owner);
                return;
            }

            // It opens for now, not for good: nothing is remembered and nothing is told.
            owner.IsOpen = true;
            owner.Sound(owner.Values.OpenSound);
            if (owner._timelines.Has("opening"))
            {
                owner.Take("opening");
            }
            else
            {
                owner.LetThrough();
                owner.Take("open");
            }
        }
    }

    /// <summary>Shut, and held shut by its condition.</summary>
    private sealed class Sealed() : Stage("sealed")
    {
        /// <inheritdoc/>
        protected override bool LooksAbout => true;

        /// <inheritdoc/>
        protected override bool ShowsItsHold => true;
    }

    /// <summary>Showing itself being held shut.</summary>
    private sealed class Sealing() : Stage("sealing")
    {
        /// <inheritdoc/>
        protected override bool LooksAbout => true;

        /// <inheritdoc/>
        protected override void Follow(Barrier owner) => owner.Show(owner.IsSealed ? "sealed" : "closed");
    }

    /// <summary>Hurt by a hit that did not open it.</summary>
    private sealed class Hurt() : Stage("hurt")
    {
        /// <inheritdoc/>
        protected override void Follow(Barrier owner) => owner.Show(owner.IsSealed ? "sealed" : "closed");
    }

    /// <summary>Opening still: open, and in the way until that has played.</summary>
    private sealed class Opening() : Stage("opening")
    {
        /// <inheritdoc/>
        protected override bool LooksAbout => true;

        /// <inheritdoc/>
        protected override void Follow(Barrier owner)
        {
            owner.SetSolid(false);
            owner.Show("open");
            owner._settling = true;
        }

        /// <inheritdoc/>
        public override void FollowNear(Barrier owner)
        {
            owner.LetThrough();
            owner.Take("open");
        }
    }

    /// <summary>Open. One that opens when the player is near closes once they are not, or once it is held shut.</summary>
    private sealed class StandingOpen() : Stage("open")
    {
        /// <inheritdoc/>
        protected override bool LooksAbout => true;

        /// <inheritdoc/>
        public override void FollowNear(Barrier owner)
        {
            // Looking for the first time since its room was set up, it is shut at once; after that it shows
            // itself closing. Held shut, it shuts however near the player is, showing that where it can.
            bool first = owner._appearing;
            owner._appearing = false;
            if (owner.ConditionHoldsShut)
            {
                owner.Shut();
                owner.Take(owner._timelines.Has("sealing") ? "sealing" : "sealed");
            }
            else if (owner.PlayerIsNear)
            {
                owner.Take("open");
            }
            else
            {
                owner.Shut();
                owner.Take(!first && owner._timelines.Has("closing") ? "closing" : "closed");
            }
        }
    }

    /// <summary>Closing.</summary>
    private sealed class Closing() : Stage("closing")
    {
        /// <inheritdoc/>
        protected override bool LooksAbout => true;

        /// <inheritdoc/>
        protected override void Follow(Barrier owner)
        {
            owner.Show(owner.IsSealed ? "sealed" : "closed");
            owner._settling = true;
        }
    }

    /// <summary>Open behind the player who has just come in through it, and closing as its look says.</summary>
    private sealed class ClosingBehind() : Stage("closing_behind")
    {
        /// <inheritdoc/>
        protected override void Follow(Barrier owner) => owner.Show(owner.IsSealed ? "sealed" : "closed");
    }

    /// <summary>
    /// Held open by its condition, which is looked at each time the look has played through. Held still, the look plays
    /// again; let go, it plays the look that ends in its being shut. Either is played from that very update.
    /// </summary>
    private sealed class HeldOpen() : Stage("held_open")
    {
        /// <inheritdoc/>
        protected override void Follow(Barrier owner) => owner.Take(owner.HeldOpenBy is { } hold && hold.IsTrue(owner.Room) ? "held_open" : "let_go");
    }

    /// <summary>Let go by the condition that held it open: its look ends in its being shut.</summary>
    private sealed class LetGo() : Stage("let_go")
    {
        /// <inheritdoc/>
        protected override void Follow(Barrier owner) => owner.Show(owner.IsSealed ? "sealed" : "closed");
    }

    /// <summary>
    /// Stops standing in the way, having opened. Where the game's rules say so
    /// (<see cref="Core.PlayRules.BarrierAmongEnemiesStandsOutItsUpdate"/>), one that takes its turns with the enemies
    /// is counted on, as it was when the update opened, among what the player can run into: its solid part stands out
    /// the update, stopping the player once more, and is taken away as its next turn begins. Nothing else of it is met
    /// from now on.
    /// </summary>
    protected virtual void LetThrough()
    {
        if (!ActsWithEnemies || !Room.Definition.PlayRules.BarrierAmongEnemiesStandsOutItsUpdate)
        {
            SetSolid(false);
            return;
        }

        foreach (Collider collider in EntityNode.CollidersOf(this))
        {
            if (collider.Role != ColliderRole.Solid)
                collider.Enabled = false;
        }

        _solidStandsOut = true;
    }

    /// <summary>
    /// Told something, it takes it up at once; but told while the room's objects are held still, it takes it up as
    /// its first turn after begins, however long they are held, the last thing told standing: what it was told waits to
    /// be read until its own turn runs.
    /// </summary>
    /// <param name="what">"open", "close" or "toggle"; any other word is an error once it is taken up.</param>
    public virtual void Triggered(string what)
    {
        ArgumentNullException.ThrowIfNull(what);
        if (Room.HoldsStill(Stopped.Objects))
        {
            _toldWhileHeld = what;
            return;
        }

        TakeUp(what);
    }

    /// <summary>Does what it is told: opens, closes, or toggles between them.</summary>
    /// <param name="what">"open", "close" or "toggle", which is lost on one that has not come to rest.</param>
    /// <exception cref="ArgumentException">It is any other word.</exception>
    protected virtual void TakeUp(string what)
    {
        switch (what)
        {
            case "open":
                Open();
                break;
            case "toggle":
                // Told while it is still opening or closing, or before it has come to rest from either, it takes no
                // notice: it answers only at rest, the move's end shown through an update, and what tells it before
                // then is cleared as it rests.
                if (_settling || _stage?.Current is Opening or Closing && _showing is { IsOver: false })
                    break;
                if (IsOpen)
                    Close();
                else
                    Open();
                break;
            case "close":
                Close();
                break;
            default:
                throw new ArgumentException($"A barrier can be told to \"open\", \"close\" or \"toggle\", not \"{what}\".", nameof(what));
        }
    }

    /// <summary>How much a hit takes off: the most that any kind it carries takes off, or what any hit does.</summary>
    /// <param name="hit">What struck it, of which only the kinds count, not its own damage.</param>
    /// <returns>How much is taken off; none for a hit it does not answer.</returns>
    protected virtual int DamageFrom(Hit hit)
    {
        int most = 0;
        bool listed = false;
        foreach (HitKind kind in hit.Kinds)
        {
            if (!DamagedBy.TryGetValue(kind.Name, out int amount))
                continue;
            listed = true;
            most = Math.Max(most, amount);
        }

        return listed ? most : Values.AnyHit;
    }

    /// <summary>
    /// Moves what shows it on by one update, and goes on to what follows a look that has played out. A look gives
    /// way on the update after its last, as a frame of it gives way to the next: one that opens stops blocking then,
    /// and what follows shows from that update.
    /// </summary>
    protected virtual void StepLook()
    {
        if (_showing is null)
            return;

        // Where a move ended has been shown through an update once this one is played: it is at rest after it.
        bool restsAfterThis = _settling;

        Stage.Of(this).Step();

        if (_showing is not null)
        {
            foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
                visual.Show(_showing.Shown);
        }

        if (restsAfterThis)
            _settling = false;
    }

    /// <summary>Whether the next step of <paramref name="showing"/> would shut it, let go, on a player it is to wait for.</summary>
    /// <param name="showing">What plays its look, held where it is while this says so.</param>
    /// <returns>True while it is to wait.</returns>
    protected virtual bool WaitsToShut(TimelinePlayer showing) =>
        ShutsOnceClear && IsOpen && _stage?.Current is LetGo && showing.IsAtStepStart && showing.Current.Cues.Contains("shut") && Covers(Room.Player.BodyRect);

    /// <summary>Takes up the look of that name and plays its first update on this one.</summary>
    /// <param name="name">The look's name, as <see cref="Show"/> takes it.</param>
    protected virtual void Take(string name)
    {
        Show(name);
        if (_showing is not null)
            StandAs(_showing.Step());
    }

    /// <summary>Shows the timeline of that name, if its data has one; a look it has none for falls back to "closed" or shows nothing.</summary>
    /// <param name="name">The look, as "closed" or "opening"; a plain barrier's own timeline for it is found by this name too.</param>
    protected virtual void Show(string name)
    {
        // A plain one has its own timeline for a look, where its data gives one.
        string Named(string look) => _plain && _timelines.Has("plain_" + look) ? "plain_" + look : look;
        string shown = _timelines.Has(Named(name)) ? name : name is "sealed" or "hurt" && _timelines.Has(Named("closed")) ? "closed" : "";
        if (name == "open" && shown.Length == 0)
        {
            // With no look for being open it simply is not there.
            _showing = null;
            Stage.Of(this).ChangeTo(Stage.Showing(name));
            foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
                visual.Show("");
            return;
        }

        if (shown.Length == 0)
        {
            _showing = null;
            Stage.Of(this).ChangeTo(Stage.Showing(name));
            return;
        }

        _showing = new TimelinePlayer(_timelines.Get(Named(shown)));
        Stage.Of(this).ChangeTo(Stage.Showing(shown));
        foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
            visual.Show(_showing.Shown);

        // A look it rests in says how it stands from the moment it is taken up, and its first step's cues are then
        // behind it, so that none comes twice; one it moves through, as its steps come.
        if (shown is "open" or "closed")
        {
            IReadOnlyList<string> first = _showing.Current.Cues;
            StandAs(first);
            _showing = TimelinePlayer.Resuming(_showing.Timeline, 0, first.Count);
        }
    }

    /// <summary>
    /// Stands in the way as a look's step says: blocking or not; with its solid part so many pixels tall from its top
    /// ("solid_height:"); with only so many pixels at each end of its length solid and its middle letting through
    /// ("solid_ends:"), or whole again ("solid_whole"). A step may also shut it, and ask for its closing sound
    /// ("close_sound") or any sound by name ("sound:").
    /// </summary>
    /// <param name="cues">The cues of the step just reached, done in order; one it does not know is passed over.</param>
    protected virtual void StandAs(IEnumerable<string> cues)
    {
        const string height = "solid_height:", ends = "solid_ends:";
        foreach (string cue in cues)
        {
            // One let go is shut where its look says, and stands whole until a later cue says otherwise.
            if (cue is "shut" or "shut_unheard")
            {
                Shut(heard: cue == "shut");
                continue;
            }

            if (cue == "close_sound")
            {
                Sound(Values.CloseSound);
                continue;
            }

            if (cue.StartsWith("sound:", StringComparison.Ordinal))
            {
                Sound(cue["sound:".Length..]);
                continue;
            }

            // What shapes its solid part means nothing to one that has none.
            bool shapesSolid = cue is "passable" or "blocking" or "solid_whole"
                || cue.StartsWith(height, StringComparison.Ordinal) || cue.StartsWith(ends, StringComparison.Ordinal);
            if (!shapesSolid)
                throw Actors.Cue.Unknown(cue, $"The barrier \"{Name}\"");
            if (EntityNode.ColliderOf(this, ColliderRole.Solid) is not { } solid)
                continue;
            if (cue is "passable" or "blocking")
                solid.Enabled = cue == "blocking";
            else if (cue.StartsWith(height, StringComparison.Ordinal))
                solid.Size = new Vector2I(solid.Size.X, int.Parse(cue[height.Length..], System.Globalization.CultureInfo.InvariantCulture));
            else if (cue.StartsWith(ends, StringComparison.Ordinal))
                ShapeSolidEnds(int.Parse(cue[ends.Length..], System.Globalization.CultureInfo.InvariantCulture));
            else if (cue == "solid_whole")
                ShapeSolidEnds(0);
        }
    }

    /// <summary>Its solid part as its data sizes it, before any step of a look reshapes it.</summary>
    private PixelRect? _solidWhole;

    /// <summary>The second of its solid colliders, which is the far end of a solid part that is only its two ends.</summary>
    protected virtual Collider? FarSolid => EntityNode.CollidersOf(this).Where(collider => collider.Role == ColliderRole.Solid).Skip(1).FirstOrDefault();

    /// <summary>
    /// Makes its solid part only <paramref name="each"/> pixels at each end of its length, down it when it is taller
    /// than wide and along it otherwise, the middle letting through; or whole again for nought. The far end is a
    /// solid collider of its own, which a barrier that stands so must have.
    /// </summary>
    /// <param name="each">How many pixels long each end is; zero for a solid part that is whole.</param>
    protected virtual void ShapeSolidEnds(int each)
    {
        if (EntityNode.ColliderOf(this, ColliderRole.Solid) is not { } near || _solidWhole is not { } whole)
            return;
        Collider? far = FarSolid;
        if (each <= 0)
        {
            near.Rect = whole;
            if (far is not null)
                far.Enabled = false;
            return;
        }

        if (far is null)
            throw new InvalidOperationException($"The barrier \"{Name}\" is to be solid at its two ends only and has one solid collider.");
        bool tall = whole.Height >= whole.Width;
        near.Rect = tall ? new PixelRect(whole.Left, whole.Top, whole.Width, each) : new PixelRect(whole.Left, whole.Top, each, whole.Height);
        far.Rect = tall
            ? new PixelRect(whole.Left, whole.Bottom - each, whole.Width, each)
            : new PixelRect(whole.Right - each, whole.Top, each, whole.Height);
        far.Enabled = near.Enabled;
    }

    /// <summary>Turns the barrier's solid and its hurtboxes on or off together.</summary>
    /// <param name="solid">Whether it stands in the way, and can be hit, from now on.</param>
    protected virtual void SetSolid(bool solid)
    {
        _solidStandsOut = false;
        foreach (Collider collider in EntityNode.CollidersOf(this))
            collider.Enabled = solid;

        // One with a far end stands whole again, until a step of a look says otherwise.
        if (FarSolid is not null)
            ShapeSolidEnds(0);
    }
}
