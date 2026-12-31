using System.Globalization;
using Godot;
using Engine.Json;

namespace Engine.World;

/// <summary>
/// The settings a room's file gives the things it places: each is a property the thing's class shows in Godot's editor
/// (<c>[Export]</c>), by its name in lower-case words joined by underscores, its value written as JSON and turned into
/// the property's own type here, and back as a room is saved from the editor. A choice is written as its word, a thing
/// beside it in the room by its name, a place, a size or a rectangle as the array of its numbers, and a condition as
/// the question it asks (<see cref="Condition"/>).
/// </summary>
public static class PlacedSettings
{
    /// <summary>One setting of a class: the property it is, and what its values are.</summary>
    /// <param name="Property">The property as Godot knows it, by which its value is set and read.</param>
    /// <param name="Type">What kind of value Godot keeps it as.</param>
    /// <param name="Hint">What the editor is told of its values, by which a whole number that is a choice is known.</param>
    /// <param name="HintText">The rest of what the editor is told: a choice's words, or what an array's items are.</param>
    /// <param name="Class">The class of an object it holds; empty for any other kind, or where <paramref name="HintText"/> names it.</param>
    private sealed record Setting(StringName Property, Variant.Type Type, PropertyHint Hint, string HintText, string Class)
    {
        /// <summary>The words of a choice, each with its value; none for a setting that is no choice.</summary>
        public IReadOnlyList<(string Word, long Value)> Choices { get; } = Type == Variant.Type.Int && Hint == PropertyHint.Enum ? ChoicesIn(HintText) : [];

        /// <summary>The words of a choice and their values, as Godot writes them for the editor.</summary>
        /// <param name="text">The choices parted by commas, each a name and, after a colon, its value; one with no value is one more than the last.</param>
        /// <returns>Each word as files write it, in lower-case words joined by underscores, with its value.</returns>
        private static List<(string, long)> ChoicesIn(string text)
        {
            var choices = new List<(string, long)>();
            long next = 0;
            foreach (string choice in text.Split(','))
            {
                int colon = choice.LastIndexOf(':');
                string name = colon < 0 ? choice : choice[..colon];
                long value = colon < 0 ? next : long.Parse(choice[(colon + 1)..], CultureInfo.InvariantCulture);
                choices.Add((PlacedKind.SnakeCase(name.Replace(" ", "", StringComparison.Ordinal)), value));
                next = value + 1;
            }

            return choices;
        }
    }

    /// <summary>The settings of each class asked about so far, by its name, or the path of its script in the editor (<see cref="ClassOf"/>). A class's settings are the program's and never change.</summary>
    private static readonly Dictionary<string, IReadOnlyDictionary<string, Setting>> Known = new(StringComparer.Ordinal);

    /// <summary>The one setting every placed thing has that is Godot's own and no class's: whether it is shown.</summary>
    private static readonly Setting Visible = new("visible", Variant.Type.Bool, PropertyHint.None, "", "");

    /// <summary>Every setting of the class of <paramref name="thing"/>, by its name in files; found the first time one of the class is asked about, and kept.</summary>
    /// <param name="thing">An object of the class, whose list of properties Godot gives; what is drawn has <see cref="Visible"/> besides.</param>
    private static IReadOnlyDictionary<string, Setting> SettingsOf(GodotObject thing)
    {
        string of = ClassOf(thing);
        lock (Known)
        {
            if (Known.TryGetValue(of, out IReadOnlyDictionary<string, Setting>? known))
                return known;
            var settings = new Dictionary<string, Setting>(StringComparer.Ordinal);
            foreach (Godot.Collections.Dictionary property in thing.GetPropertyList())
            {
                const PropertyUsageFlags exported = PropertyUsageFlags.ScriptVariable | PropertyUsageFlags.Storage;
                if (((PropertyUsageFlags)property["usage"].AsInt64() & exported) != exported)
                    continue;
                string name = property["name"].AsString();
                settings.Add(PlacedKind.SnakeCase(name), new Setting(name, (Variant.Type)property["type"].AsInt64(),
                    (PropertyHint)property["hint"].AsInt64(), property["hint_string"].AsString(), property["class_name"].AsString()));
            }

            if (thing is CanvasItem)
                settings.Add("visible", Visible);
            return Known[of] = settings;
        }
    }

