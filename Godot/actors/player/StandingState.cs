using Engine.Input;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Standing upright on the ground. Standing keeps none of the player's speed across: on each update a dash's speed
/// alone still carries them, and then everything across is at rest.
/// </summary>
[ModOverridable]
public partial class StandingState : PlayerState
{
    /// <summary>A throw that goes on carrying the player once they stand carries them by the move values they stand by.</summary>
    public override string? MovesWhenThrown => StandingMoves;

    /// <summary>What is left of the player's settling from a landing, counted by its pictures.</summary>
    private PictureCount _settling;

    /// <summary>Whether the standing form is taken where the player is, with no feeling for room.</summary>
    private readonly bool _takenWhereTheyAre;

    /// <summary>Standing.</summary>
    /// <param name="settling">
    /// The count of the player's settling, having just landed, begun: when they have stood as long as it runs, a
    /// jump already held may once more count as pressed afresh. A player who did not land gives none.
    /// </param>
    /// <param name="takenWhereTheyAre">
    /// Whether the standing body is taken where the player is, about its middle and into whatever is there
    /// (<see cref="FormAsked.Unfitted"/>), as something of the game's that stands them outright asks.
    /// </param>
    /// <param name="holdsStill">Whether the player holds still on the first update they settle.</param>
    /// <param name="keepsStill">
    /// Whether the player makes no standing movement for as long as they stand aiming as they rose, as from a crouch where
    /// a landing holds still (<see cref="PlayerDecisions.LandingHoldsStill"/>).
    /// </param>
    public StandingState(PictureCount settling = default, bool takenWhereTheyAre = false, bool holdsStill = false, bool keepsStill = false) =>
        (_settling, _takenWhereTheyAre, _holdsStill, _landedHoldingStill, MovedSettling, _keepsStill) = (settling, takenWhereTheyAre, holdsStill, holdsStill, settling.IsRunning, keepsStill);

    /// <summary>
    /// Whether the player makes no standing movement for as long as they stand aiming as they rose: neither moved nor pressed
    /// to the ground, nor moved by anything from outside. Redux's standing movement is left out while the pose two changes
    /// back is a crouch's ($90:FA00), as it is for a landing's: so for as long as the pose a crouch stood them up into lasts.
    /// </summary>
    private readonly bool _keepsStill;

    /// <summary>The aim they rose with, by which <see cref="_keepsStill"/> lasts; taken as their first update is asked.</summary>
    private Aim? _aimRisen;

    /// <summary>
    /// Whether the player holds still on the first update they settle: they neither move nor are pressed to the ground, and
    /// keep their dash (<see cref="PlayerDecisions.LandingHoldsStill"/>). Spent as they do.
    /// </summary>
    private bool _holdsStill;

    /// <summary>Whether the player is still settling from a landing.</summary>
    public virtual bool IsSettling => _settling.IsRunning;

    /// <summary>Whether this update is the one they hold still on, landing (<see cref="PlayerDecisions.LandingHoldsStill"/>).</summary>
    private bool _heldThisUpdate;

    /// <summary>
    /// Held still on the first update of settling, they are moved by nothing from outside either: the cartridge's landing that
    /// holds still leaves out the standing movement, which is where what carries the player is added (Redux's $90:FA00).
    /// </summary>
    public override bool MovedFromOutside => !_heldThisUpdate;

    /// <summary>Whether they stand as they rose, kept still, through this update (<see cref="_keepsStill"/>).</summary>
    protected virtual bool KeptStill => _keepsStill && _aimRisen == _aimAsTheyStood;

    /// <summary>Whether they landed holding still (<see cref="PlayerDecisions.LandingHoldsStill"/>), which is not spent as the first update is.</summary>
    private readonly bool _landedHoldingStill;

    /// <summary>
    /// Whether the player stands settled from their landing for what their standing movement reaches, as a station's floor:
    /// not settling now; where they landed holding still, not settling through this update's move either, as the cartridge's
    /// standing movement is left out on the update after its landing pose ends too, while the pose two changes back is still
    /// the air's ($90:FA00, $91:EBF8).
    /// </summary>
    public virtual bool StandsSettled => _landedHoldingStill ? !MovedSettling : !IsSettling;

    /// <summary>Whether the player was still settling from a landing through this state's latest move: one who has just landed was, through the move that landed them.</summary>
    public virtual bool MovedSettling { get; private set; }

    /// <summary>
    /// Whether the landing's own end falls on this update: its last picture's time is up as the state next moves. On
    /// that update the end outranks what the input asks of the player's stance, which waits an update; only a jump
    /// takes its place.
    /// </summary>
    public virtual bool LandingEndsNow => _settling.IsOnLastUpdate;

