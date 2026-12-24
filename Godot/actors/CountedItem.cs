using Engine.Content;
using Engine.Core;
using Engine.Values;

namespace Engine.Actors;

/// <summary>What an item's data says it does (<see cref="ItemEffectData"/>), done to a player.</summary>
public static class ItemEffect
{
    /// <summary>Does <paramref name="effect"/>: raises the most of the amounts it expands, adds to those it adds to, gives its equipment and records its facts, in that order.</summary>
    /// <param name="effect">What is done.</param>
    /// <param name="inventory">What the player carries.</param>
    /// <param name="progress">What the game remembers.</param>
    public static void Apply(ItemEffectData effect, Inventory inventory, Progress progress)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(progress);
        foreach ((string amount, int by) in effect.Expands ?? [])
            inventory.SetCapacity(amount, inventory.Capacity(amount) + by);
        foreach ((string amount, int quantity) in effect.Adds ?? [])
            inventory.Add(amount, quantity);
        foreach (string equipment in effect.Grants ?? [])
            inventory.Collect(equipment);
        foreach (string fact in effect.Records ?? [])
            progress.Record(fact);
    }

    /// <summary>Whether the player has room for all of every amount <paramref name="effect"/> adds, once it has raised what it raises.</summary>
    /// <param name="effect">What would be done.</param>
    /// <param name="inventory">What the player carries.</param>
    public static bool HasRoomFor(ItemEffectData effect, Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(inventory);
        return (effect.Adds ?? []).All(adds =>
            inventory.Amount(adds.Key) + adds.Value <= inventory.Capacity(adds.Key) + (effect.Expands?.GetValueOrDefault(adds.Key) ?? 0));
    }
}

/// <summary>
/// An item the player holds a number of and uses up one at a time, as its data file has it: the amount of the
/// inventory that counts it, and what one does when used.
/// <code>
/// { "amount": "potions", "when_used": { "adds": { "energy": 50 } } }
/// </code>
/// How many the player holds is that amount, which is picked up, dropped by enemies, bought and saved as any amount
/// is. When and from where one is used is the game's: its screen or its play calls <see cref="Use"/>.
/// </summary>
public sealed class CountedItem
{
    /// <summary>What the file gives.</summary>
    private readonly CountedItemData _data;

    /// <summary>One that is as <paramref name="data"/> has it.</summary>
    private CountedItem(CountedItemData data) => _data = data;

    /// <summary>The amount of the inventory that is how many the player holds.</summary>
    public string Amount => _data.Amount;

    /// <summary>The item the file at <paramref name="path"/> describes.</summary>
    /// <param name="content">The game's content, the mods played with laid over it.</param>
    /// <param name="path">The data file's path within the assets tree.</param>
    /// <exception cref="ContentException">The file cannot be read, or names no amount.</exception>
    public static CountedItem Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        CountedItemData data = content.Data<CountedItemData>(path);
        return data.Amount.Length > 0 ? new CountedItem(data) : throw new ContentException(path, "names no amount that counts it.");
    }

    /// <summary>Uses one, if the player holds one, and returns whether they did: one fewer is held, and what it does is done.</summary>
    /// <param name="inventory">What the player carries.</param>
    /// <param name="progress">What the game remembers.</param>
    public bool Use(Inventory inventory, Progress progress)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        if (inventory.Amount(Amount) < 1 || !inventory.Spend(Amount, 1))
            return false;
        ItemEffect.Apply(_data.WhenUsed, inventory, progress);
        return true;
    }
}
