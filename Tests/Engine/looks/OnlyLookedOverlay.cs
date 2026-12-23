using Engine.Looks;
using Engine.Shared;
using Engine.World;

namespace Engine.Tests.Looks;

/// <summary>An overlay a room places that is only looked at, of the look name "only_looked_overlay", which keeps the number the room's chance had last drawn as it was set up, as one with winds reads it.</summary>
public partial class OnlyLookedOverlay : OverlayEffect, IOnlyLook
{
    /// <inheritdoc/>
    public string LookName => "only_looked_overlay";

    /// <summary>The number the room's chance had last drawn as it was set up.</summary>
    public RandomDraw LastDrawn { get; private set; }

    /// <inheritdoc/>
    protected override void OnSetup(Room room)
    {
        base.OnSetup(room);
        LastDrawn = room.Session.Random.Last;
    }
}
