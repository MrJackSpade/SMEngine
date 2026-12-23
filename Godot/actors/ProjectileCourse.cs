using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// A course a projectile flies: how its speed changes over its flight, where the motions its settings name
/// (<see cref="ProjectileSettings.Motion"/>) do not give it. A projectile's settings may carry one
/// (<see cref="ProjectileSettings.Course"/>), and the projectile asks it for its speed on each update of its flight,
/// before it travels.
/// </summary>
/// <remarks>
/// A course keeps nothing of any one projectile: it answers from the moment it is asked about
/// (<see cref="CourseMoment"/>), so one course serves every projectile of its settings. The engine's are
/// <see cref="EasedCourse"/>, <see cref="ReturningCourse"/>, <see cref="OrbitingCourse"/> and <see cref="LobbedCourse"/>;
/// a game writes another by deriving from this.
/// </remarks>
public abstract record ProjectileCourse
{
    /// <summary>The speed the projectile travels at on the update <paramref name="at"/> tells of.</summary>
    public abstract PixelVelocity SpeedFor(in CourseMoment at);
}

/// <summary>What a course is told of a projectile as it is asked for its speed.</summary>
/// <param name="Flown">How many updates it has travelled on its course before this one.</param>
/// <param name="Position">Where it is.</param>
/// <param name="Velocity">Its speed as the last update left it.</param>
/// <param name="LaunchedAt">Where it was launched from.</param>
/// <param name="LaunchedWith">The speed it was launched with.</param>
/// <param name="Launcher">Where whatever launched it stands now; null for one with no launcher.</param>
public readonly record struct CourseMoment(
    int Flown, PixelPosition Position, PixelVelocity Velocity, PixelPosition LaunchedAt, PixelVelocity LaunchedWith, PixelPosition? Launcher);
