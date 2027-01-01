using Engine.Content;
using Engine.Shared;

namespace Engine.World.Objects;

/// <summary>A permanent upgrade: what it grants, the message shown for it, and its picture.</summary>
/// <remarks>
/// <code>
/// { "name": "rocket tank", "grants_equipment": "", "expands": "rockets", "expands_by": 5,
///   "message": "rocket_tank", "picture": "items/rocket_tank.png" }
/// </code>
/// With the capacity it raises it gives as much more of the amount, unless "adds" says how much it gives instead or
/// "fills" has it fill the amount to its new capacity. "switches_off" lists equipment switched off as it is
/// collected: what cannot be used together with what it grants. "in_shell" may give the "sound" and the "fanfare" of
/// one held in a shell (<see cref="Item.LiesInShell"/>), each its own where not given.
/// </remarks>
public sealed class ItemType
{
    /// <summary>The item's name.</summary>
    public string Name { get; private init; } = "";

    /// <summary>The equipment it gives, by name; empty when it gives none.</summary>
    public string GrantsEquipment { get; private init; } = "";

    /// <summary>The inventory amount whose capacity it raises, by name; empty when it raises none.</summary>
    public string Expands { get; private init; } = "";

    /// <summary>How much it raises that capacity by.</summary>
    public int ExpandsBy { get; private init; }

    /// <summary>How much of that amount it gives along with the capacity.</summary>
    public int Adds { get; private init; }

    /// <summary>Whether it fills that amount to its new capacity.</summary>
    public bool Fills { get; private init; }

    /// <summary>The equipment switched off as it is collected, by name.</summary>
    public IReadOnlyList<string> SwitchesOff { get; private init; } = [];

    /// <summary>The name of the message shown when it is collected; empty for none.</summary>
    public string Message { get; private init; } = "";

    /// <summary>
    /// The name of the message shown in <see cref="Message"/>'s place the first time an item of this type is taken, as
    /// one that says what it does and how it is used; empty for the same message every time. That one has been taken
    /// is a fact of the game (<see cref="FirstTakenFact"/>).
    /// </summary>
    public string FirstMessage { get; private init; } = "";

    /// <summary>The fact recorded as the first item of this type is taken, where it has a message for that.</summary>
    public string FirstTakenFact => $"first {Name} taken";

    /// <summary>Its picture, as a path within the assets tree; empty for none.</summary>
    public string Picture { get; private init; } = "";

    /// <summary>The data file of the timeline that shows it, in place of its one picture; empty for none.</summary>
    public string Timeline { get; private init; } = "";

    /// <summary>The music played while its message shows, by name; empty for none.</summary>
    public string Fanfare { get; private set; } = "";

    /// <summary>How many updates its message stays up before it can be dismissed.</summary>
    public int MessageHoldUpdates { get; private init; }

    /// <summary>Whether it is counted among the world's items in the share of them found.</summary>
    public bool IsCounted { get; private init; } = true;

    /// <summary>The sound of it being collected, by name; empty for none.</summary>
    public string Sound { get; private set; } = "";

    /// <summary>
    /// The sound it is announced by where a game announces its items briefly, with no fanfare ("brief_sound"), by name;
    /// empty for a type whose data gives none, which a game that announces briefly refuses.
    /// </summary>
    public string BriefSound { get; private init; } = "";

    /// <summary>The channel <see cref="BriefSound"/> is heard on ("brief_sound_channel"): the items' own unless its data names another.</summary>
    public string BriefSoundChannel { get; private init; } = ItemAnnouncement.ItemsChannel;

    /// <summary>
    /// The kind as it is collected from a shell (<see cref="Item.LiesInShell"/>): itself, but for the sound and the
    /// fanfare its data's "in_shell" gives.
    /// </summary>
    public ItemType InShell { get; private set; } = null!;

    /// <summary>
    /// The kinds of hit whose strike on the item as it lies raises a room object, which takes one of the room's object
    /// places for one turn and does nothing more ("struck_by"); none for an item nothing strikes.
    /// </summary>
    public IReadOnlyList<HitKind> StruckBy { get; private init; } = [];

    /// <summary>The kind of item the data file at <paramref name="path"/> writes.</summary>
    /// <param name="content">The library the file is read through, with any mods laid over it.</param>
    /// <param name="path">The file's path in the assets, which an error names.</param>
    /// <exception cref="ContentException">The file cannot be read, or its values cannot make one.</exception>
    public static ItemType Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        ItemTypeData data = content.Data<ItemTypeData>(path);
        return ContentLibrary.Made(path, () => From(data));
    }

    /// <summary>The kind of item <paramref name="data"/> writes.</summary>
    /// <param name="data">The file's values; one that raises a capacity and does not say what it gives gives as much as it raises it by.</param>
    /// <exception cref="InvalidDataException">It grants nothing, or gives less than nothing or more than the capacity it raises.</exception>
    public static ItemType From(ItemTypeData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var type = new ItemType
        {
            Name = data.Name,
            GrantsEquipment = data.GrantsEquipment ?? "",
            Expands = data.Expands ?? "",
            ExpandsBy = data.ExpandsBy ?? 0,
            Adds = data.Adds ?? data.ExpandsBy ?? 0,
            Fills = data.Fills ?? false,
            SwitchesOff = data.SwitchesOff ?? [],
            Message = data.Message ?? "",
            FirstMessage = data.FirstMessage ?? "",
            Picture = data.Picture ?? "",
            Timeline = data.Timeline ?? "",
            Fanfare = data.Fanfare ?? "",
            MessageHoldUpdates = data.MessageHoldUpdates ?? 0,
            IsCounted = data.Uncounted is not true,
            Sound = data.Sound ?? "",
            BriefSound = data.BriefSound ?? "",
            BriefSoundChannel = data.BriefSoundChannel ?? ItemAnnouncement.ItemsChannel,
            StruckBy = [.. (data.StruckBy ?? []).Select(kind => new HitKind(kind))],
        };
        if (type.GrantsEquipment.Length == 0 && type.Expands.Length == 0)
            throw new InvalidDataException($"The item {data.Name} grants nothing.");
        if (type.ExpandsBy < 0)
            throw new InvalidDataException($"The item {data.Name} expands by a negative amount.");
        if (type.Adds < 0 || type.Adds > type.ExpandsBy)
            throw new InvalidDataException($"The item {data.Name} gives less than nothing, or more than the capacity it raises.");
        type.InShell = type;
        if (data.InShell is { } shell)
        {
            var inShell = (ItemType)type.MemberwiseClone();
            inShell.Sound = shell.Sound ?? type.Sound;
            inShell.Fanfare = shell.Fanfare ?? type.Fanfare;
            inShell.InShell = inShell;
            type.InShell = inShell;
        }

        return type;
    }
}
