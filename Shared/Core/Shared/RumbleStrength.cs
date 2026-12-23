namespace Engine.Shared;

/// <summary>How hard something is felt in the player's hands: a controller's weak motor or its strong one.</summary>
public enum RumbleStrength
{
    /// <summary>Light: the weak motor, as a small explosion is felt.</summary>
    Light,

    /// <summary>Heavy: the strong motor, as a great blast's and an escape's explosions are felt.</summary>
    Heavy,
}
