namespace Engine.Values;

/// <summary>A piece of equipment: what it lets the player do.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class EquipmentData
{
    /// <summary>Each ability it grants, by name, as true: a mod laid over the file adds one, or takes one away by giving it as false.</summary>
    public Dictionary<string, bool> Grants { get; set; } = [];

    /// <summary>Whether it is a piece for the loadout: it grants what it grants only while it is in a slot, and its switch says nothing. None for a piece that goes by its switch.</summary>
    public bool? ForSlots { get; set; }
}
