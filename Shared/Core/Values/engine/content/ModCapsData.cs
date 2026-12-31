namespace Engine.Values;

/// <summary>
/// What a mod that reaches its host (<see cref="ModManifestData.Host"/>) may send and be sent over its connection (#5924): its
/// own caps, which the player approves with the host (#5922) and the game holds it to. A message over one is a failure of the
/// mod, as its code fails.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class ModCapsData
{
    /// <summary>The most bytes one message the mod sends may hold, or one request's body, as UTF-8; 1 or more.</summary>
    public int MessageOut { get; set; }

    /// <summary>The most bytes one message the mod is sent may hold, or one reply to a request, as UTF-8; 1 or more.</summary>
    public int MessageIn { get; set; }

    /// <summary>The most messages and requests the mod may send in any one second; 1 or more.</summary>
    public int PerSecondOut { get; set; }

    /// <summary>The most messages and replies the mod may be sent in any one second; 1 or more.</summary>
    public int PerSecondIn { get; set; }
}
