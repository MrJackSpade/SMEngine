using Engine.Actors;
using Engine.Core;
using Engine.Tests.Content;
using Engine.Tests.Core;

namespace Engine.Tests.Actors;

/// <summary>Checks of the loadout: pieces of equipment in a limited number of slots (<see cref="Inventory.Slot"/>).</summary>
public sealed class LoadoutChecks
{
    /// <summary>Three pieces for slots and one that goes by its switch.</summary>
    private const string Equipment = """
        { "equipment": {
            "feather": { "grants": { "air_jump": true }, "for_slots": true },
            "magnet": { "grants": { "draws_coins": true }, "for_slots": true },
            "spikes": { "grants": { "wall_grip": true }, "for_slots": true },
            "boots": { "grants": { "high_jump": true } } } }
        """;

    /// <summary>An inventory that goes by that equipment, owns all of it and has two slots.</summary>
    private static Inventory Carrying(TempAssets assets)
    {
        assets.With("equipment.json", Equipment);
        var inventory = new Inventory();
        inventory.GoBy(EquipmentAbilities.Read(assets.Library, "equipment.json"));
        foreach (string piece in (string[])["feather", "magnet", "spikes", "boots"])
            inventory.Collect(piece);
        inventory.SetSlots(2);
        return inventory;
    }

    /// <summary>A piece for slots grants nothing until it is in one, and nothing again once it is out; a piece that goes by its switch is as it was.</summary>
    [Check]
    public void APieceForSlotsGrantsOnlyWhileItIsInOne()
    {
        using var assets = new TempAssets();
        Inventory inventory = Carrying(assets);

        Expect.True(inventory.Can("high_jump"));
        Expect.False(inventory.Can("air_jump"), "owned, and in no slot");

        Expect.True(inventory.Slot("feather"));
        Expect.True(inventory.Can("air_jump"));

        Expect.True(inventory.Unslot("feather"));
        Expect.False(inventory.Can("air_jump"));
        Expect.False(inventory.Unslot("feather"));
    }

    /// <summary>The slots are limited: with all of them full another piece does not go in until one comes out.</summary>
    [Check]
    public void NoMorePiecesGoInThanThereAreSlots()
    {
        using var assets = new TempAssets();
        Inventory inventory = Carrying(assets);

        Expect.True(inventory.Slot("feather"));
        Expect.False(inventory.Slot("feather"), "it is in one already");
        Expect.True(inventory.Slot("magnet"));
        Expect.False(inventory.Slot("spikes"));
        Expect.False(inventory.Can("wall_grip"));

        inventory.Unslot("feather");
        Expect.True(inventory.Slot("spikes"));
        Expect.Equal("magnet spikes", string.Join(" ", inventory.Slotted));
        Expect.Throws<InvalidOperationException>(() => inventory.Slot("boots"));
        Expect.Throws<InvalidOperationException>(() => inventory.Slot("never owned"));
        Expect.Throws<InvalidOperationException>(() => inventory.SetSlots(1));
    }

    /// <summary>A player made anew who takes all another carried has its loadout too.</summary>
    [Check]
    public void ALoadoutIsTakenWithAllTheRest()
    {
        using var assets = new TempAssets();
        Inventory inventory = Carrying(assets);
        inventory.Slot("magnet");
        var anew = new Inventory();

        anew.TakeAllOf(inventory);

        Expect.Equal("2 magnet", $"{anew.Slots} {string.Join(" ", anew.Slotted)}");
        Expect.True(anew.Can("draws_coins"));
    }

    /// <summary>What is in the slots is kept in a saved game and put back, and a save of a player with nothing in one says nothing of slots.</summary>
    [Check]
    public void WhatIsInTheSlotsIsSavedAndPutBack()
    {
        using var game = new StandInGame();
        GameSession session = game.Session;
        game.Assets.With("equipment.json", Equipment);
        session.Player.Inventory.GoBy(EquipmentAbilities.Read(game.Assets.Library, "equipment.json"));
        session.Player.Inventory.Collect("magnet");
        game.Step(1);
        Expect.True(SaveData.Capture(session, "b", "West").Slotted is null);

        session.Player.Inventory.SetSlots(2);
        session.Player.Inventory.Slot("magnet");
        SaveData save = SaveData.Capture(session, "b", "West");
        session.BeginAgain();
        save.ApplyTo(session);

        Expect.True(session.Player.Inventory.IsSlotted("magnet"));
        session.Player.Free();
    }
}
