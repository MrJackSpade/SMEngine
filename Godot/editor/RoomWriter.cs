using Engine.Content;
using Engine.World;
using Godot;
using Engine.Json;

namespace Engine.Editor;

/// <summary>
/// Writes a room as its file (<see cref="RoomBuilder"/>), from the scene the editor holds it as: what Godot keeps of a
/// scene is what was set on each thing beyond what its class or its own scene gives it, which is what the file says. What
/// a file cannot hold is an error that names the node, never left out.
/// </summary>
/// <param name="content">The library the things' definitions and their scenes are read from.</param>
/// <param name="kinds">The kinds of thing a room may hold.</param>
public sealed class RoomWriter(ContentLibrary content, IReadOnlyList<PlacedKind> kinds)
{
    /// <summary>The kinds of thing, each by the path of its class's script, which a node of the scene is known by.</summary>
    private readonly Dictionary<string, PlacedKind> _byScript = kinds.ToDictionary(kind => kind.Script, StringComparer.Ordinal);

    /// <summary>
    /// The room <paramref name="root"/>, built for the editor (<see cref="RoomBuilder"/>), as a scene: every thing the
    /// file placed is the room's, and whatever a thing's own scene holds stays that scene's.
    /// </summary>
    /// <param name="root">The room, which is left standing for whoever built it to free.</param>
    public static PackedScene Pack(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);
        Own(root);
        var scene = new PackedScene();
        Error error = scene.Pack(root);
        return error == Error.Ok ? scene : throw new InvalidOperationException($"\"{root.Name}\" cannot be made a scene: {error}.");

