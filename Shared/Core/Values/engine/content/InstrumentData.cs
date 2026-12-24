namespace Engine.Values;

/// <summary>How one of the instruments music written as its notes is played on sounds, beside its sample's file and named as it is. An instrument needs none.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class InstrumentData
{
    /// <summary>How long a note held takes to fall to a fifth of itself, in seconds, 10 at most; 0, as loud for as long as it is held, if left out.</summary>
    public double? Decay { get; set; }
}
