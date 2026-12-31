using Engine.World;

namespace Engine.Actors;

/// <summary>
/// The decisions of how a player moves (<see cref="Decision"/>). Each is answered the plain way
/// (<see cref="Decision.Plainly"/>) unless the game answers it itself (<see cref="Core.GameDefinition.OwnAnswers"/>) or
/// a mod answers it.
/// </summary>
[Engine.Mods.ModNames("Decisions")]
public static class PlayerDecisions
{
    /// <summary>
    /// A landing holds the player still on the first update they settle: they neither move nor slow, keeping their dash for
    /// whatever they do next. Their own speed across is brought to rest as any landing brings it. A stand straight out of a
    /// crouch makes no standing movement for as long as they stand aiming as they rose.
    /// </summary>
    public static Decision LandingHoldsStill { get; } = new("landing_holds_still");

    /// <summary>
    /// One who walks or rolls off a floor keeps the size of the speed up or down they had, on the way down, in place of falling from
    /// rest; a low form thrown off the ground falls under gravity on its first move after the throw; and one taken to be on the
    /// ground in the air that finds no floor under it falls from rest with gravity's first step taken on that move.
    /// </summary>
    public static Decision FallKeepsSpeedOffFloor { get; } = new("fall_keeps_speed_off_floor");

    /// <summary>The low form, where it may jump, rolling on the ground with the dash action held builds the dash as a run does.</summary>
    public static Decision RollingBuildsDash { get; } = new("rolling_builds_dash");

    /// <summary>The low form, where it may jump, falls as it moves in a jump of its own.</summary>
    public static Decision LowFormFallsAsJump { get; } = new("low_form_falls_as_jump");

    /// <summary>A jump gathering itself listens to nothing before its last update.</summary>
    public static Decision JumpGathersUnheard { get; } = new("jump_gathers_unheard", Plainly: true);

    /// <summary>A wall jump is steered as any jump is, with no push of its own away from the wall.</summary>
    public static Decision WallJumpSteered { get; } = new("wall_jump_steered", Plainly: true);

    /// <summary>The safety a hurt left the player outlasts an attack of their body on what it touches.</summary>
    public static Decision SafetyOutlastsAttack { get; } = new("safety_outlasts_attack", Plainly: true);

    /// <summary>
    /// Left and right held together are read as one way, the way ahead or the way behind, as the state the player is
    /// in says (<see cref="PlayerState.ReadsBothAcross"/>): they go on or turn. Otherwise they are read as neither.
    /// </summary>
    public static Decision BothAcrossReadAsOneWay { get; } = new("both_across_read_as_one_way");

    /// <summary>
    /// A fall with the arm held out level, or aiming straight down, reads up and down before the way behind: held
    /// with either, the way behind does not turn the player (<see cref="PlayerState.PassesOverBehind"/>).
    /// </summary>
    public static Decision FallAimsBeforeTurning { get; } = new("fall_aims_before_turning");

    /// <summary>
    /// A throw takes the low form as on the ground or in the air by what it was doing as the update the throw began
    /// on began, and keeps it so through the throw. Otherwise it is on the ground when ground is under it.
    /// </summary>
    public static Decision ThrowKeepsLowFormsPose { get; } = new("throw_keeps_low_forms_pose");

    /// <summary>
    /// A jump or the low form that a throw carries, its input asking nothing, answers that of its speed across on each
    /// update of the throw but the last, as it does moving by itself. Otherwise the throw alone moves it.
    /// </summary>
    public static Decision ThrownAnswersInput { get; } = new("thrown_answers_input");

    /// <summary>
    /// A jump asked nothing, by a player who had no speed across as the update began, lets an aim up or on a slant go
    /// for the stance of steering the way they face. Otherwise it keeps the aim it has.
    /// </summary>
    public static Decision JumpAtRestLetsAimGo { get; } = new("jump_at_rest_lets_aim_go");

    /// <summary>A knockback is kept low when the player was holding the way they face as it began.</summary>
    public static Decision KnockbackLowHoldingAhead { get; } = new("knockback_low_holding_ahead");

    /// <summary>Every one of them.</summary>
    public static IReadOnlyList<Decision> All { get; } =
    [
        LandingHoldsStill, FallKeepsSpeedOffFloor, RollingBuildsDash, LowFormFallsAsJump, JumpGathersUnheard, WallJumpSteered, SafetyOutlastsAttack,
        BothAcrossReadAsOneWay, FallAimsBeforeTurning, ThrowKeepsLowFormsPose, ThrownAnswersInput, JumpAtRestLetsAimGo, KnockbackLowHoldingAhead,
    ];
}
