using Engine.Content;
using Engine.Core;
using Engine.Values;

namespace Engine.Actors;

/// <summary>
/// What a shop sells, as its data file has it, and the rule of buying: each ware by a name, with what it costs, in any
/// of the game's currencies, and what the buyer gets.
/// <code>
/// { "wares": {
///     "potion": { "price": { "coins": 30 }, "gives": { "adds": { "potions": 1 } } },
///     "bigger_purse": { "price": { "coins": 200, "gems": 1 }, "gives": { "expands": { "coins": 500 }, "records": ["bought_purse"] } } } }
/// </code>
/// A currency is an amount of the inventory, as an item held by count is. A ware is bought when all of its price can be
/// paid and there is room for all it adds; then the price is taken and what it gives is done. The shop's screen, and
/// how the player comes to it, are the game's.
/// </summary>
public sealed class Shop
{
    /// <summary>What the file gives.</summary>
    private readonly ShopData _data;

    /// <summary>One that sells what <paramref name="data"/> has.</summary>
    private Shop(ShopData data) => _data = data;

    /// <summary>The wares' names, in the order they are offered.</summary>
    public IReadOnlyList<string> Wares => [.. _data.Wares.Keys];

    /// <summary>The shop the file at <paramref name="path"/> describes.</summary>
    /// <param name="content">The game's content, the mods played with laid over it.</param>
    /// <param name="path">The data file's path within the assets tree.</param>
    /// <exception cref="ContentException">The file cannot be read.</exception>
    public static Shop Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new Shop(content.Data<ShopData>(path));
    }

    /// <summary>What <paramref name="ware"/> costs: how much of each currency, by the amount's name.</summary>
    /// <param name="ware">The ware, by its name.</param>
    /// <exception cref="ArgumentException">The shop sells none by that name.</exception>
    public IReadOnlyDictionary<string, int> PriceOf(string ware) => Of(ware).Price;

    /// <summary>Whether the player can buy <paramref name="ware"/> now: they can pay all of its price, and have room for all it adds.</summary>
    /// <param name="inventory">What the player carries.</param>
    /// <param name="ware">The ware, by its name.</param>
    /// <exception cref="ArgumentException">The shop sells none by that name.</exception>
    public bool CanBuy(Inventory inventory, string ware)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        WareData sold = Of(ware);
        return inventory.CanSpendAll(sold.Price) && ItemEffect.HasRoomFor(sold.Gives, inventory);
    }

    /// <summary>Buys <paramref name="ware"/>, if the player can, and returns whether they did: its price is taken, and what it gives is done.</summary>
    /// <param name="inventory">What the player carries.</param>
    /// <param name="progress">What the game remembers.</param>
    /// <param name="ware">The ware, by its name.</param>
    /// <exception cref="ArgumentException">The shop sells none by that name.</exception>
    public bool Buy(Inventory inventory, Progress progress, string ware)
    {
        if (!CanBuy(inventory, ware))
            return false;
        WareData sold = Of(ware);
        inventory.SpendAll(sold.Price);
        ItemEffect.Apply(sold.Gives, inventory, progress);
        return true;
    }

    /// <summary>The ware named.</summary>
    /// <param name="ware">Its name.</param>
    /// <exception cref="ArgumentException">The shop sells none by that name.</exception>
    private WareData Of(string ware) => _data.Wares.TryGetValue(ware, out WareData? sold)
        ? sold
        : throw new ArgumentException($"The shop sells no \"{ware}\"; it sells: {string.Join(", ", _data.Wares.Keys)}.", nameof(ware));
}
