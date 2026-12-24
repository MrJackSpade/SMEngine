using Engine.Actors;
using Engine.Core;
using Engine.Tests.Content;

namespace Engine.Tests.Actors;

/// <summary>Checks of currencies and items held by count, of what an item's data says it does, and of buying from a shop (<see cref="Shop"/>, <see cref="CountedItem"/>).</summary>
public sealed class EconomyChecks
{
    /// <summary>A player who can hold coins and potions, with 100 coins and 40 of 99 energy.</summary>
    private static Inventory Purse()
    {
        var inventory = new Inventory();
        inventory.SetCapacity(Inventory.Energy, 99);
        inventory.Restore(Inventory.Energy, 40);
        inventory.SetCapacity("coins", 999);
        inventory.Add("coins", 100);
        inventory.SetCapacity("gems", 9);
        inventory.SetCapacity("potions", 2);
        return inventory;
    }

    /// <summary>A shop of three wares.</summary>
    private const string Wares = """
        { "wares": {
            "potion": { "price": { "coins": 30 }, "gives": { "adds": { "potions": 1 } } },
            "purse": { "price": { "coins": 50, "gems": 1 }, "gives": { "expands": { "coins": 500 }, "records": ["bought_purse"] } },
            "boots": { "price": { "coins": 60 }, "gives": { "grants": ["boots"] } } } }
        """;

    /// <summary>A ware is bought for all of its price, and gives what its data says; the wares are offered in the file's order.</summary>
    [Check]
    public void AWareIsBoughtForItsPriceAndGivesWhatItsDataSays()
    {
        using var assets = new TempAssets().With("shops/smith.json", Wares);
        Shop shop = Shop.Read(assets.Library, "shops/smith.json");
        Inventory inventory = Purse();
        var progress = new Progress();

        Expect.Equal("potion purse boots", string.Join(" ", shop.Wares));
        Expect.True(shop.Buy(inventory, progress, "potion"));
        Expect.Equal(70, inventory.Amount("coins"));
        Expect.Equal(1, inventory.Amount("potions"));

        Expect.True(shop.Buy(inventory, progress, "boots"));
        Expect.Equal(10, inventory.Amount("coins"));
        Expect.True(inventory.Can("boots"));
        Expect.Throws<ArgumentException>(() => shop.Buy(inventory, progress, "sword"));
    }

    /// <summary>A price in two currencies is paid whole or not at all, and a ware there is no room for is not sold.</summary>
    [Check]
    public void NothingIsTakenForAWareThatCannotBeBought()
    {
        using var assets = new TempAssets().With("shops/smith.json", Wares);
        Shop shop = Shop.Read(assets.Library, "shops/smith.json");
        Inventory inventory = Purse();
        var progress = new Progress();

        Expect.False(shop.CanBuy(inventory, "purse"), "there are coins enough and no gem");
        Expect.False(shop.Buy(inventory, progress, "purse"));
        Expect.Equal(100, inventory.Amount("coins"));
        Expect.False(progress.Has("bought_purse"));

        inventory.Add("gems", 1);
        Expect.True(shop.Buy(inventory, progress, "purse"));
        Expect.Equal("50 0 1499", $"{inventory.Amount("coins")} {inventory.Amount("gems")} {inventory.Capacity("coins")}");
        Expect.True(progress.Has("bought_purse"));

        inventory.Add("potions", 2);
        Expect.False(shop.Buy(inventory, progress, "potion"), "there is no room for another");
        Expect.Equal(50, inventory.Amount("coins"));
    }

    /// <summary>An item held by count is used up one at a time, each doing what its data says, and none is used with none held.</summary>
    [Check]
    public void AnItemHeldByCountIsUsedUpOneAtATime()
    {
        using var assets = new TempAssets().With("carried/potion.json", """{ "amount": "potions", "when_used": { "adds": { "energy": 50 } } }""");
        CountedItem potion = CountedItem.Read(assets.Library, "carried/potion.json");
        Inventory inventory = Purse();
        var progress = new Progress();

        Expect.False(potion.Use(inventory, progress), "none is held");
        Expect.Equal(40, inventory.Amount(Inventory.Energy));

        inventory.Add("potions", 2);
        Expect.True(potion.Use(inventory, progress));
        Expect.Equal("1 90", $"{inventory.Amount("potions")} {inventory.Amount(Inventory.Energy)}");
        Expect.True(potion.Use(inventory, progress));
        Expect.Equal("0 99", $"{inventory.Amount("potions")} {inventory.Amount(Inventory.Energy)}");
        Expect.False(potion.Use(inventory, progress));
    }
}
