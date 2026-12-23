using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>
/// The world's light: the darkness setting takes every light and glow with it (#4673), and a room's own dark is part of
/// how it plays and is taken whatever the setting is (#4513, #4678).
/// </summary>
public sealed class WorldLightChecks
{
    /// <summary>With the darkness setting at none, a room's own full dark still leaves no light in it, and lights are given nothing.</summary>
    [Check]
    public void AFireflyRoomWithEveryFireflyDeadIsAtItsDarkestAtNoDarkness()
    {
        Node host = new();
        try
        {
            var light = new WorldLight(host) { Darkness = 0, RoomDark = 1 };
            Expect.Equal(0f, light.Left);
            Expect.Equal(0f, light.Given);
        }
        finally
        {
            host.Free();
        }
    }

    /// <summary>With the lighting switched off as a look, a room's own full dark still leaves no light in it.</summary>
    [Check]
    public void AFireflyRoomWithEveryFireflyDeadIsAtItsDarkestWithTheLightsOff()
    {
        Node host = new();
        try
        {
            var light = new WorldLight(host) { RoomDark = 1 };
            light.Switch(Look.Lighting, false);
            Expect.Equal(0f, light.Left);
        }
        finally
        {
            host.Free();
        }
    }

    /// <summary>In a room with no dark of its own, lights are given as large a share as the darkness setting, none at 0 and all at 1, and no more than all past that; at 0 the room is fully lit and glows black.</summary>
    [Check]
    public void NoDarknessGivesNoLightAndNoGlowAndTheUsualAndPastItGiveAll()
    {
        Node host = new();
        try
        {
            var light = new WorldLight(host) { Darkness = 0 };
            Expect.Equal(1f, light.Left);
            Expect.Equal(0f, light.Given);
            Expect.Equal(new Color(0, 0, 0), light.Glowing);
            light.Darkness = 0.5f;
            Expect.Equal(0.5f, light.Given);
            light.Darkness = 1;
            Expect.Equal(1f, light.Given);
            light.Darkness = 2;
            Expect.Equal(1f, light.Given);
        }
        finally
        {
            host.Free();
        }
    }
}
