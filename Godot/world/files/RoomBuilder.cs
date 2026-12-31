using Engine.Content;
using Godot;
using Engine.Json;

namespace Engine.World;

/// <summary>
/// Builds a room from its file, for the game and for Godot's editor alike. A room's file is JSON, in the assets tree's
/// <c>rooms</c> folder and ending <c>.room</c>: the room's own settings, and <c>things</c>, everything that stands in it
/// by name, in the order it joins the room:
/// <code>
/// { "area": "surface", "map_cell": [23, 1],
///   "versions": { "awake": { "when": { "fact_recorded": "planet_awake" }, "music": "storm" }, "otherwise": { } },
///   "things": {
///     "Terrain": { "kind": "terrain", "layout_file": "rooms/surface/first_room_in_upper_surface.json" },
///     "Flyer": { "definition": "enemies/flyer.json", "at": [120, 64], "starts_facing": "right" } } }
/// </code>
/// A thing is of a kind the room is made of (<see cref="PlacedKind"/>), or made from a definition, a data file that
/// names the scene it is made from (<see cref="ContentLibrary.SceneOf"/>); <c>at</c> is its place, <c>parts</c> the
/// things that stand on it, in the same form, and whatever else is named is a setting of its class
/// (<see cref="PlacedSettings"/>). A thing that stands in the room itself may name the <c>layer</c> of the room it is of
/// (<see cref="RoomLayer"/>): it is not made as the room is built, and the room makes it while that layer is on. Mods are laid over a room's file key by key as over any data: one adds a thing,
/// changes a setting of it, or takes it away by giving it as null.
/// </summary>
/// <param name="content">What gives the files, the mods laid over them.</param>
/// <param name="kinds">The kinds of thing a room is made of, the engine's and the game's.</param>
/// <param name="forEditing">
/// Whether the room is to be edited: what is made from a scene then keeps being that scene's, so that only what is set on
/// it is the room's own.
/// </param>
public sealed class RoomBuilder(ContentLibrary content, IReadOnlyList<PlacedKind> kinds, bool forEditing = false)
{
    /// <summary>The folder of the assets tree the rooms' files are in.</summary>
    public const string Folder = "rooms";

    /// <summary>The ending of a room's file.</summary>
    public const string Ending = ".room";

    /// <summary>What a room's file calls what a thing is, what defines it, where it stands, what stands on it, all the room's things, and the mod's code that takes the place of its own.</summary>
    internal const string Kind = "kind", Definition = "definition", At = "at", Parts = "parts", Things = "things", Code = "code";

    /// <summary>What a room's file calls the layer of the room a thing is of (<see cref="RoomLayer"/>).</summary>
    internal const string Layer = "layer";

    /// <summary>
    /// The settings a definition's path is given to, the first of them the thing made from it has: the type it is of, as an
    /// item's, or the file its values are read from. A thing with neither has no values but its scene's.
    /// </summary>
    internal static readonly string[] DefinedBy = ["type_file", "data_file"];

    /// <summary>The kinds of thing a room is made of, by what its file calls each.</summary>
    private readonly Dictionary<string, PlacedKind> _kinds = kinds.ToDictionary(kind => kind.Name, StringComparer.Ordinal);

    /// <summary>The room whose file is <paramref name="path"/> of the assets tree, named for its file.</summary>
    /// <param name="path">The file's path, as "rooms/surface/first_room.room", which the world knows the room
    /// by.</param>
    /// <returns>A new room each time, in no scene and not set up.</returns>
    /// <exception cref="ContentException">There is no such file, or what it says cannot be built.</exception>
    public Room Build(string path)
    {
        RoomPlan plan = content.Read(path, Plan);
        var root = new Room { Name = PlacedKind.PascalCase(Path.GetFileNameWithoutExtension(path)), SceneFilePath = path };
        Lay(root, plan.Steps);
        return root;
    }

    /// <summary>
    /// What a room's file says, read once (#5242): each thing, what it is made from, and its steps, each setting as the
    /// value its class takes, in the file's order; every room built of the file is made by it, as Godot makes a scene of a
    /// packed one, and the file's JSON is not read again.
    /// </summary>
    /// <param name="Steps">What is done to the room itself: its own settings in the file's order, and then the things that stand in it.</param>
    private sealed record RoomPlan(IReadOnlyList<Step> Steps);

