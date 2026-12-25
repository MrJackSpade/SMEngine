namespace Engine.Values;

/// <summary>A kind of pickup: what it adds to, how much, and how long it lasts.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class PickupTypeData
{
    /// <summary>The file of code, by its path in the mod, whose functions take the place of the pickup's own of their names; what it has none of goes on as the pickup's own.</summary>
    public string? Code { get; set; }

    /// <summary>Its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The amount it adds to.</summary>
    public string AddsTo { get; set; } = "";

    /// <summary>The amount it adds to once the first is full.</summary>
    public string? ThenTo { get; set; }

    /// <summary>How much it adds.</summary>
    public int Quantity { get; set; }

    /// <summary>How many updates it lasts.</summary>
    public int LastsUpdates { get; set; }

    /// <summary>How big it is; 8 when not given.</summary>
    public int? Size { get; set; }

    /// <summary>Its picture.</summary>
    public string? Picture { get; set; }

    /// <summary>Its timeline.</summary>
    public string? Timeline { get; set; }

    /// <summary>The sound of picking it up.</summary>
    public string? Sound { get; set; }
}