    /// <summary>
    /// What tells the class of <paramref name="thing"/>. The editor makes no object of a class that does not run in it, and
    /// stands Godot's own in its place, which holds the class's settings: that one is told by its script.
    /// </summary>
    /// <param name="thing">A placed thing or a resource, as the game or the editor made it.</param>
    /// <returns>The class's full name; or the path of its script, where the object is the editor's stand-in for one.</returns>
    private static string ClassOf(GodotObject thing)
    {
        // Godot's own classes are in its namespace alone, and no class of the engine's or a game's is.
        Type type = thing.GetType();
        return type.Namespace != typeof(GodotObject).Namespace ? type.FullName! : ScriptOf(thing.GetScript());
    }

    /// <summary>
    /// The scripts asked about, kept: Godot still finds a script the collector has taken the managed half of, and the next
    /// object made of its class then fails to find it.
    /// </summary>
    private static readonly Dictionary<string, Script> Scripts = new(StringComparer.Ordinal);

    /// <summary>The path of the script <paramref name="script"/> is; empty for none.</summary>
    /// <param name="script">What Godot gives as an object's script; nothing for an object with none.</param>
    internal static string ScriptOf(Variant script)
    {
        if (script.As<Script>() is not { } found)
            return "";
        lock (Scripts)
            Scripts[found.ResourcePath] = found;
        return found.ResourcePath;
    }

