namespace Engine.Looks;

/// <summary>
/// A thing a room places that is only looked at (#5311), as rain or a mist: it is not made with the room, which is given its
/// place, and exists exactly while no look shown gives <c>load_&lt;name&gt;</c> of its <see cref="LookName"/>. It is a look of
/// the room's (a <see cref="World.RoomEffect"/>) or a picture.
/// </summary>
public interface IOnlyLook
{
    /// <summary>The name a look's function of it is called by, after <c>load_</c>.</summary>
    string LookName { get; }
}
