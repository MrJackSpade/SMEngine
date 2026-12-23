using Engine.Shared;
using Engine.World;

namespace Engine.Tests.Looks;

/// <summary>A room's effect that draws a number of the room's chance as it is set up, as an enemy may as it enters.</summary>
public partial class DrawsAsItEnters : RoomEffect
{
    /// <summary>The number the room's chance had last drawn before it drew its own.</summary>
    public RandomDraw Before { get; private set; }

    /// <inheritdoc/>
    protected override void OnSetup(Room room)
    {
        Before = room.Session.Random.Last;
        room.Session.Random.Next();
    }
}
