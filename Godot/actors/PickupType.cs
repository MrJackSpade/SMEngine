using Engine.Content;

namespace Engine.Actors;

/// <summary>A kind of drop: which inventory amount it adds to, how much, how long it lies there, and how it looks.</summary>
/// <remarks>
/// <code>
/// { "name": "small energy", "adds_to": "energy", "then_to": "reserve_energy", "quantity": 5, "lasts_updates": 400,
///   "size": 8, "picture": "pickups/energy.png", "timeline": "pickups/energy.json", "sound": "pickup_collected" }
/// </code>
/// </remarks>
public sealed class PickupType
{
    /// <summary>The drop's name.</summary>
    public string Name { get; private init; } = "";

    /// <summary>The inventory amount it adds to, by name.</summary>
    public string AddsTo { get; private init; } = "";

    /// <summary>The inventory amount that takes what the first cannot hold, by name; empty when the rest is lost.</summary>
    public string ThenTo { get; private init; } = "";

    /// <summary>How much it adds.</summary>
    public int Quantity { get; private init; }

    /// <summary>How many updates it lies there before it is gone.</summary>
    public int LastsUpdates { get; private init; }

    /// <summary>Its width and height, in pixels.</summary>
    public int Size { get; private init; }

    /// <summary>Its picture, as a path within the assets tree; empty for none.</summary>
    public string Picture { get; private init; } = "";

    /// <summary>
    /// The data file of the timeline it is shown by, when it is animated; empty for one shown by its picture alone.
    /// A lone picture is centred on the pickup; a timeline's pictures lie where the timeline's offset puts them.
    /// </summary>
    public string Timeline { get; private init; } = "";

    /// <summary>The sound asked for as it is collected, by name; empty for none.</summary>
    public string Sound { get; private init; } = "";

    /// <summary>The file of a mod's code whose functions take the place of its pickups' own; empty for none.</summary>
    public string Code { get; private init; } = "";

    /// <summary>Whether a player carrying <paramref name="inventory"/> has a use for it: room for some of what it gives.</summary>
    /// <param name="inventory">The amounts the player holds and how much of each they can.</param>
    public bool IsUsefulTo(Inventory inventory) =>
        !inventory.IsFull(AddsTo) || (ThenTo.Length > 0 && !inventory.IsFull(ThenTo));

    /// <summary>Gives the pickup to a player carrying <paramref name="inventory"/>.</summary>
    /// <param name="inventory">What the pickup is added to; what its first amount has no room for goes to the second.</param>
    public void GiveTo(Inventory inventory)
    {
        int added = inventory.Add(AddsTo, Quantity);
        if (ThenTo.Length > 0 && added < Quantity)
            inventory.Add(ThenTo, Quantity - added);
    }

    /// <summary>The same drop, giving <paramref name="quantity"/> in place of what it gives.</summary>
    /// <param name="quantity">How much it is to add, at least 1.</param>
    public PickupType WithQuantity(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        return new PickupType
        {
            Name = Name, AddsTo = AddsTo, ThenTo = ThenTo, Quantity = quantity, LastsUpdates = LastsUpdates, Size = Size,
            Picture = Picture, Timeline = Timeline, Sound = Sound, Code = Code,
        };
    }

    /// <summary>The kind of pickup the data file at <paramref name="path"/> writes.</summary>
    /// <param name="content">The game's content, the mods played with laid over it.</param>
    /// <param name="path">The data file's path within the assets tree, as "pickups/rocket.json".</param>
    /// <exception cref="ContentException">The file cannot be read, or its values cannot make one.</exception>
    public static PickupType Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        PickupTypeData data = content.Data<PickupTypeData>(path);
        return ContentLibrary.Made(path, () => From(data));
    }

    /// <summary>The kind of pickup <paramref name="data"/> writes.</summary>
    /// <param name="data">The values as the file writes them; one that gives no size is 8 pixels each way.</param>
    /// <exception cref="InvalidDataException">It gives a quantity, a lifetime or a size that is not positive.</exception>
    public static PickupType From(PickupTypeData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var type = new PickupType
        {
            Name = data.Name,
            AddsTo = data.AddsTo,
            ThenTo = data.ThenTo ?? "",
            Quantity = data.Quantity,
            LastsUpdates = data.LastsUpdates,
            Size = data.Size ?? 8,
            Picture = data.Picture ?? "",
            Timeline = data.Timeline ?? "",
            Sound = data.Sound ?? "",
            Code = data.Code ?? "",
        };
        if (type.Quantity <= 0 || type.LastsUpdates <= 0 || type.Size <= 0)
            throw new InvalidDataException($"The pickup {data.Name} gives a quantity, a lifetime or a size that is not positive.");
        return type;
    }
}