    /// <summary>Whether <paramref name="thing"/> has a setting named <paramref name="name"/>.</summary>
    /// <param name="thing">An object of the class asked about, whatever its own values are.</param>
    /// <param name="name">A setting's name as a room's file writes it, as "data_file".</param>
    public static bool Has(GodotObject thing, string name)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return SettingsOf(thing).ContainsKey(name);
    }

    /// <summary>Gives the setting <paramref name="name"/> of <paramref name="thing"/> the value <paramref name="value"/>, the setting being written at <paramref name="at"/> in its file.</summary>
    /// <param name="thing">What the value is set on, at once.</param>
    /// <param name="name">The setting's name as a room's file writes it.</param>
    /// <param name="value">What the file gives it.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">The thing has no such setting, or it cannot have the value.</exception>
    private static void Give(GodotObject thing, string name, JsonValue value, string at)
    {
        (StringName property, Variant read) = Read(thing, name, value, at);
        thing.Set(property, read);
    }

    /// <summary>
    /// The property the setting <paramref name="name"/> of a thing of <paramref name="thing"/>'s class is, and
    /// <paramref name="value"/> as that property takes it, the setting being written at <paramref name="at"/> in its file:
    /// what <see cref="Give"/> gives, read once for every room built of a file (<see cref="RoomBuilder"/>).
    /// </summary>
    /// <param name="thing">An object of the class, asked for its settings and not changed.</param>
    /// <param name="name">The setting's name as a room's file writes it.</param>
    /// <param name="value">What the file gives it; null only for a setting that holds an object, which then holds none.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">The thing has no such setting, or it cannot have the value.</exception>
    public static (StringName Property, Variant Value) Read(GodotObject thing, string name, JsonValue value, string at)
    {
        ArgumentNullException.ThrowIfNull(thing);
        ArgumentNullException.ThrowIfNull(value);
        if (!SettingsOf(thing).TryGetValue(name, out Setting? setting))
            throw Wrong(at, value, $"is no setting of a {PlacedKind.SnakeCase(thing.GetType().Name)}");
        return (setting.Property, Read(setting, value, at));
    }

    /// <summary>The setting the property <paramref name="property"/> of <paramref name="thing"/> is, and <paramref name="value"/> as a room's file writes it there.</summary>
    /// <param name="thing">An object of the class, asked for its settings and not for their values.</param>
    /// <param name="property">The property as Godot knows it, as a scene saved from the editor names it.</param>
    /// <param name="value">What the scene sets it to.</param>
    /// <exception cref="InvalidDataException">The property is no setting, or a room's file cannot hold the value.</exception>
    public static (string Name, JsonValue Value) Written(GodotObject thing, StringName property, Variant value)
    {
        ArgumentNullException.ThrowIfNull(thing);
        foreach ((string name, Setting setting) in SettingsOf(thing))
        {
            if (setting.Property == property)
                return (name, Write(setting, value));
        }

        throw new InvalidDataException($"sets \"{property}\", which a room's file cannot hold");
    }

    /// <summary>The failure of a value the file gives, to be thrown: where it is written, its line, and what is wrong with it.</summary>
    /// <param name="at">The place in the file, as "things.Flyer.starts_facing".</param>
    /// <param name="value">The value at fault, asked for its line alone.</param>
    /// <param name="what">What is wrong, read on after the place, as "is not text".</param>
    private static JsonReadException Wrong(string at, JsonValue value, string what) => new(at, value.Line, what);

    /// <summary>What the file gives a setting, as the setting's property takes it.</summary>
    /// <param name="setting">The setting, whose type says what the value must be.</param>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">The setting cannot have the value, or is of a type a room's file cannot hold.</exception>
    private static Variant Read(Setting setting, JsonValue value, string at)
    {
        // Null is the setting left as having nothing: a condition none, as a mod takes one away.
        if (value is JsonNull)
            return setting.Type is Variant.Type.Object ? default : throw Wrong(at, value, "is null, which it cannot be");
        switch (setting.Type)
        {
            case Variant.Type.Bool:
                return Flag(value, at);
            case Variant.Type.Int when setting.Choices.Count > 0:
                string word = Text(value, at);
                foreach ((string choice, long number) in setting.Choices)
                {
                    if (choice == word)
                        return number;
                }

                throw Wrong(at, value, $"is \"{word}\", which is none of {string.Join(", ", setting.Choices.Select(choice => $"\"{choice.Word}\""))}");
            case Variant.Type.Int:
                return Whole(value, at);
            case Variant.Type.Float:
                return Number(value, at);
            case Variant.Type.String:
                return Text(value, at);
            case Variant.Type.StringName:
                return new StringName(Text(value, at));
            case Variant.Type.NodePath:
                return BesideIt(Text(value, at));
            case Variant.Type.Vector2:
                double[] place = Numbers(value, 2, at);
                return new Vector2((float)place[0], (float)place[1]);
            case Variant.Type.Vector2I:
                return Cell(value, at);
            case Variant.Type.Rect2I:
                return Rectangle(value, at);
            case Variant.Type.PackedInt32Array:
                return Items(value, at).Select((item, index) => Whole(item, $"{at}[{index}]")).ToArray();
            case Variant.Type.PackedStringArray:
                return Items(value, at).Select((item, index) => Text(item, $"{at}[{index}]")).ToArray();
            case Variant.Type.Dictionary:
                var counts = new Godot.Collections.Dictionary<string, int>();
                foreach ((string key, JsonValue count) in Members(value, at))
                    counts[key] = Whole(count, $"{at}.{key}");
                return counts;
            case Variant.Type.Array:
                return List(setting, value, at);
            case Variant.Type.Object:
                return ResourceOf(setting.Class.Length > 0 ? setting.Class : setting.HintText, value, at);
            default:
                throw Wrong(at, value, $"is a {setting.Type}, which a room's file cannot hold");
        }
    }

    /// <summary>An array of the type its setting's property holds, without which the property takes nothing.</summary>
    /// <param name="setting">The setting, whose hint says what its items are.</param>
    /// <param name="value">An array; or, for a room's versions and its rules, an object of them by name.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    private static Variant List(Setting setting, JsonValue value, string at)
    {
        (Variant.Type type, string of) = ItemsOf(setting);
        if (type == Variant.Type.Object && of == nameof(RoomVersion))
        {
            // In order, those with a condition before those with none, which would be chosen before any after it.
            return new Godot.Collections.Array<RoomVersion>(Named<RoomVersion>(value, at).OrderBy(version => version.When is null));
        }

        if (type == Variant.Type.Object && of == nameof(MomentRule))
            return new Godot.Collections.Array<MomentRule>(Named<MomentRule>(value, at));
        if (type == Variant.Type.Object && of == nameof(RoomLayer))
            return new Godot.Collections.Array<RoomLayer>(Named<RoomLayer>(value, at));
        IReadOnlyList<JsonValue> items = Items(value, at);
        string At(int index) => $"{at}[{index}]";
        return type switch
        {
            Variant.Type.String => new Godot.Collections.Array<string>(items.Select((item, index) => Text(item, At(index)))),
            Variant.Type.NodePath => new Godot.Collections.Array<NodePath>(items.Select((item, index) => BesideIt(Text(item, At(index))))),
            Variant.Type.Vector2I => new Godot.Collections.Array<Vector2I>(items.Select((item, index) => Cell(item, At(index)))),
            Variant.Type.Rect2I => new Godot.Collections.Array<Rect2I>(items.Select((item, index) => Rectangle(item, At(index)))),
            Variant.Type.Object when of == nameof(Condition) => new Godot.Collections.Array<Condition>(items.Select((item, index) => ConditionOf(item, At(index)))),
            Variant.Type.Object when of == nameof(RelayRule) => new Godot.Collections.Array<RelayRule>(items.Select((item, index) => Filled(new RelayRule(), item, At(index)))),
            _ => throw Wrong(at, value, $"is a list of {type}, which a room's file cannot hold"),
        };
    }

    /// <summary>What the items of a setting's array are: Godot writes it in the property's hint, as "type/hint:class".</summary>
    /// <param name="setting">A setting that holds an array.</param>
    /// <returns>The kind of value each item is, and the class of an object; an empty class for any other kind.</returns>
    private static (Variant.Type Type, string Class) ItemsOf(Setting setting)
    {
        string[] parts = setting.HintText.Split(':', 2);
        return ((Variant.Type)int.Parse(parts[0].Split('/')[0], CultureInfo.InvariantCulture), parts.Length > 1 ? parts[1] : "");
    }

    /// <summary>Things each by a name, as a room's versions and its rules are, for a mod to change one, add another or take one away (null) by it.</summary>
    /// <typeparam name="T">The class of each, which keeps its name as its resource's.</typeparam>
    /// <param name="value">The object of them, by name.</param>
    /// <param name="at">Where it is written, which an error names; empty for a file that is itself the object.</param>
    /// <returns>Them all, in the file's order.</returns>
    internal static List<T> Named<T>(JsonValue value, string at)
        where T : Resource, new()
    {
        var named = new List<T>();
        foreach ((string name, JsonValue each) in Members(value, at))
        {
            if (each is not JsonNull)
                named.Add(Filled(new T { ResourceName = name }, each, at.Length == 0 ? name : $"{at}.{name}"));
        }

        return named;
    }

    /// <summary>The object a setting holds, of the one class a room's file can write alone: a condition.</summary>
    /// <param name="of">The class the setting holds, by its name in code.</param>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">The class is another, or the value is no condition.</exception>
    private static Variant ResourceOf(string of, JsonValue value, string at) => of switch
    {
        nameof(Condition) => ConditionOf(value, at),
        _ => throw Wrong(at, value, $"is a {of}, which a room's file cannot hold"),
    };

    /// <summary><paramref name="resource"/> given each setting the file gives it.</summary>
    /// <typeparam name="T">Its class, whose settings the file's members are.</typeparam>
    /// <param name="resource">A new one, which keeps its own value for each setting the file leaves out.</param>
    /// <param name="value">The object of its settings, by name.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <returns>The same object.</returns>
    private static T Filled<T>(T resource, JsonValue value, string at)
        where T : Resource
    {
        foreach ((string name, JsonValue given) in Members(value, at))
            Give(resource, name, given, $"{at}.{name}");
        return resource;
    }

    /// <summary>
    /// A condition: an object whose one member is the question, by the name of its kind (<see cref="ConditionKind"/>),
    /// and what it is about: a name or a number, the conditions it joins, or true for a question about nothing.
    /// </summary>
    /// <param name="value">What the file gives, as { "fact_recorded": "planet_awake" }.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is not one question, is none there is, or is about what no question is.</exception>
    internal static Condition ConditionOf(JsonValue value, string at)
    {
        IReadOnlyList<KeyValuePair<string, JsonValue>> members = Members(value, at);
        if (members.Count != 1)
            throw Wrong(at, value, "is not one question");
        (string word, JsonValue about) = members[0];
        ConditionKind kind = default;
        bool known = false;
        foreach (ConditionKind each in Enum.GetValues<ConditionKind>())
        {
            if (PlacedKind.SnakeCase(each.ToString()) == word)
                (kind, known) = (each, true);
        }

        at = $"{at}.{word}";
        if (!known)
            throw Wrong(at, about, "is no question");
        return about switch
        {
            JsonText text => new Condition { Kind = kind, About = text.Value },
            JsonArray parts => new Condition { Kind = kind, Parts = [.. parts.Items.Select((part, index) => ConditionOf(part, $"{at}[{index}]"))] },
            JsonBoolean { Value: true } => new Condition { Kind = kind },
            _ => throw Wrong(at, about, "is not what a question is about"),
        };
    }

    /// <summary>A condition as a room's file writes it (<see cref="ConditionOf"/> reads it back).</summary>
    /// <param name="condition">The question, with those it joins, however deep.</param>
    private static JsonObject Written(Condition condition)
    {
        JsonValue about = condition.Kind is ConditionKind.All or ConditionKind.Any or ConditionKind.None
            ? new JsonArray([.. condition.Parts.Select(Written)])
            : condition.About.Length > 0 ? new JsonText(condition.About) : new JsonBoolean(true);
        return new JsonObject().Add(PlacedKind.SnakeCase(condition.Kind.ToString()), about);
    }

    /// <summary>A room's version or a rule as a room's file writes it: only the settings that are not as a new one has them.</summary>
    /// <param name="resource">The version or the rule, whose own name is not written here.</param>
    /// <exception cref="InvalidDataException">It is of another class, or has a setting a room's file cannot hold.</exception>
    private static JsonObject Written(Resource resource)
    {
        var written = new JsonObject();
        using Resource plain = resource switch
        {
            RoomVersion => new RoomVersion(),
            RelayRule => new RelayRule(),
            MomentRule => new MomentRule(),
            RoomLayer => new RoomLayer(),
            _ => throw new InvalidDataException($"holds a {resource.GetType().Name}, which a room's file cannot hold"),
        };
        foreach ((string name, Setting setting) in SettingsOf(resource))
        {
            Variant value = resource.Get(setting.Property);
            if (GD.VarToStr(value) != GD.VarToStr(plain.Get(setting.Property)))
                written.Add(name, Write(setting, value));
        }

        return written;
    }

    /// <summary>A setting's value as a room's file writes it, which reads back as the same value.</summary>
    /// <param name="setting">The setting, whose type says how its value is written.</param>
    /// <param name="value">What its property holds.</param>
    /// <exception cref="InvalidDataException">A room's file cannot hold a value of that type, or one of its named items has no name.</exception>
    private static JsonValue Write(Setting setting, Variant value)
    {
        switch (setting.Type)
        {
            case Variant.Type.Bool:
                return new JsonBoolean(value.AsBool());
            case Variant.Type.Int when setting.Choices.Count > 0:
                return new JsonText(setting.Choices.First(choice => choice.Value == value.AsInt64()).Word);
            case Variant.Type.Int:
                return new JsonNumber(value.AsInt64());
            case Variant.Type.Float:
                return new JsonNumber(value.AsDouble());
            case Variant.Type.String or Variant.Type.StringName:
                return new JsonText(value.AsString());
            case Variant.Type.NodePath:
                return new JsonText(NameOf(value.AsNodePath()));
            case Variant.Type.Vector2:
                Vector2 vector = value.AsVector2();
                return Array(vector.X, vector.Y);
            case Variant.Type.Vector2I:
                Vector2I cell = value.AsVector2I();
                return Array(cell.X, cell.Y);
            case Variant.Type.Rect2I:
                Rect2I area = value.AsRect2I();
                return Array(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y);
            case Variant.Type.PackedInt32Array:
                return new JsonArray([.. value.AsInt32Array().Select(item => new JsonNumber(item))]);
            case Variant.Type.PackedStringArray:
                return new JsonArray([.. value.AsStringArray().Select(item => new JsonText(item))]);
            case Variant.Type.Dictionary:
                var counts = new JsonObject();
                foreach ((Variant key, Variant count) in value.AsGodotDictionary())
                    counts.Add(key.AsString(), new JsonNumber(count.AsInt64()));
                return counts;
            case Variant.Type.Object when value.AsGodotObject() is null:
                return new JsonNull();
            case Variant.Type.Object when value.AsGodotObject() is Condition condition:
                return Written(condition);
            case Variant.Type.Array when ItemsOf(setting).Class is nameof(RoomVersion) or nameof(MomentRule) or nameof(RoomLayer):
                var named = new JsonObject();
                foreach (Variant each in value.AsGodotArray())
                {
                    var resource = (Resource)each.AsGodotObject();
                    string name = resource.ResourceName.Length > 0 ? resource.ResourceName : throw new InvalidDataException($"has one of its {setting.Property} with no name (its resource's name)");
                    named.Add(name, Written(resource));
                }

                return named;
            case Variant.Type.Array:
                Variant.Type type = ItemsOf(setting).Type;
                return new JsonArray([.. value.AsGodotArray().Select(item => item.Obj is Condition part ? Written(part)
                    : item.Obj is Resource resource ? Written(resource) : Write(setting with { Type = type }, item))]);
            default:
                throw new InvalidDataException($"gives \"{setting.Property}\" a {setting.Type}, which a room's file cannot hold");
        }

        static JsonArray Array(params double[] numbers) => new([.. numbers.Select(number => new JsonNumber(number))]);
    }

    /// <summary>The path a thing finds another by that stands beside it: every thing of a room stands beside the others.</summary>
    /// <param name="name">What the room calls the other; empty for no thing, whose path is empty too.</param>
    private static NodePath BesideIt(string name) => new(name.Length == 0 ? "" : "../" + name);

    /// <summary>What a room's file calls the thing a path finds, as <see cref="BesideIt"/> makes one of it.</summary>
    /// <param name="path">A path from one thing of the room to another beside it; empty for none.</param>
    /// <exception cref="InvalidDataException">What it finds does not stand beside the thing.</exception>
    private static string NameOf(NodePath path)
    {
        string text = path.ToString();
        if (text.Length == 0)
            return "";
        return text.StartsWith("../", StringComparison.Ordinal) && !text[3..].StartsWith("..", StringComparison.Ordinal)
            ? text[3..]
            : throw new InvalidDataException($"names \"{text}\", which does not stand beside it");
    }

    /// <summary>The words of a value that must be text.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is not text.</exception>
    internal static string Text(JsonValue value, string at) => ((value as JsonText) ?? throw Wrong(at, value, "is not text")).Value;

    /// <summary>Whether a value that must be true or false is true.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is neither.</exception>
    internal static bool Flag(JsonValue value, string at) => ((value as JsonBoolean) ?? throw Wrong(at, value, "is not true or false")).Value;

    /// <summary>The number of a value that must be one, whole or not.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is not a number.</exception>
    internal static double Number(JsonValue value, string at) => ((value as JsonNumber) ?? throw Wrong(at, value, "is not a number")).Value;

    /// <summary>The number of a value that must be a whole one of 32 bits.</summary>
    /// <param name="value">What the file gives; 2.0 is a whole number too.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is no number, has a fraction, or is too large.</exception>
    private static int Whole(JsonValue value, string at)
    {
        double number = Number(value, at);
        return number == Math.Floor(number) && number is >= int.MinValue and <= int.MaxValue ? (int)number : throw Wrong(at, value, "is not a whole number");
    }

    /// <summary>The values in one that must be an array, in order.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is not an array.</exception>
    internal static IReadOnlyList<JsonValue> Items(JsonValue value, string at) => ((value as JsonArray) ?? throw Wrong(at, value, "is not a list")).Items;

    /// <summary>The names and values in one that must be an object, in the file's order.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is not an object.</exception>
    private static IReadOnlyList<KeyValuePair<string, JsonValue>> Members(JsonValue value, string at) =>
        ((value as JsonObject) ?? throw Wrong(at, value, "is not an object")).Members;

    /// <summary>The numbers in an array that must hold just so many.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="count">How many it must hold.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is no array of that many numbers.</exception>
    internal static double[] Numbers(JsonValue value, int count, string at)
    {
        IReadOnlyList<JsonValue> items = Items(value, at);
        return items.Count == count ? [.. items.Select((item, index) => Number(item, $"{at}[{index}]"))] : throw Wrong(at, value, $"is not {count} numbers");
    }

    /// <summary>The whole numbers across and down of an array that must be the two.</summary>
    /// <param name="value">What the file gives, as [3, 1].</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is no array of two whole numbers.</exception>
    internal static Vector2I Cell(JsonValue value, string at)
    {
        int[] numbers = [.. Items(value, at).Select((item, index) => Whole(item, $"{at}[{index}]"))];
        return numbers.Length == 2 ? new Vector2I(numbers[0], numbers[1]) : throw Wrong(at, value, "is not 2 numbers");
    }

    /// <summary>The rectangle an array of four whole numbers is: its left, its top, its width and its height.</summary>
    /// <param name="value">What the file gives.</param>
    /// <param name="at">The place in the file, which an error names.</param>
    /// <exception cref="JsonReadException">It is no array of four whole numbers.</exception>
    private static Rect2I Rectangle(JsonValue value, string at)
    {
        int[] numbers = [.. Items(value, at).Select((item, index) => Whole(item, $"{at}[{index}]"))];
        return numbers.Length == 4 ? new Rect2I(numbers[0], numbers[1], numbers[2], numbers[3]) : throw Wrong(at, value, "is not 4 numbers");
    }
}
