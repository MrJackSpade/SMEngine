namespace Engine.Values;

/// <summary>What the data file of a thing in a room whose behaviour is a mod's code gives it (#4979).</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ScriptedObjectValues : RoomObjectValues
{
    /// <summary>The numbers its code asks for, each by its name.</summary>
    public Dictionary<string, double>? Numbers { get; set; }
}
