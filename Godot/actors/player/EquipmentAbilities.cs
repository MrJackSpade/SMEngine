using Engine.Content;

namespace Engine.Actors;

/// <summary>
/// What each piece of equipment lets the player do: the abilities it grants, by name (#4977), as the game's data file has
/// it (<see cref="Core.GameDefinition.EquipmentFile"/>):
/// <code>
/// { "equipment": { "diving_suit": { "grants": { "heat_protection": true, "free_in_liquid": true } } } }
/// </code>
/// A piece the file says nothing of grants the one ability of its own name. A piece the file marks <c>"for_slots": true</c>
/// is one for the loadout: it grants what it grants only while it is in a slot (<see cref="Inventory.Slot"/>).
/// </summary>
public sealed class EquipmentAbilities
{
    /// <summary>The abilities each piece of equipment the file names grants, by the equipment's name.</summary>
    private readonly Dictionary<string, HashSet<string>> _granted = new(StringComparer.Ordinal);

    /// <summary>The pieces that are for the loadout.</summary>
    private readonly HashSet<string> _forSlots = new(StringComparer.Ordinal);

    /// <summary>One that names no piece, so that each grants the ability of its own name.</summary>
    private EquipmentAbilities()
    {
    }

    /// <summary>Each piece grants the one ability of its own name.</summary>
    public static EquipmentAbilities ByName { get; } = new();

    /// <summary>What the file at <paramref name="path"/> says each piece grants.</summary>
    /// <param name="content">The game's content, the mods played with laid over it.</param>
    /// <param name="path">The data file's path within the assets tree.</param>
    /// <exception cref="ContentException">The file cannot be read.</exception>
    public static EquipmentAbilities Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        EquipmentListData data = content.Data<EquipmentListData>(path);
        var abilities = new EquipmentAbilities();
        foreach ((string equipment, EquipmentData given) in data.Equipment)
        {
            abilities._granted[equipment] = [.. given.Grants.Where(ability => ability.Value).Select(ability => ability.Key)];
            if (given.ForSlots == true)
                abilities._forSlots.Add(equipment);
        }

        return abilities;
    }

    /// <summary>The abilities <paramref name="equipment"/> grants.</summary>
    /// <param name="equipment">The piece, by its name; one the file says nothing of grants its own name alone.</param>
    public IReadOnlyCollection<string> Of(string equipment) => _granted.TryGetValue(equipment, out HashSet<string>? granted) ? granted : [equipment];

    /// <summary>Whether <paramref name="equipment"/> is a piece for the loadout, which grants only while it is in a slot.</summary>
    /// <param name="equipment">The piece, by its name.</param>
    public bool IsForSlots(string equipment) => _forSlots.Contains(equipment);
}
