namespace Engine.Values;

/// <summary>A kind of item: what it grants, and how it is shown and announced.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ItemTypeData
{
    /// <summary>The scene a thing placed by this file is made from (<see cref="DefinitionData"/>); none for values no thing is placed by.</summary>
    public string? Scene { get; set; }

    /// <summary>The file of code, by its path in the mod, whose functions take the place of the item's own of their names; what it has none of goes on as the item's own.</summary>
    public string? Code { get; set; }

    /// <summary>Its name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The equipment it grants.</summary>
    public string? GrantsEquipment { get; set; }

    /// <summary>The amount whose capacity it raises.</summary>
    public string? Expands { get; set; }

    /// <summary>How far it raises the capacity.</summary>
    public int? ExpandsBy { get; set; }

    /// <summary>How much of the amount it gives; what it raises the capacity by when not given.</summary>
    public int? Adds { get; set; }

    /// <summary>Whether it fills the amount.</summary>
    public bool? Fills { get; set; }

    /// <summary>The equipment it switches off.</summary>
    public List<string>? SwitchesOff { get; set; }

    /// <summary>The message it shows.</summary>
    public string? Message { get; set; }

    /// <summary>The message shown in that one's place the first time an item of this type is taken; that one every time when not given.</summary>
    public string? FirstMessage { get; set; }

    /// <summary>Its picture.</summary>
    public string? Picture { get; set; }

    /// <summary>Its timeline.</summary>
    public string? Timeline { get; set; }

    /// <summary>Its fanfare.</summary>
    public string? Fanfare { get; set; }

    /// <summary>How many updates its message is held.</summary>
    public int? MessageHoldUpdates { get; set; }

    /// <summary>Its sound.</summary>
    public string? Sound { get; set; }

    /// <summary>Whether it is left out of the share of the world's items found, for one a game can be finished whole without; counted where not given.</summary>
    public bool? Uncounted { get; set; }

    /// <summary>The sound it is announced by where it is announced briefly, with no fanfare.</summary>
    public string? BriefSound { get; set; }

    /// <summary>The channel its brief sound is heard on; the items' own when not given.</summary>
    public string? BriefSoundChannel { get; set; }

    /// <summary>How it is heard when held in a shell; as anywhere else when not given.</summary>
    public ItemInShellData? InShell { get; set; }

    /// <summary>The kinds of hit that strike it.</summary>
    public List<string>? StruckBy { get; set; }
}
