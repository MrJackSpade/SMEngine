using Engine.Shared;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Engine.Tests.World;

/// <summary>What the world's index takes of a room a check makes by code, which has no file to read it from.</summary>
public static class BuiltRooms
{
    /// <summary>
    /// The outline of <paramref name="room"/>, known as <paramref name="scene"/>, each of its exits as
    /// <paramref name="authored"/> gives it from what the engine's would be, or as that where it is not given.
    /// </summary>
    /// <param name="scene">The name the index knows the room by.</param>
    /// <param name="room">The room, whose exits and entry points stand straight under it and whose items may lie at any depth.</param>
    /// <param name="authored">Gives an exit's entry, from the exit and the engine's own entry for it; null for the engine's own of every one.</param>
    public static RoomOutline OutlineOf(string scene, Room room, Func<RoomExit, AuthoredExit, AuthoredExit>? authored = null) => new(
        scene, new RoomPlace(room.Area, room.MapCell), [.. room.MapCells], room.MapCellSize,
        [.. room.GetChildren().OfType<RoomExit>().Select(exit => authored?.Invoke(exit, Authored(scene, exit)) ?? Authored(scene, exit))],
        [.. Descendants(room).OfType<Item>().Select(item => new RoomOutline.OutlinedItem(item.Name, item.RememberedAs, item.TypeFile, At: ""))],
        [.. room.GetChildren().OfType<EntryPoint>().Select(entry => entry.Name.ToString())]);

    /// <summary>An exit as the engine's index has it: itself, where it leads, or null where it leads nowhere, and where one arrives by it.</summary>
    /// <param name="scene">The name the index knows its room by.</param>
    /// <param name="exit">The exit, as the check made it.</param>
    private static AuthoredExit Authored(string scene, RoomExit exit) => new(
        new ExitRef(scene, exit.Name), exit.LeadsToRoom.Length == 0 ? null : new ExitRef(exit.LeadsToRoom, exit.LeadsToExit), exit.ArrivalPoint);

    /// <summary>Every node beneath one, at any depth, each before those beneath it.</summary>
    /// <param name="node">The node, itself left out.</param>
    private static IEnumerable<Node> Descendants(Node node) => node.GetChildren().SelectMany(child => Descendants(child).Prepend(child));
}
