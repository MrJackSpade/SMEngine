using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// The moves the shared ways of moving make through the room's blocks: tried the way the game's definition gives for
/// its enemies (<see cref="Core.GameDefinition.EnemyMoves"/>), unless the way of moving is given options of its own.
/// </summary>
internal static class Moving
{
    /// <summary>Moves <paramref name="mover"/> across by <paramref name="distance"/> and says what stopped it.</summary>
    public static MoveResult Across(IMoves mover, Pixels distance, MoveOptions? options) =>
        mover.Room.Mover.MoveAcross(mover.MovingBody, distance, options ?? mover.Room.Session.Definition.EnemyMovesAcross);

    /// <summary>Moves <paramref name="mover"/> down by <paramref name="distance"/>, up when less than nothing, and says what stopped it.</summary>
    public static MoveResult Down(IMoves mover, Pixels distance, MoveOptions? options) =>
        mover.Room.Mover.MoveDown(mover.MovingBody, distance, options ?? mover.Room.Session.Definition.EnemyMoves);

    /// <summary>Whether <paramref name="mover"/> stands on the room's blocks.</summary>
    public static bool OnGround(IMoves mover, MoveOptions? options) =>
        mover.Room.Mover.IsOnGround(mover.MovingBody, options ?? mover.Room.Session.Definition.EnemyMoves);
}
