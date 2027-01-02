namespace Engine.Values;

/// <summary>One who speaks in the game's conversations: their name, where they are pictured, and their pictures.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ConversationSpeakerData
{
    /// <summary>Their name as it is shown, by the name of its words in the game's languages; empty for none shown.</summary>
    public string Name { get; set; } = "";

    /// <summary>The place they are pictured at, by its name among the style's seats.</summary>
    public string Seat { get; set; } = "";

    /// <summary>Their pictures by name, each a path in the assets tree. A line that names none has them as "neutral".</summary>
    public Dictionary<string, string> Portraits { get; set; } = [];
}
