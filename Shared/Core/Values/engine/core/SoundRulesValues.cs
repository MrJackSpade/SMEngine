namespace Engine.Values;

/// <summary>
/// What a game's data file of its sounds' rules gives the plain way with sound: which sounds hold the channel they sound
/// on, and the music of an area whose rooms name none.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class SoundRulesValues
{
    /// <summary>The hold of each sound that has one, by the sound's name. A sound not named holds nothing and is of rank 0.</summary>
    public Dictionary<string, SoundHoldData> Holds { get; set; } = [];

    /// <summary>The music of each area that has its own, by the area: what plays in a room of it whose version names none.</summary>
    public Dictionary<string, string> AreaMusic { get; set; } = [];
}

/// <summary>How a sound holds the channel it sounds on (<see cref="SoundRulesValues.Holds"/>).</summary>
[Engine.Json.JsonSerializable]
public sealed partial class SoundHoldData
{
    /// <summary>How many updates it holds its channel for, from the one it starts on; none for a sound that holds nothing.</summary>
    public int Updates { get; set; }

    /// <summary>Its rank: while a channel is held, a sound of a lower rank than its holder's is not heard on it. One of the same rank or a higher cuts in.</summary>
    public int Rank { get; set; }
}