        void Own(Node node)
        {
            foreach (Node child in node.GetChildren())
            {
                // What a thing's own scene holds has that thing for its owner.
                if (child.Owner is not null)
                    continue;
                child.Owner = root;
                Own(child);
            }
        }
    }

    /// <summary>The room's file, for the scene <paramref name="scene"/>.</summary>
    /// <param name="scene">The room as the editor holds it.</param>
    /// <exception cref="InvalidDataException">The scene holds something a room's file cannot: the message names the node.</exception>
    public string Write(PackedScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        SceneState state = scene.GetState();
        if (state.GetConnectionCount() > 0)
            throw new InvalidDataException($"The node \"{state.GetConnectionSource(0)}\" has the signal \"{state.GetConnectionSignal(0)}\" connected, which a room's file cannot hold.");
        var byPath = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var things = new JsonObject();
        var room = new JsonObject();
        for (int at = 0; at < state.GetNodeCount(); at++)
        {
            string name = state.GetNodeName(at);
            try
            {
                if (at == 0)
                {
                    Settings(state, at, room, new Room());
                    room.Add("things", things);
                    byPath["."] = room;
                    continue;
                }

                string parent = state.GetNodePath(at, forParent: true);
                JsonObject thing = Thing(state, at);
                if (!byPath.TryGetValue(parent, out JsonObject? on))
                    throw new InvalidDataException("is a part of a thing's own scene, which a room cannot change");
                if (on != room && on["parts"] is null)
                    on.Add("parts", new JsonObject());
                (on == room ? things : (JsonObject)on["parts"]!).Add(name, thing);
                byPath[state.GetNodePath(at)] = thing;
            }
            catch (InvalidDataException wrong)
            {
                throw new InvalidDataException($"The node \"{name}\" {wrong.Message}.", wrong);
            }
        }

        return room + "\n";
    }

    /// <summary>
    /// A thing of the room as its file writes it: its definition, for one made from a scene of its own, or else its kind,
    /// and what is set on it.
    /// </summary>
    /// <param name="state">The room's scene.</param>
    /// <param name="at">The thing's number among the scene's nodes, the room itself being 0.</param>
    /// <exception cref="InvalidDataException">It is something a room's file cannot hold; the message is to follow the node's name.</exception>
    private JsonObject Thing(SceneState state, int at)
    {
        var thing = new JsonObject();
        if (state.GetNodeGroups(at).Length > 0)
            throw new InvalidDataException($"is in the group \"{state.GetNodeGroups(at)[0]}\", which a room's file cannot hold");
        if (state.GetNodeInstance(at) is { } instance)
        {
            Node made = content.LoadScene(instance.ResourcePath).Instantiate();
            (string definition, string? setting) = DefinitionOf(state, at, made, instance.ResourcePath);
            thing.Add("definition", new JsonText(definition));
            Settings(state, at, thing, made, setting);
            return thing;
        }

        string script = Given(state, at, "script") is { } given ? PlacedSettings.ScriptOf(given) : "";
        if (script.Length == 0 && state.GetNodeType(at) != nameof(Node2D))
            throw new InvalidDataException(state.GetNodeType(at).IsEmpty ? "changes a part of a thing's own scene, which a room cannot" : $"is a {state.GetNodeType(at)}, which is no kind of thing a room is made of");
        PlacedKind kind = _byScript.TryGetValue(script, out PlacedKind? known) ? known : throw new InvalidDataException($"has the script {script}, which is no kind of thing a room is made of");
        thing.Add("kind", new JsonText(kind.Name));
        Settings(state, at, thing, kind.Make());
        return thing;
    }

    /// <summary>
    /// The definition the thing at a place of the scene is made from, and the setting that holds its path: the file it
    /// reads its values from, or else the one definition there is of its scene.
    /// </summary>
    /// <param name="state">The room's scene.</param>
    /// <param name="at">The thing's number among the scene's nodes.</param>
    /// <param name="made">A thing newly made from the same scene, for what is not set on this one.</param>
    /// <param name="scene">The path of the scene the thing is made from.</param>
    /// <returns>The definition's path in the assets tree, and the setting; null for the setting where the scene has the one definition.</returns>
    /// <exception cref="InvalidDataException">Its definition is of another scene, or its scene has not just one.</exception>
    private (string Definition, string? Setting) DefinitionOf(SceneState state, int at, Node made, string scene)
    {
        foreach (string setting in RoomBuilder.DefinedBy)
        {
            if (!PlacedSettings.Has(made, setting))
                continue;
            string property = PlacedKind.PascalCase(setting);
            string file = (Given(state, at, property) ?? made.Get(property)).AsString();
            if (file.Length == 0)
                break;
            return content.SceneOf(file) == scene ? (file, setting)
                : throw new InvalidDataException($"is made from {scene}, and its definition {file} from {content.SceneOf(file)}");
        }

        IReadOnlyList<string> definitions = content.DefinitionsOf(scene);
        return definitions.Count == 1 ? (definitions[0], null)
            : throw new InvalidDataException($"is made from {scene}, of which there are {definitions.Count} definitions");
    }

    /// <summary>Writes what is set on the thing at a place of the scene, <paramref name="made"/> being a thing of its kind, which is done with then.</summary>
    /// <param name="state">The room's scene.</param>
    /// <param name="at">The thing's number among the scene's nodes, the room itself being 0.</param>
    /// <param name="thing">What the file says of the thing, which the settings are added to.</param>
    /// <param name="made">A thing newly made, whose own values are not written; it is freed here.</param>
    /// <param name="definedBy">The setting that holds its definition's path, which is written already; null for none.</param>
    private static void Settings(SceneState state, int at, JsonObject thing, Node made, string? definedBy = null)
    {
        try
        {
            if (Given(state, at, "position") is { } position)
                thing.Add("at", new JsonArray([new JsonNumber(position.AsVector2().X), new JsonNumber(position.AsVector2().Y)]));
            for (int property = 0; property < state.GetNodePropertyCount(at); property++)
            {
                StringName name = state.GetNodePropertyName(at, property);
                if (name == "script" || name == "position")
                    continue;
                // What its class gives every one of its kind, as the light it is lit by, is not the room's.
                Variant given = state.GetNodePropertyValue(at, property);
                if (GD.VarToStr(given) == GD.VarToStr(made.Get(name)))
                    continue;
                (string setting, JsonValue value) = PlacedSettings.Written(made, name, given);
                if (setting != definedBy)
                    thing.Add(setting, value);
            }
        }
        finally
        {
            made.Free();
        }
    }

    /// <summary>What the scene sets a property of a node to; null where it leaves it as the node's class or own scene has it.</summary>
    /// <param name="state">The room's scene.</param>
    /// <param name="at">The node's number among the scene's.</param>
    /// <param name="name">The property's name, as Godot has it.</param>
    private static Variant? Given(SceneState state, int at, string name)
    {
        for (int property = 0; property < state.GetNodePropertyCount(at); property++)
        {
            if (state.GetNodePropertyName(at, property) == name)
                return state.GetNodePropertyValue(at, property);
        }

        return null;
    }
}
