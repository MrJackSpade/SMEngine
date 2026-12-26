using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>Held in place by something: the player does not move or act until whatever holds them lets go.</summary>
[ModOverridable]
public partial class HeldState : PlayerState
{
    /// <summary>Whether the speed the player had stays theirs through the hold.</summary>
    private readonly bool _keepsSpeed;

    /// <summary>A hold.</summary>
    /// <param name="was">What the player was doing as they were taken hold of.</param>
    /// <param name="keepsSpeed">
    /// Whether the speed the player had stays theirs through the hold: a hold that keeps what they were doing. Nothing
    /// moves them by it while they are held, and whether they were on the way up stays as it was, so the view goes on
    /// following where they are carried as it follows a rise or a fall.
    /// </param>
    /// <param name="shownStill">Whether the player is shown still while held (<see cref="ShownStill"/>).</param>
    public HeldState(PlayerState was, bool keepsSpeed = false, bool shownStill = false) =>
        (Was, _keepsSpeed, ShownStill) = (was ?? throw new ArgumentNullException(nameof(was)), keepsSpeed, shownStill);

    /// <summary>
    /// What the player was doing as they were taken hold of, for a game that goes on showing them so while they are
    /// held. It is not stepped.
    /// </summary>
    public virtual PlayerState Was { get; }

    /// <summary>
    /// Whether the player is shown still while held, as they were taken hold of, nothing of their pictures played: a
    /// hold that stops them outright, as a boss's grip or a scene that takes them over does, plays none of their
    /// pictures (#4595). Otherwise their pictures go on as they would, as under an enemy whose hold only locks the
    /// player out.
    /// </summary>
    public virtual bool ShownStill { get; }

    /// <inheritdoc/>
    public override bool CanAttack => false;

    /// <inheritdoc/>
    public override bool InControl => false;

    /// <summary>Held, the player cannot ask for the pause.</summary>
    public override bool LetsPause => false;

    /// <inheritdoc/>
    public override bool InAnothersHands => true;

    /// <summary>
    /// Carried over an exit, the player does not leave by it: whoever holds them stays in the room and would never
    /// let them go.
    /// </summary>
    public override bool MeetsExits => false;

    /// <summary>Held as they are, nothing of the player's plays, and the liquid they are carried into does them no harm.</summary>
    public override bool HarmedByLiquid => !_keepsSpeed;

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        if (!_keepsSpeed)
            owner.Velocity = PixelVelocity.Zero;
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner) => null;

    /// <summary>Held, the player is moved by nothing of theirs, a throw that was carrying them among it.</summary>
    public override bool HoldsStill => true;
}