    /// <summary>
    /// One thing of a room: what it is made from (a definition's file, or a kind) and its steps; and, for a thing only looked
    /// at (<see cref="Looks.IOnlyLook"/>), the name a look takes its place by, which the room is given in place of the thing, and
    /// whether it hands a look that takes its place what the look sees of it (<see cref="Looks.ISeenInItsPlace"/>).
    /// </summary>
    /// <param name="Name">What the room calls it.</param>
    /// <param name="Definition">The path of the definition it is made from; null for one of a kind.</param>
    /// <param name="Kind">The kind it is of; null for one made from a definition.</param>
    /// <param name="Steps">What is done to it once it is made, in order.</param>
    /// <param name="OnlyLook">What a look's <c>load_</c> function names it by; null for a thing play needs.</param>
    /// <param name="HandsSeen">Whether a look that takes its place is handed what it sees of it, not only its name.</param>
    /// <param name="Coded">Whether the room names code for it, so that it is made as the class whose members code answers.</param>
    /// <param name="Layer">The layer of the room it is of, which the room makes it for; null for a thing of none.</param>
    private sealed record Thing(string Name, string? Definition, PlacedKind? Kind, IReadOnlyList<Step> Steps, string? OnlyLook, bool HandsSeen, bool Coded, string? Layer);

    /// <summary>What is done to a thing as it is made, in the order its file says it.</summary>
    private abstract record Step;

    /// <summary>A setting given its value: a value its class's property takes, a Godot array or dictionary copied as it is given.</summary>
    /// <param name="Property">The property of the thing's class, as Godot knows it.</param>
    /// <param name="Value">The plan's own value, shared by every room built of it unless it is copied.</param>
    private sealed record Setting(StringName Property, Variant Value) : Step;

    /// <summary>Its place.</summary>
    /// <param name="At">Where it stands, in pixels from what it stands on: the room's top left, or the thing it is a part of.</param>
    private sealed record Place(Vector2 At) : Step;

    /// <summary>The things that stand on it, in order.</summary>
    /// <param name="Things">What becomes its children, in the order they join it.</param>
    private sealed record StandingOn(IReadOnlyList<Thing> Things) : Step;

    /// <summary>Reads the room's file <paramref name="text"/> into its plan: each thing made once, to know what its settings take, and let go.</summary>
    /// <param name="text">The file's JSON, as the mods laid over it leave it.</param>
    /// <exception cref="JsonReadException">It is no object, or says of a thing what cannot be.</exception>
    private RoomPlan Plan(string text)
    {
        JsonValue document = JsonValue.Parse(text);
        JsonObject room = document as JsonObject ?? throw Wrong("", document, "is not an object");
        var steps = new List<Step>();
        var root = new Room();
        try
        {
            foreach ((string name, JsonValue value) in room.Members)
            {
                if (name != Things)
                    steps.Add(SettingOf(root, name, value, name));
            }
        }
        finally
        {
            root.Free();
        }

        if (room[Things] is { } things)
            steps.Add(new StandingOn(ThingsOf(things, Things)));
        return new RoomPlan(steps);
    }

    /// <summary>Every thing of <paramref name="things"/>, in order: one a mod gives as null is taken away.</summary>
    /// <param name="things">An object of things by name: the room's, or the parts of one of them.</param>
    /// <param name="at">Where it is written, which an error names.</param>
    private List<Thing> ThingsOf(JsonValue things, string at)
    {
        var planned = new List<Thing>();
        foreach ((string name, JsonValue thing) in (things as JsonObject ?? throw Wrong(at, things, "is not an object")).Members)
        {
            if (thing is JsonNull)
                continue;
            string here = $"{at}.{name}";
            planned.Add(ThingOf(name, thing as JsonObject ?? throw Wrong(here, thing, "is not an object"), here));
        }

        return planned;
    }

