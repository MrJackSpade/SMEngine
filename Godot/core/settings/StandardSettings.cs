using Engine.Configuration;
using Engine.Core;
using Engine.World;

namespace Engine.Settings;

/// <summary>What the engine does with the settings any game has, as the player has them now.</summary>
public static class StandardSettings
{
    /// <summary>
    /// Sets the session as its settings now stand: the lights, the effects in depth, the darkness and the softening of
    /// flashes; whether a controller is heard while the game is not in front; and how the sticks are read. A game calls
    /// it as a setting changes, and may call it every update.
    /// </summary>
    /// <param name="session">The session, whose configuration holds the settings.</param>
    public static void Apply(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        IConfiguration settings = session.Configuration;
        DisplaySettings display = settings.Get<DisplaySettings>();
        ControlSettings controls = settings.Get<ControlSettings>();
        session.Light.Switch(Look.Lighting, display.Lights);
        session.Light.Switch(Look.InDepth, display.InDepth);
        session.Light.Darkness = display.DarknessShare;
        session.Light.SoftensFlashes = display.SoftFlashes;
        Godot.Input.IgnoreJoypadOnUnfocusedApplication = !controls.BackgroundInput;
        session.Options.Stick = controls.StickReading;
    }
}
