namespace Engine.Looks;

/// <summary>
/// A thing only looked at (<see cref="IOnlyLook"/>, #5311) that hands a look taking its place what the look sees of it: the
/// thing a room would have made there, as rain with whether it falls now. The room keeps its place with the means to make it
/// (<see cref="World.Room.PlaceOnlyLook"/>), and only once a look's <c>load_</c> asks is the thing made as the room's file says,
/// asked, and let go, never taken into the room.
/// </summary>
public interface ISeenInItsPlace : IOnlyLook
{
    /// <summary>What a look sees of it in <paramref name="room"/>, read-only and of a kind that is a look's, which outlives it.</summary>
    /// <param name="room">The room its place is in, which it has not been put in.</param>
    object SeenIn(World.Room room);
}