    /// <summary>
    /// What the file says of one thing: what it is made from, and its steps, its definition's path given first to the setting
    /// that takes it (<see cref="DefinedBy"/>). One is made to ask what its settings take, and let go of.
    /// </summary>
    /// <param name="name">What the room calls it.</param>
    /// <param name="thing">What the file says of it.</param>
    /// <param name="at">Where it is written, which an error names.</param>
    /// <exception cref="JsonReadException">It names neither a kind nor a definition, or both, or has a setting or a place it cannot have.</exception>
    private Thing ThingOf(string name, JsonObject thing, string at)
    {
        string? file = null;
        PlacedKind? kind = null;
        Node made;
        var steps = new List<Step>();
        if (thing[Definition] is { } definition)
        {
            file = TextOf(definition, $"{at}.{Definition}");
            if (thing[Kind] is { } also)
                throw Wrong($"{at}.{Kind}", also, "is given beside a definition, which says what the thing is");
            made = content.MakeFrom(file);
            foreach (string setting in DefinedBy)
            {
                if (!PlacedSettings.Has(made, setting))
                    continue;
                steps.Add(SettingOf(made, setting, definition, $"{at}.{Definition}"));
                break;
            }
        }
        else
        {
            JsonValue named = thing[Kind] ?? throw Wrong(at, thing, $"names neither a {Kind} nor a {Definition}");
            kind = KindOf(TextOf(named, $"{at}.{Kind}"), named, $"{at}.{Kind}");
            made = kind.Make();
        }

        // A thing only looked at is known by what it is as its plan is read, so that a room built of the plan is given its
        // place and not the thing (#5311).
        // A sequence that is a mod's code is made with the code its own setting names (#5944).
        bool coded = (thing[Code] is JsonText && (made is RoomObject or Actors.Enemy)) || made is Mods.ScriptedSequence;
        string? onlyLook = made is Looks.IOnlyLook only ? only.LookName : null;
        bool handsSeen = made is Looks.ISeenInItsPlace;
        string? layer = null;
        try
        {
            foreach ((string setting, JsonValue value) in thing.Members)
            {
                switch (setting)
                {
                    case Kind or Definition:
                        break;
                    case At:
                        double[] place = PlacedSettings.Numbers(value, 2, $"{at}.{At}");
                        if (made is not Node2D)
                            throw Wrong($"{at}.{At}", value, "is the place of a thing that has none");
                        steps.Add(new Place(new Vector2((float)place[0], (float)place[1])));
                        break;
                    case Parts:
                        steps.Add(new StandingOn(ThingsOf(value, $"{at}.{Parts}")));
                        break;
                    case Layer:
                        layer = TextOf(value, $"{at}.{Layer}");
                        if (made is not (Node2D and IRoomEntity))
                            throw Wrong($"{at}.{Layer}", value, "is the layer of a thing that does not live in a room, and is of none");
                        break;
                    default:
                        steps.Add(SettingOf(made, setting, value, $"{at}.{setting}"));
                        break;
                }
            }
        }
        finally
        {
            made.Free();
        }

        return new Thing(name, file, kind, steps, onlyLook, handsSeen, coded, layer);
    }

    /// <summary>The step that gives a thing one setting, its value read as the thing's class takes it.</summary>
    /// <param name="thing">One of the class, asked for its settings and not changed.</param>
    /// <param name="name">The setting's name as the file writes it.</param>
    /// <param name="value">What the file gives it.</param>
    /// <param name="at">Where it is written, which an error names.</param>
    private static Setting SettingOf(GodotObject thing, string name, JsonValue value, string at)
    {
        (StringName property, Variant read) = PlacedSettings.Read(thing, name, value, at);
        return new Setting(property, read);
    }