    /// <summary>Whether an aim taken up on this update ends the settling once the state has moved.</summary>
    private bool _aimEndsSettling;

    /// <summary>Whether the landing's own end fell on this state's latest move.</summary>
    private bool _landingEnded;

    /// <summary>The aim the player stood with as this update's input was asked, before it asked for another.</summary>
    private Aim _aimAsTheyStood;

    /// <summary>
    /// The landing's own end outranks what would interrupt the player on the update it falls, as it outranks what
    /// the input asks: a throw or a knockback given them then waits an update.
    /// </summary>
    public override bool HoldsOffInterruptions => _landingEnded;

    /// <inheritdoc/>
    public override FormAsked? EntersIn(Player owner) => new FormAsked(Player.Standing, Unfitted: _takenWhereTheyAre);

    /// <inheritdoc/>
    public override PlayerState? Asked(Player owner)
    {
        // On the update the landing's own end falls, that end outranks what the input asks: the player ends standing
        // as they landed, a change held takes effect on the update after, and a press of anything but the jump is lost.
        if (LandingEndsNow && !owner.JumpPressed)
            return null;

        _aimAsTheyStood = owner.Aim;
        _aimRisen ??= owner.Aim;
        owner.AimFromInput();

        // An aim taken up while settling ends the landing: the player stands aiming, and the landing's own end, with
        // what it gives, never comes. It ends once this update's move is made, through which they are settling still.
        if (_settling.IsRunning && owner.Aim != Aim.Forward)
            _aimEndsSettling = true;
        if (owner.JumpPressed)
            return JumpingState.Of(owner);
        if (owner.Values.CanCrouch && owner.Input.WasPressed(GameAction.Down))
            return owner.Crouch();
        if (owner.Intent == 0)
        {
            // Asked to face the way behind without moving (#4814), the player turns as for a press of that way let go:
            // the turn ends standing.
            if (owner.AsksToFaceBehind)
            {
                if (owner.Values.TurnPictures.Length > 0)
                    return TurningState.Of(owner);
                owner.TurnAround();
                return this;
            }

            return owner.Aim == Aim.Forward ? null : this;
        }
        if ((owner.Intent > 0) == (owner.Facing == Engine.Shared.Facing.Right))
            return RunningState.Of(owner);

        // A turn keeps the aim the player stood with, whatever the input asked of it on this update: the cartridge picks the
        // turn's pose by the aim of the pose it leaves ($91:F8D3).
        if (owner.Values.TurnPictures.Length > 0)
        {
            owner.Aim = _aimAsTheyStood;
            return TurningState.Of(owner);
        }

        // A player who turns at once is already running the other way.
        owner.TurnAround();
        return RunningState.Of(owner);
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        // Holding still on the first update of settling, nothing of standing's movement is made, and nothing of it ends: the
        // landing's own count goes on. An aim taken up on it holds her no less, as Redux leaves the movement out by the pose
        // before the landing's alone ($90:FA00); the aim ends the landing on the update after.
        _heldThisUpdate = (_holdsStill && _settling.IsRunning) || KeptStill;
        if (_heldThisUpdate && KeptStill)
            return null;
        if (_heldThisUpdate)
        {
            _holdsStill = false;
            MovedSettling = true;
            _landingEnded = false;
            _settling = _settling.Stepped(owner);
            if (_settling.IsOver)
            {
                owner.ArmJumpBuffer();
                _landingEnded = true;
            }

            return null;
        }

        owner.ComeToRest();
        owner.MoveAcross();
        bool grounded = owner.PressToGround();
        owner.StopAcross();
        MovedSettling = _settling.IsRunning;
        _landingEnded = false;
        if (_aimEndsSettling)
        {
            (_settling, _aimEndsSettling) = (PictureCount.Over, false);
        }
        else if (_settling.IsRunning)
        {
            _settling = _settling.Stepped(owner);
            if (_settling.IsOver)
            {
                owner.ArmJumpBuffer();
                _landingEnded = true;
            }
        }

        if (grounded)
            return null;

        // Walked off the floor, they fall as they stood: what the input asked of them on this update is not taken,
        // the aim it asked for with the rest: walking off a floor outranks the input's change of pose.
        owner.Aim = _aimAsTheyStood;
        return FallingState.Of(owner, offFloor: true);
    }

    /// <summary>Left and right held together are read as the way behind: the player turns, and turns again once turned.</summary>
    /// <param name="owner">The standing player, whose facing says which way is behind.</param>
    public override int ReadsBothAcross(Player owner) => -Forward(owner);
}
