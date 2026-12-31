using Engine.Actors.Components;
using Engine.Collision;
using Engine.Configuration;
using Engine.Content;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

public abstract partial class Player
{
    /// <summary>
    /// What the input asks of a player who has a swing, plainly: standing or running, with what it needs, the press of
    /// its action swings (<see cref="SwingingState"/>). Null where it asks none.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The swing; null for none.</returns>
    protected virtual PlayerState? SwingAsked(PlayerState current)
    {
        if (Values.Swing is null && Values.Swings is null)
            return null;
        CountSwingActionsHeld();
        if (IsInputLockedFromState)
            return null;
        bool onGround = current is StandingState or RunningState;
        bool inAir = !onGround && current.InControl && !IsOnGround;
        foreach (SwingData swing in SwingsInOrder())
        {
            if (swing.Action.Length == 0 || !(swing.InAir == true ? inAir : onGround) || !HasWhatItNeeds(swing.Needs ?? ""))
                continue;
            (int held, int letGoAfter) = _swingActions[swing.Action];
            bool asked = swing.Asked switch
            {
                SwingAsk.Tapped => letGoAfter > 0 && (swing.HeldUpdates is not { } most || letGoAfter < most),
                SwingAsk.Held => held > 0 && held == (swing.HeldUpdates ?? 1),
                _ => held == 1,
            };
            if (asked)
                return SwingingState.Of(this, swing);
        }

        return null;
    }

    /// <summary>The player's swings in the order they are asked: the plain one, then the named ones as written.</summary>
    /// <returns>The swings; none for a player with none.</returns>
    protected virtual IEnumerable<SwingData> SwingsInOrder()
    {
        if (Values.Swing is { } plain)
            yield return plain;
        if (Values.Swings is { } named)
        {
            foreach (SwingData swing in named.Values)
                yield return swing;
        }
    }

    /// <summary>Counts this update's holding of each action a swing is asked by.</summary>
    protected virtual void CountSwingActionsHeld()
    {
        foreach (SwingData swing in SwingsInOrder())
        {
            if (swing.Action.Length > 0)
                _swingActions.TryAdd(swing.Action, (0, 0));
        }

        foreach (string name in _swingActions.Keys.ToArray())
        {
            var action = new GameAction(name);
            int before = _swingActions[name].Held;
            int held = _input.WasPressed(action) ? 1 : before > 0 && _input.IsHeld(action) ? before + 1 : 0;
            _swingActions[name] = (held, held == 0 ? before : 0);
        }
    }

    /// <summary>The updates left before the player may dodge again (<see cref="PlayerValues.DodgeWaitUpdates"/>).</summary>
    private Countdown _dodgeWait;

    /// <summary>Whether the player waits out a dodge just made, and may not dodge.</summary>
    public virtual bool WaitsToDodge => _dodgeWait.IsRunning;

    /// <summary>Whether the player has dodged in the air since they last stood on the ground: one dodge is theirs until they land.</summary>
    private bool _dodgedInAir;

    /// <summary>
    /// What the input asks of a player who can dodge, plainly: in control, with what it needs, the press of its action
    /// dodges the way they face (<see cref="DodgingState"/>), once in the air until they next stand on the ground. Null
    /// where it asks none.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The dodge; null for none.</returns>
    protected virtual PlayerState? DodgeAsked(PlayerState current)
    {
        if (Values.DodgeAction is not { Length: > 0 } action || Values.DodgeUpdates is not > 0 || Values.DodgeSpeed is null)
            return null;
        if (IsOnGround)
            _dodgedInAir = false;
        if (IsInputLockedFromState || !current.InControl || !_input.WasPressed(new GameAction(action)) || !HasWhatItNeeds(Values.DodgeNeeds ?? ""))
            return null;
        if ((!IsOnGround && _dodgedInAir) || WaitsToDodge)
            return null;
        _dodgedInAir = !IsOnGround;
        return DodgingState.Of(this, Facing == Facing.Right ? 1 : -1);
    }

    /// <summary>The updates left in which the jump pressed still jumps as from the ground, after walking off a floor.</summary>
    private Countdown _ledgeGrace;

    /// <summary>Begins the grace a player's values give them after walking off a floor (<see cref="PlayerValues.LedgeGraceUpdates"/>).</summary>
    internal virtual void BeginLedgeGrace()
    {
        if (Values.LedgeGraceUpdates is { } updates && updates > 0)
            _ledgeGrace = Countdown.Of(updates + 1);
    }

    /// <summary>The updates left for which a jump pressed in the air is kept for the landing (<see cref="PlayerValues.JumpPressBufferUpdates"/>).</summary>
    private Countdown _jumpPressKept;

    /// <summary>Keeps this update's press of the jump for a landing, where the player's values keep one, and counts down one kept.</summary>
    protected virtual void KeepJumpPress()
    {
        if (Values.JumpPressBufferUpdates is not { } kept || kept <= 0)
            return;
        _jumpPressKept = _input.WasPressed(GameAction.Jump) ? Countdown.Of(kept + 1) : _jumpPressKept.Stepped();
    }

    /// <summary>Whether the player may jump off a wall: their values say so and they have what it needs.</summary>
    public virtual bool MayWallJump => Values.CanWallJump == true && HasWhatItNeeds(Values.WallJumpNeeds ?? "");

    /// <summary>How many more times the player may jump again in the air before they next stand on the ground.</summary>
    public virtual int AirJumpsLeft => HasWhatItNeeds(Values.AirJumpNeeds ?? "") ? Math.Max(0, (Values.AirJumps ?? 0) - _airJumpsMade) : 0;

