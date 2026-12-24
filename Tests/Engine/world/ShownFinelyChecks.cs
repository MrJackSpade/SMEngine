using Engine.Core;
using Engine.Shared;
using Engine.Tests.Core;
using Engine.Tests.Input;
using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of a game shown finely, between pixels (<see cref="GameDefinition.ShowsFinely"/>), and of the plain way, whole pixels.</summary>
public sealed class ShownFinelyChecks
{
    /// <summary>Plainly a thing is shown at the whole pixel its place lies in.</summary>
    [Check]
    public void PlainlyAThingIsShownAtItsWholePixel()
    {
        var node = new Node2D();

        EntityNode.Show(node, new PixelPosition(Pixels.FromNumber(10.75), Pixels.FromNumber(-3.25)));

        Expect.False(EntityNode.ShownFinely);
        Expect.Equal(new Vector2(10, -4), node.Position);
        node.Free();
    }

    /// <summary>Shown finely, a thing is drawn at its place's part of a pixel too, and its exact place is what it was.</summary>
    [Check]
    public void ShownFinelyAThingIsDrawnBetweenPixels()
    {
        var node = new Node2D();
        var place = new PixelPosition(Pixels.FromNumber(10.75), Pixels.FromNumber(-3.25));
        EntityNode.ShownFinely = true;
        try
        {
            EntityNode.Show(node, place);

            Expect.Equal(new Vector2(10.75f, -3.25f), node.Position);
            Expect.Equal(10, place.X.Whole);
        }
        finally
        {
            EntityNode.ShownFinely = false;
            node.Free();
        }
    }

    /// <summary>A loop started for a game shown finely has things shown so, and draws none of its own nodes between updates; one started for a plain game does not.</summary>
    [Check]
    public void TheLoopShowsAsItsGameSays()
    {
        try
        {
            var fine = new GameLoop();
            fine.StartStandIn(new StandInDefinition { UpdatesBeforeHandOver = 0, Finely = true }, new ScriptedInputSource());
            Expect.True(EntityNode.ShownFinely);
            Expect.Equal(Node.PhysicsInterpolationModeEnum.Off, fine.PhysicsInterpolationMode);
            fine.Free();

            var plain = new GameLoop();
            plain.StartStandIn(new StandInDefinition { UpdatesBeforeHandOver = 0 }, new ScriptedInputSource());
            Expect.False(EntityNode.ShownFinely);
            Expect.Equal(Node.PhysicsInterpolationModeEnum.Inherit, plain.PhysicsInterpolationMode);
            plain.Free();
        }
        finally
        {
            EntityNode.ShownFinely = false;
        }
    }
}
