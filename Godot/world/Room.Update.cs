using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Engine.World;

public partial class Room
{
    /// <summary>Whether the latest update held the room's surroundings still, which its liquid waits through the update after.</summary>
    private bool _surroundingsHeld;

    /// <summary>
    /// Plays one update of the room, in a fixed order: the opening, in which the liquid moves, the sequences and
    /// projectiles with a part in it play that part, and then the session services that open an update play
    /// theirs; the room's effects, all but those that step as the update ends, and the liquid's pictures; the first
    /// part of the player's
    /// update, in which their input is read and their weapons fire; the player's own shots; enemies; the rest of the
    /// player's update, in which they move; triggers and exits; each mod's own step, unless what the
    /// enemies launched is held still; every other projectile, pickups and the remains of the destroyed; room objects,
    /// the terrain, the room's sequences and the effects that step as the update ends, as its shaking does. Groups named in
    /// <paramref name="stopped"/> do not run; the services that open the update always do. What the player's state
    /// holds still as it is asked is held from then on, and what the player lets go of as they are asked runs from
    /// then on, unless the room's sequences hold it.
    /// </summary>
    /// <param name="input">The update's input.</param>
    /// <param name="stopped">The groups of things that do not run.</param>
    /// <param name="play">Whoever plays the room and settles what of the update is play's; null for a room stepped by itself.</param>
    /// <param name="opensStill">Whether the room's part of the opening waits though the room is not stopped: its liquid does not move.</param>
    public void Step(GameInput input, Stopped stopped = Stopped.Nothing, IRoomPlay? play = null, bool opensStill = false)
    {
        if (_suspended is not null)
            throw new InvalidOperationException($"The room \"{Name}\" was given a new update while one was still suspended for a message.");
        if (_enemiesToEnter.Count > 0)
            throw new InvalidOperationException($"The room \"{Name}\" is played while {_enemiesToEnter.Count} of its enemies, left to enter later, have not been brought in.");

        // A blow that stops play as it lands holds the player, the enemies, the shots, the objects and their pictures
        // for its few updates, beside whatever else is held.
        if (_briefStop.IsRunning)
        {
            _briefStop = _briefStop.Stepped();
            stopped |= HeldByABlow;
        }
        _play = play;
        _heldStill = stopped;
        _playedOn = Session.UpdateNumber;
        EnergySettled = EmptyEnergy.NotGone;
        _playerAtUpdateStart = Player.Position;
        // A projectile's part in the opening is played whatever is held still: what it does there is no shot's flight,
        // and goes on through held time as a blast already loosed goes on growing. The liquid's move in the opening is the
        // cartridge's at the end of the frame before, so it waits through the update after one that held the surroundings.
        bool surroundingsHeldBefore = _surroundingsHeld;
        _surroundingsHeld = stopped.HasFlag(Stopped.Surroundings);
        OpenUpdate(movesLiquid: !opensStill && !_surroundingsHeld && !surroundingsHeldBefore, opensProjectiles: true);

        SettleWhoTakesTurns();

        // The room's conditions play on before anyone acts, each unless its group is held still, and then the
        // liquid's pictures: one that is started or told something during an update first shows it in the next. A
        // kind that says it steps as the update ends waits until then.
        foreach (RoomEffect effect in _roomEffects)
        {
            if (effect is IStepsAsUpdateOpens opening && effect.IsActive && !stopped.HasFlag(effect.HeldBy))
                opening.StepAsUpdateOpens(this);
        }

        if (!stopped.HasFlag(Stopped.Surroundings))
            Liquid?.Step();

        if (!stopped.HasFlag(Stopped.Player))
        {
            Stopped heldByPlayer = Player.Stops;
            Player.BeginUpdate(Session.Schemes.CommandsOf(input));

            // A state that holds things still from the moment it is asked for holds them through the rest of this
            // update: what was played before the player was asked has been played. And what the player let go of as
            // they were asked is let go for the rest of it, unless the room's sequences hold it: what has played
            // already stays as it played.
            stopped |= Player.StopsAsAsked;
            stopped &= ~(heldByPlayer & ~Player.Stops & ~StoppedBySequences);
            _heldStill = stopped;
        }
        else
        {
            // Held, the player plays nothing; what moves them on this update is counted afresh all the same.
            Player.BeginUnplayedUpdate();
        }

        // Played or held still, the player has now read what they read of the update before: this one's input is seen.
        Player.SeeInput(input);

        // The player's shots move, and hit, before the enemies act; a shot fired this update among them.
        if (!stopped.HasFlag(Stopped.PlayerShots))
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile.Side == HitSide.Player && !_leaving.Contains(projectile))
                    projectile.Step();
            }

            // The barriers take the last hit the shots left each of them, unless the room's objects are held still.
            if (!stopped.HasFlag(Stopped.Objects))
            {
                foreach (ITakesLastHit struck in _objects.OfType<ITakesLastHit>().ToList())
                    struck.TakeLastHit();
            }

            // A shot of the player's that has been turned on them meets them now: it has moved this update, and they
            // stand where the last one left them.
            MeetPlayerWithOwnShots();
        }

        if (!stopped.HasFlag(Stopped.Enemies))
        {
            StepEnemyPass();
            AnimateEnemiesOutOfTurn();

            // What has been left to be seen takes its turn as the enemies' pass ends, and stands still when they do.
            // An effect left later in the update first takes a turn on the next.
            StepEffects();
        }
        else
        {
            // Held still, the enemies whose turn it would have been do nothing but count on the time they cannot be
            // hit for: the pass still goes through them while time is frozen, and counts that alone.
            foreach (Enemy enemy in _enemyPass.OfType<Enemy>().ToList())
            {
                if (_takingTurns.Contains(enemy) && !_leaving.Contains(enemy))
                    enemy.CountWhileHeldStill();
            }
        }

        // The pass is counted whether or not the enemies were held still through it.
        Session.CountEnemyPass();

        if (!stopped.HasFlag(Stopped.Player))
        {
            Player.FinishUpdate();
            if (Player.State.TriggerReach(Player) is { } reach)
            {
                var raised = new Dictionary<PixelRect, bool>();
                foreach (Trigger trigger in _triggers.ToList())
                    trigger.Step(this, reach, raised);
            }

            MeetExits();
        }

        // Mods' code steps once the player has moved and before the drops take their turns, so that a drop it moves is
        // taken where it now is on this same update (#4798).
        if (!stopped.HasFlag(Stopped.Launched))
        {
            StepModsCode();
            StepWhatEnemiesLaunched();
        }

        // What the player has done to the room's objects is found first, held still or not: the touch is found at
        // once, and what follows from it waits for the object's turn. Then the room's objects and the terrain's
        // changes, then its animations: each group unless it is held still.
        foreach (RoomObject roomObject in _objects.ToList())
        {
            if (!roomObject.ActsWithEnemies && !_leaving.Contains(roomObject))
                roomObject.MeetPlayer();
        }

        if (!stopped.HasFlag(Stopped.Objects))
        {
            ObjectPlaces.TakeTurn();
            StepObjects();
            foreach (PatchSequence change in _terrainChanges.ToList())
                change.Step(this);
            _terrainChanges.RemoveAll(change => change.IsOver);
        }

        if (!stopped.HasFlag(Stopped.Animations))
            Terrain.StepAnimations();
        if (!stopped.HasFlag(Stopped.Objects))
            Terrain.StepChanges();
        if (!stopped.HasFlag(Stopped.Animations))
        {
            foreach (Backdrop backdrop in _backdrops)
                backdrop.Step();
        }

        if (!stopped.HasFlag(Stopped.Objects))
            TakeWhatBroke();

        // A message asked for by now is shown before the update goes on: the rest of the update waits for it.
        if (Session.HasMessageWaiting)
        {
            _suspended = stopped;
            return;
        }

        FinishWhatWaited();
        Finish(stopped);
    }

    /// <summary>
    /// Tests the player against the room's exits, as each update does once the player has moved: an exit takes a
    /// player who reaches into it (<see cref="Player.Reaches"/>), by their body or by a move of it tried into the exit
    /// that something beside the exit stopped short, as a jump at a doorway that the wall under it stops. The exit
    /// they arrived by does not take them until their body has left it in control of themselves, and a state that
    /// meets no exits is taken by none. For whoever moves the player later in an update than their own movement.
    /// </summary>
    public void MeetExits()
    {
        PixelRect body = Player.BodyRect;
        if (_arrivedAt is not null && Player.State.InControl && !_arrivedAt.Area.Overlaps(body))
            _arrivedAt = null;
        if (Player.State.MeetsExits)
            ExitEntered ??= _exits.FirstOrDefault(exit => exit.IsEnteredByPress ? IsEnteredByPress(exit, body) : exit != _arrivedAt && Player.Reaches(exit.Area));
    }

    /// <summary>
    /// Whether the player enters <paramref name="exit"/>, one entered by a press (<see cref="RoomExit.EnteredBy"/>), on
    /// this update: they stand in it, in control and on the ground, and its action is newly pressed.
    /// </summary>
    /// <param name="exit">An exit entered by a press.</param>
    /// <param name="body">The player's body, in the room's pixels.</param>
    private bool IsEnteredByPress(RoomExit exit, PixelRect body) =>
        Player.State.InControl && Player.IsOnGround && exit.Area.Overlaps(body) && Player.Input.WasPressed(new GameAction(exit.EnteredBy));

    /// <summary>What the room's playing sequences hold still between them.</summary>
    public Stopped StoppedBySequences =>
        _sequences.Where(sequence => sequence.IsRunning).Aggregate(Stopped.Nothing, (all, sequence) => all | sequence.Stops);

    /// <summary>What was stopped in the update that is suspended for a message; null when none is.</summary>
    private Stopped? _suspended;

    /// <summary>Whoever plays the room on the update being played, if anyone does.</summary>
    private IRoomPlay? _play;

    /// <summary>What the update being played, or the last one played, holds still, as far as it has gone (<see cref="HoldsStill"/>).</summary>
    private Stopped _heldStill;

    /// <summary>
    /// Whether the update being played holds <paramref name="group"/> still from where it has got to, or the last
    /// update played did: for something told now that can act only in its group's turns.
    /// </summary>
    /// <param name="group">The group or groups asked about; of several, all must be held.</param>
    public bool HoldsStill(Stopped group) => (_heldStill & group) == group;

    /// <summary>The number of the session's update the room was last played on (<see cref="Step"/>); none before it was.</summary>
    private long _playedOn = -1;

    /// <summary>Whether the room was played on the session's update numbered <paramref name="update"/>, as play plays it, and not only kept on screen or stepped for a passage: what the look clock counts (<see cref="GameSession.PlayedUpdates"/>).</summary>
    /// <param name="update">The update, by the session's count (<see cref="GameSession.UpdateNumber"/>).</param>
    internal bool WasPlayedOn(long update) => _playedOn == update;

    /// <summary>What the update last played to its end settled about the player's energy running out.</summary>
    public EmptyEnergy EnergySettled { get; private set; }

    /// <summary>
    /// Whether the update last begun stopped after the room's objects because a message had been asked for: the rest
    /// of it, the shaking, the room's sequences, the effects, what leaves and arrives, and the view, has yet to be
    /// played.
    /// </summary>
    public bool UpdateIsSuspended => _suspended is not null;

    /// <summary>Plays the rest of the update that was suspended for a message.</summary>
    public void FinishSuspendedUpdate()
    {
        Stopped stopped = _suspended ?? throw new InvalidOperationException($"The room \"{Name}\" has no suspended update to finish.");
        _suspended = null;
        FinishWhatWaited();
        Finish(stopped);
    }

    /// <summary>What has asked to finish once this update's messages have been shown, in the order it asked.</summary>
    private readonly List<IFinishesAfterMessages> _finishing = [];

    /// <summary>
    /// Has something of the room finish what it began this update once every message asked for by the time the
    /// room's objects have played has been shown: as this same update goes on, before its end, whether a message was
    /// shown or none was asked for.
    /// </summary>
    /// <param name="who">What is to finish, asked once, on this update alone.</param>
    public void FinishAfterMessages(IFinishesAfterMessages who)
    {
        ArgumentNullException.ThrowIfNull(who);
        _finishing.Add(who);
    }

    /// <summary>Has each thing that asked to (<see cref="FinishAfterMessages"/>) finish now; one that asks again as it does so waits for the next update's.</summary>
    private void FinishWhatWaited()
    {
        IFinishesAfterMessages[] waited = [.. _finishing];
        _finishing.Clear();
        foreach (IFinishesAfterMessages one in waited)
            one.FinishAfterMessages();
    }

    /// <summary>The end of an update, after the room's objects and its terrain.</summary>
    /// <param name="stopped">What the update holds still, as it stood when its first half ended.</param>
    private void Finish(Stopped stopped)
    {
        // The enemies' shots are tried against the player only now, each once where it stands: all have moved, and
        // the room's objects have played. The player says first whether any is tried at all.
        // While the enemies themselves are held still, what they launched strikes no one, though it may go on moving;
        // held still itself, it still strikes where it stands.
        if (!stopped.HasFlag(Stopped.Enemies) && Player.BeginEnemyShots())
        {
            foreach (Projectile projectile in EnemyShotsInTurn())
            {
                if (!_leaving.Contains(projectile))
                    projectile.MeetTargetsWhereItStands();
            }

            Player.EndEnemyShots();
        }

        // Then the player's shots against the enemies' shots, each of the enemies' in turn against each of the
        // player's, whether or not any was tried against the player.
        if ((stopped & (Stopped.PlayerShots | Stopped.Enemies)) == 0 && !Player.IsDying)
        {
            List<Projectile> shots = PlayerShotsInPlaceOrder();
            foreach (Projectile enemyShot in EnemyShotsInTurn())
            {
                if (!_leaving.Contains(enemyShot))
                    enemyShot.MeetShots(shots.Where(shot => !_leaving.Contains(shot)));
            }
        }

        // Then whatever a projectile has left for the end of the update, and then whatever an enemy has.
        if (!stopped.HasFlag(Stopped.PlayerShots) && !Player.IsDying)
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile is IClosingStep closing && !_leaving.Contains(projectile))
                    closing.StepClosing(this);
            }
        }

        if (!stopped.HasFlag(Stopped.Enemies))
        {
            foreach (Enemy enemy in _enemies.ToList())
            {
                if (enemy is IClosingStep closing && !_leaving.Contains(enemy) && !enemy.IsAsleep && _takingTurns.Contains(enemy))
                    closing.StepClosing(this);
            }
        }

        // The view follows the player before the room's sequences play, so they see where it now is; the shaking
        // comes after them, once all that may start it has run.
        // A sequence that moves the player for the view to follow plays first.
        if (!stopped.HasFlag(Stopped.Surroundings))
        {
            foreach (RoomSequence sequence in _sequences)
            {
                if (sequence is IPlaysBeforeView)
                    sequence.Step(this);
            }
        }

        Follow(frozen: stopped.HasFlag(Stopped.Surroundings));

        // What the player does once the view has seen where they are, as a game may move its player after its scrolling:
        // the view follows from where it saw them on its next update.
        Player.StepAfterView();

        // Play's own part of the update that comes here: whatever lasts beyond the room plays its update.
        _play?.AfterView(this);
        foreach (RoomSequence sequence in _sequences)
        {
            // Held still, the room's sequences do not move on; each plays only what it keeps going through that.
            if (stopped.HasFlag(Stopped.Surroundings))
                sequence.StepHeld(this);
            else if (sequence is not IPlaysBeforeView)
                sequence.Step(this);
        }

        // Only now is a player with no energy left asked what follows: they die, unless the update has also taken
        // them into an exit or play says the update leads elsewhere, or are saved. Being saved forgets an exit
        // entered on this update; and the room does not shake on the update either begins.
        (bool mayDie, bool mayBeSaved) = _play?.EmptyEnergyTerms(this) ?? (true, true);
        EnergySettled = Player.SettleEmptyEnergy(mayDie && ExitEntered is null, mayBeSaved);
        bool energyGone = EnergySettled is EmptyEnergy.Saved or EmptyEnergy.Dying;
        if (EnergySettled == EmptyEnergy.Saved)
            ExitEntered = null;
        // Held still, the room is shown still: a shake neither counts on nor throws anything on such an update.
        _shownStill = stopped.HasFlag(Stopped.Surroundings);
        bool shakesEnemies = false, throwsRock = false;
        if (!energyGone)
        {
            foreach (RoomEffect effect in _roomEffects)
            {
                if (effect is not IStepsAsUpdateEnds closing || stopped.HasFlag(effect.HeldBy))
                    continue;

                // A shake with updates left throws the room on this step of it.
                if (closing is IThrowsRoom { IsShaking: true } shake)
                {
                    shakesEnemies |= shake.ThrowsThings;
                    throwsRock |= shake.ThrowsTiles;
                }

                if (effect.IsActive)
                    closing.StepAsUpdateEnds(this);
            }
        }

        StepSpoken();
        SettleLayers();
        RemoveLeaving();
        CountArriving(counts: !stopped.HasFlag(Stopped.Launched));
        MarkExplored();
        _launchedHidden = stopped.HasFlag(Stopped.Launched);
        ShowAll();

        // A shake that reaches what the enemies have launched does not throw the enemies: it starts the own shake of
        // each that took its turn over, once they have been shown, so that they are shown shaken from the next update
        // and for their shake's length after the room's last. One set in the room's rock (a carved block that wakes,
        // ISetInRock) is thrown with the rock by a shake that throws it, and takes no shake of its own as well: the two
        // together cancelled across, and it shook up and down alone, then sideways alone once the rock was still
        // (#4402).
        if (shakesEnemies)
        {
            foreach (Enemy enemy in _takingTurns.Where(enemy => !(throwsRock && enemy is ISetInRock)))
                enemy.ShakeFor(Session.Definition.PlayRules.ShakenEnemyShows);
        }
    }

    /// <summary>
    /// Opens an update of the room without playing it: the liquid moves and the sequences and projectiles with a part
    /// in the opening play that part, unless told not to, and then the session's services that open an update play
    /// theirs, unless told that the session's update is not opening. <see cref="Step"/> opens its own update; this
    /// is for a mode that plays only some of a room's update, as a passage between rooms does.
    /// </summary>
    /// <param name="movesLiquid">Whether the liquid moves and the sequences play their part.</param>
    /// <param name="opensProjectiles">Whether the projectiles with a part in the opening play it.</param>
    /// <param name="opensSession">Whether the session's services that open an update play theirs.</param>
    public void OpenUpdate(bool movesLiquid = true, bool opensProjectiles = true, bool opensSession = true)
    {
        if (movesLiquid)
        {
            if (Liquid is { } liquid)
            {
                // Its first move after the room is set up only begins its motion, and is told to no one.
                if (liquid.Move())
                {
                    foreach (ILiquidWatcher watcher in Session.Services.All.OfType<ILiquidWatcher>())
                        watcher.LiquidMoved(Session, liquid);
                }
            }

            foreach (RoomSequence sequence in _sequences)
                sequence.OpenUpdate(this);
        }

        if (opensProjectiles)
        {
            foreach (Projectile projectile in _projectiles.ToList())
            {
                if (projectile is IOpeningStep opening && !_leaving.Contains(projectile))
                    opening.StepOpening(this);
            }
        }

        if (opensSession)
            Session.OpenUpdate();
    }

    /// <summary>
    /// Plays the parts of an update a passage between rooms asks for, with the player and the view left where they
    /// are: the terrain's own changes, the enemies, the enemies' projectiles, the room's objects, each only when
    /// asked. The effects go on with the enemies, and those that hold a place with the enemies' projectiles. What
    /// left or arrived is settled and everything is shown where it stands. What the player holds still
    /// (<see cref="Player.Stops"/>) is held through the passage too: the terrain's changes and the objects with the
    /// room's objects, its moving tiles with its animations, and the enemies' projectiles with what they launch.
    /// </summary>
    /// <param name="terrain">Whether the terrain's changes and moving tiles, the backdrops and the sequences' blocks play.</param>
    /// <param name="enemies">Whether the enemies take their turns, and the effects that hold no place.</param>
    /// <param name="enemyProjectiles">Whether the enemies' shots play, and the effects that hold a place among them.</param>
    /// <param name="objects">Whether the room's objects play.</param>
    public void StepForTransition(bool terrain = false, bool enemies = false, bool enemyProjectiles = false, bool objects = false)
    {
        Stopped held = Player.Stops;
        bool animates = terrain && !held.HasFlag(Stopped.Animations), changes = terrain && !held.HasFlag(Stopped.Objects);
        if (animates)
        {
            Terrain.StepAnimations();
        }

        if (changes)
            Terrain.StepChanges();
        if (animates)
        {
            foreach (Backdrop backdrop in _backdrops)
                backdrop.Step();
            foreach (RoomSequence sequence in _sequences)
                sequence.StepBlocks(this);
        }

        if (changes)
            TakeWhatBroke();

        if (enemies)
        {
            // Through a door the list of who takes a turn is made as the pass begins.
            SettleWhoTakesTurns();
            StepEnemyPass();
            Session.CountEnemyPass();
        }

        bool launches = enemyProjectiles && !held.HasFlag(Stopped.Launched);
        if (launches)
            StepWhatEnemiesLaunched(shotsOnly: true);

        // What has been left to be seen plays on with the enemies; an effect that holds one of the places of what
        // the enemies launch has had its turn among their projectiles.
        if (enemies)
            StepEffects();

        if (objects && !held.HasFlag(Stopped.Objects))
            StepObjects();
        SettleLayers();
        RemoveLeaving();
        CountArriving(counts: launches);
        _launchedHidden = held.HasFlag(Stopped.Launched);
        ShowAll();
    }

    /// <summary>
    /// The effects that hold no place take their turns, in the order they were left. One that holds a place takes
    /// its turn in the order of the places, with everything else that holds one.
    /// </summary>
    private void StepEffects()
    {
        foreach (Effect effect in _effects.ToList())
        {
            if (!effect.HoldsPlace && !_leaving.Contains(effect))
                effect.Step();
        }
    }

    /// <summary>
    /// Has each enemy that took no turn but is in sight on the display play its timeline for the look alone, so a
    /// display wider than the camera's view shows it moving as it would, not pinned in one picture: nothing of play
    /// changes (<see cref="Enemy.AnimateOutOfTurn"/>).
    /// </summary>
    private void AnimateEnemiesOutOfTurn()
    {
        PixelRect shown = Session.Shown.RectOf(Session.Camera);
        int margin = Session.Camera.Screen / 4;
        foreach (Enemy enemy in _enemies)
        {
            int x = enemy.Position.X.Whole, y = enemy.Position.Y.Whole;
            if (!_takingTurns.Contains(enemy) && !_leaving.Contains(enemy)
                && x >= shown.Left - margin && x < shown.Right + margin && y >= shown.Top - margin && y < shown.Bottom + margin)
                enemy.AnimateOutOfTurn();
        }
    }

    /// <summary>
    /// The enemies' pass: each enemy settled to take a turn on this update takes it (<see cref="SettleWhoTakesTurns"/>), and
    /// each object that acts with the enemies, all in the order of their ranks. One that acts with the room's objects waits
    /// for theirs.
    /// </summary>
    private void StepEnemyPass()
    {
        foreach (IRoomEntity entity in _enemyPass.ToList())
        {
            if (_leaving.Contains(entity))
                continue;
            if (entity is Enemy enemy)
            {
                // One that acts with the room's objects takes its turn with them.
                if (!enemy.ActsWithObjects && _takingTurns.Contains(enemy))
                    enemy.Step();
            }
            else
            {
                // An object that takes its turn only in view takes none outside the window, as an enemy does not.
                var roomObject = (RoomObject)entity;
                if (!roomObject.TurnsOnlyInView || _objectsInView.Contains(roomObject))
                    roomObject.Step();
            }
        }
    }

    /// <summary>
    /// What the enemies have launched and left takes its turns: first every projectile not the player's that holds no
    /// place, in the order launched, and then whatever holds a place, their shots, the remains of the destroyed, the
    /// pickups and the effects left to hold one, in the order of the places. What takes the place of something that
    /// has just had its turn, as a pickup takes that of the remains that leave it, waits for the next update.
    /// </summary>
    /// <param name="shotsOnly">Whether only the projectiles, and the effects that hold a place as they do, take a turn.</param>
    private void StepWhatEnemiesLaunched(bool shotsOnly = false)
    {
        // What took a place over since the last turns were taken has waited its update.
        _takenOver.Clear();
        var turned = new HashSet<IRoomEntity>();
        _launched.TakeTurns(TakeTurn);
        _uncounted.TakeTurns(TakeTurn);

        void TakeTurn(IRoomEntity thing)
        {
            if (_leaving.Contains(thing) || _takenOver.Contains(thing) || !turned.Add(thing))
                return;
            switch (thing)
            {
                case Projectile projectile:
                    projectile.Step();
                    break;
                case Pickup pickup when !shotsOnly:
                    pickup.Step();
                    break;
                case Remains remains when !shotsOnly:
                    remains.Step();
                    break;
                case Effect effect:
                    effect.Step();
                    break;
            }
        }

        _takenOver.Clear();
        JoinArrived();
    }

    /// <summary>The room's objects take their turns, all but those that act with the enemies.</summary>
    private void StepObjects()
    {
        foreach (RoomObject roomObject in _objects.ToList())
        {
            if (!roomObject.ActsWithEnemies && !_leaving.Contains(roomObject))
                roomObject.Step();
        }

        // An enemy that acts with the room's objects takes its whole turn after them, wherever the view is.
        foreach (Enemy enemy in _enemies.ToList())
        {
            if (enemy.ActsWithObjects && !_leaving.Contains(enemy))
                enemy.Step();
        }
    }

    /// <summary>What a blow that stops play holds still (<see cref="StopBriefly"/>): all that acts, and not the room's surroundings, nor what was launched, which is hidden while it is held.</summary>
    public const Stopped HeldByABlow = Stopped.Player | Stopped.Enemies | Stopped.PlayerShots | Stopped.Objects | Stopped.Animations;

    /// <summary>The updates play is still stopped for by a blow.</summary>
    private Countdown _briefStop = Countdown.Over;

    /// <summary>Whether a blow is holding play stopped.</summary>
    public bool IsStoppedBriefly => _briefStop.IsRunning;

    /// <summary>
    /// Stops play for a few updates from the next, as a blow lands: what acts is held still (<see cref="HeldByABlow"/>)
    /// and then goes on from where it was. Asked again while play is stopped, the longer of the two is kept.
    /// </summary>
    /// <param name="updates">How many updates, 0 or more.</param>
    public void StopBriefly(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (updates > _briefStop.Remaining)
            _briefStop = Countdown.Of(updates);
    }
}