    /// <summary>Makes <paramref name="parent"/> as <paramref name="steps"/> say, in order.</summary>
    /// <param name="parent">A room or a thing just made, in no scene yet.</param>
    /// <param name="steps">Its settings, its place and what stands on it.</param>
    private void Lay(Node parent, IReadOnlyList<Step> steps)
    {
        foreach (Step step in steps)
        {
            switch (step)
            {
                case Setting setting:
                    parent.Set(setting.Property, Given(setting.Value));
                    break;
                case Place place:
                    ((Node2D)parent).Position = place.At;
                    break;
                case StandingOn parts:
                    for (int at = 0; at < parts.Things.Count; at++)
                    {
                        // A thing only looked at is not made in a room played: the room is given its place, and makes it
                        // while no look takes its place (#5311), where it stands among the room's things, there when the
                        // thing would be. The editor shows it as it shows every thing.
                        Thing thing = parts.Things[at];
                        // A thing of a layer is made by the room while its layer is on; the editor shows it as it shows every thing.
                        if (thing.Layer is { } layer && !forEditing)
                        {
                            if (parent is not Room layered)
                                throw new InvalidOperationException($"\"{thing.Name}\" names the layer \"{layer}\", but stands on \"{parent.Name}\": only a thing that stands in the room itself is of a layer.");
                            layered.PlaceInLayer(layer, thing.Name, () => Made(thing));
                            continue;
                        }

                        if (!forEditing && parent is Room room && thing.OnlyLook is { } look)
                        {
                            Condition? present = thing.Steps.OfType<Setting>().FirstOrDefault(setting => setting.Property == (StringName)nameof(IPlaced.PresentWhen))?.Value.As<Condition>();
                            room.PlaceOnlyLook(thing.Name, look, () => Made(thing), present, [.. parts.Things.Skip(at + 1).Select(after => after.Name)],
                                thing.HandsSeen ? () => SeenOf(thing, room) : null);
                            continue;
                        }

                        parent.AddChild(Made(thing));
                    }

                    break;
            }
        }
    }

    /// <summary>The thing <paramref name="thing"/> says, made as its steps say, by its name.</summary>
    /// <param name="thing">What the plan says of it; with it are made the things that stand on it.</param>
    private Node Made(Thing thing)
    {
        Node made = thing.Definition is { } file ? content.MakeFrom(file, forEditing) : thing.Kind!.Make();
        if (thing.Coded && !forEditing)
            made = Mods.ModClass.Over(made);
        Lay(made, thing.Steps);
        made.Name = thing.Name;
        return made;
    }

    /// <summary>
    /// What a look that takes the place of <paramref name="thing"/>, a thing only looked at, sees of it in <paramref name="room"/>:
    /// the thing is made as its steps say, asked, and let go, never taken into the room.
    /// </summary>
    /// <param name="thing">What the plan says of a thing whose class hands a look what it sees of it.</param>
    /// <param name="room">The room it would stand in, which it may ask as it answers.</param>
    private object SeenOf(Thing thing, Room room)
    {
        Node made = Made(thing);
        try
        {
            return ((Looks.ISeenInItsPlace)made).SeenIn(room);
        }
        finally
        {
            made.Free();
        }
    }

    /// <summary>A setting's value as a thing is given it: a Godot array or dictionary its own copy, as each room built of a file had before, any other the plan's.</summary>
    /// <param name="value">The plan's value, which is left as it is.</param>
    private static Variant Given(Variant value) => value.VariantType switch
    {
        Variant.Type.Array => value.AsGodotArray().Duplicate(),
        Variant.Type.Dictionary => value.AsGodotDictionary().Duplicate(),
        _ => value,
    };

    /// <summary>The kind of thing a room's file calls <paramref name="name"/>.</summary>
    /// <param name="name">The kind's name as the file writes it.</param>
    /// <param name="value">The value that names it, for the line an error gives.</param>
    /// <param name="at">Where it is written, which an error names.</param>
    /// <exception cref="JsonReadException">A room is made of no such kind.</exception>
    private PlacedKind KindOf(string name, JsonValue value, string at) =>
        _kinds.TryGetValue(name, out PlacedKind? kind) ? kind : throw Wrong(at, value, $"is \"{name}\", which is no kind of thing a room is made of");

    /// <summary>The words of a value that must be text: a kind's name or a definition's path.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">Where it is written, which an error names.</param>
    /// <exception cref="JsonReadException">It is not text.</exception>
    private static string TextOf(JsonValue value, string at) => ((value as JsonText) ?? throw Wrong(at, value, "is not text")).Value;

    /// <summary>The failure of something the file says, to be thrown: where it is written, its line, and what is wrong with it.</summary>
    /// <param name="at">The place in the file, as "things.Flyer.kind"; empty for the whole file.</param>
    /// <param name="value">The value at fault, asked for its line alone.</param>
    /// <param name="what">What is wrong, read on after the place, as "is not an object".</param>
    private static JsonReadException Wrong(string at, JsonValue value, string what) => new(at, value.Line, what);
}