    /// <summary>How many times the player has jumped again in the air since they last stood on the ground, as the plain asking counts them.</summary>
    private int _airJumpsMade;

    /// <summary>
    /// The side of the player a wall they could jump off is on: one within their reach of it
    /// (<see cref="PlayerValues.WallJumpReach"/>), the side behind them looked at first. None with no wall so near.
    /// </summary>
    /// <returns>The side; null for no wall.</returns>
    public virtual Facing? WallToJumpFrom()
    {
        Facing behind = Facing.Opposite();
        return IsWithinReachOfWall(behind, Values.WallJumpReach) ? behind
            : IsWithinReachOfWall(Facing, Values.WallJumpReach) ? Facing
            : null;
    }

    /// <summary>
    /// What the jump pressed in the air asks of a player who is jumping, falling or jumping off a wall, plainly: with a
    /// wall within reach and the player able to jump off walls, they turn their back to it and jump off it
    /// (<see cref="WallJumpingState"/>); otherwise, with a jump in the air left to them, they jump again where they are
    /// (<see cref="JumpingState.InAir"/>). Null where it asks neither, and the state is asked itself. A jump still
    /// gathering itself on the ground is not in the air.
    /// </summary>
    /// <param name="current">The state the player is in.</param>
    /// <returns>The state asked for; null for none.</returns>
    protected virtual PlayerState? AirMoveAsked(PlayerState current)
    {
        // Only the ground gives the jumps in the air back: a turn, a throw or a launch in the air does not (#5676).
        if (IsOnGround || current is JumpingState { IsGathering: true })
        {
            _airJumpsMade = 0;
            return null;
        }

        if (current is not (JumpingState or FallingState or WallJumpingState))
            return null;

        if (IsInputLockedFromState || !JumpPressed)
            return null;

        // Just off a floor they walked off, the jump is the ground's still, before a wall's or one in the air.
        if (current is FallingState && _ledgeGrace.IsRunning)
        {
            (_ledgeGrace, _jumpPressKept) = (Countdown.Over, Countdown.Over);
            return JumpingState.Of(this);
        }

        if (MayWallJump && WallToJumpFrom() is { } wall)
        {
            Facing = wall.Opposite();
            _jumpPressKept = Countdown.Over;
            return WallJumpingState.Of(this);
        }

        if (AirJumpsLeft <= 0)
            return null;
        _airJumpsMade++;
        _jumpPressKept = Countdown.Over;
        return JumpingState.Of(this, keepsSpeed: true, launchesInAir: true);
    }

    /// <summary>
    /// Whether the jump counts as pressed this update: pressed since the update before, or still held from a little
    /// before a landing or the end of a turn on the last update, where the game gives the player that.
    /// </summary>
    public virtual bool JumpPressed => _input.WasPressed(GameAction.Jump) || _jumpBuffered;

    /// <summary>Whether a jump held since before this update counts as pressed on it (<see cref="JumpPressed"/>).</summary>
    public virtual bool JumpIsKept => _jumpBuffered;

    /// <summary>
    /// Lets a jump already held count as pressed afresh on the next update, if it has not been held too long. Called
    /// as the player lands on their feet and as a turn ends, on the ground or in the air. A chance taken starts the
    /// count of how long the jump has been held again, whether or not the press then does anything.
    /// </summary>
    public virtual void ArmJumpBuffer() => _jumpBufferArmed = true;

    /// <summary>
    /// The chance of a held jump counting as pressed afresh: whether it is given for the next update
    /// (<see cref="ArmJumpBuffer"/>), whether the jump counts so on this one, and whether the jump was held on the update
    /// before.
    /// </summary>
    private bool _jumpBufferArmed, _jumpBuffered, _jumpWasHeld;

    /// <summary>Whether this update's landing gives a jump already held the chance to count as pressed on the next (<see cref="LeaveLandingsJumpUntaken"/>).</summary>
    private bool _landingArmsJump;

    /// <summary>How many updates running the jump has been held beyond its first; begun again when a chance is taken.</summary>
    private int _jumpHeldFor;

    /// <summary>Works out, at the start of an update, whether a held jump counts as pressed afresh; the chance is then spent.</summary>
    protected virtual void TakeJumpBuffer()
    {
        // A buffer armed gives the input back to the state, whether or not the jump counts.
        bool armed = _jumpBufferArmed || _landingArmsJump;
        if (armed)
            UnlockInputToState();
        // With nothing held at all the input asks nothing of the state, and a jump kept is no press: the cartridge looks
        // its poses up only while something is held ($91:81AF).
        _jumpBuffered = armed && _input.AnyHeld && ((_jumpHeldFor != 0 && _jumpHeldFor < Values.JumpBufferUpdates) || _jumpPressKept.IsRunning);
        (_jumpBufferArmed, _landingArmsJump) = (false, false);
        if (_jumpBuffered)
            (_jumpHeldFor, _jumpPressKept) = (0, Countdown.Over);
    }

    /// <summary>Counts, at the end of an update, how many updates running the jump has been held beyond its first.</summary>
    protected virtual void CountJumpHeld() => CountJumpHeld(_input);

    /// <summary>Counts how many updates running the jump has been held beyond its first, by <paramref name="input"/>.</summary>
    /// <param name="input">What is held on the update counted.</param>
    [ModName("count_jump_held_by")]
    protected virtual void CountJumpHeld(GameInput input)
    {
        bool held = input.IsHeld(GameAction.Jump);
        _jumpHeldFor = held && _jumpWasHeld ? _jumpHeldFor + 1 : 0;
        _jumpWasHeld = held;
    }
}
