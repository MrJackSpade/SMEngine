using System.Diagnostics.CodeAnalysis;
using Engine.Collision;
using Engine.Content;
using Engine.Scripting;
using Engine.Shared;
using Godot;

namespace Engine.Mods;

/// <summary>A thing whose data may name a mod's code, once it knows its data.</summary>
internal interface IHasModCode
{
    /// <summary>What the code is read from, and its file, empty for none; null while the thing does not know its data yet.</summary>
    (ContentLibrary Content, string File)? ModCode { get; }
}

/// <summary>
/// Whose data names mods' code for what is made for them and has no data of its own, as a player's states: each class of
/// those that mods' code may override is made by its generated <c>Of</c>, which is given this first.
/// </summary>
public interface INamesModCode
{
    /// <summary>The code named for things of <paramref name="kind"/>, what it is read from and its file; null for none.</summary>
    /// <param name="kind">The kind's name to code.</param>
    (ContentLibrary Content, string File)? CodeFor(string kind);
}

/// <summary>A thing made as the class generated from its own, whose members a mod's code answers (<see cref="ModOverridableAttribute"/>).</summary>
internal interface IModded
{
    /// <summary>The kind of thing it is to code.</summary>
    string ModKind { get; }

    /// <summary>The name of the class it is made from, the one marked <see cref="ModOverridableAttribute"/>, as that class's own name is.</summary>
    string OverriddenName { get; }

    /// <summary>Its code; null until it is first asked for anything once the thing knows its data.</summary>
    ModPart? Code { get; }

    /// <summary>The failure of its code, which gives no function <paramref name="name"/>, without which the thing can do nothing.</summary>
    /// <param name="name">The function's name.</param>
    ModCodeException Lacks(string name) => Code!.Lacks(name);

    /// <summary>Has the code forget it, as it leaves the tree.</summary>
    void LetGoOfCode();
}

/// <summary>What a thing of a generated class has of its mod's code, and how each of its members asks it.</summary>
internal struct ModSide
{
    /// <summary>Whether the code is being opened, which asks the thing for its data: what it asks is the game's own.</summary>
    private bool _opens;

    /// <summary>Whether the thing's data is known to name no code, so that none is looked for until it is let go of.</summary>
    private bool _none;

    /// <summary>The code; null until it is first asked for once the thing knows its data, and once the thing has left the tree.</summary>
    public ModPart? Part { get; private set; }

    /// <summary>Whether the code of <paramref name="thing"/> has a function <paramref name="name"/>, by which it answers the member of that name.</summary>
    /// <param name="thing">The thing.</param>
    /// <param name="name">The member's name to code.</param>
    /// <param name="part">The code, where it has the function.</param>
    /// <param name="asked">The function's number in it.</param>
    public bool Asks(object thing, string name, [NotNullWhen(true)] out ModPart? part, out int asked)
    {
        if (Part is null && !_opens && !_none)
        {
            _opens = true;
            try
            {
                (Part, _none) = ModClass.Open(thing);
            }
            finally
            {
                _opens = false;
            }
        }

        part = Part;
        int? found = part is null || part.IsToAnswerItself(name) ? null : part.Find(name);
        asked = found ?? 0;
        return found is not null;
    }

    /// <summary>Has the code forget the thing.</summary>
    public void LetGo()
    {
        Part?.LetGo();
        (Part, _none) = (null, false);
    }
}

/// <summary>The class generated from one mods' code may override, which a thing whose data names code is made as.</summary>
public sealed class ModClass
{
    /// <summary>Makes a thing of the class.</summary>
    private readonly Func<GodotObject> _make;

    /// <summary>The script Godot knows the class by, once it has been asked for.</summary>
    private Script? _script;

    /// <summary>The scenes made over so far, each with the class of the thing at its root, by the paths of the scenes they are of.</summary>
    private static readonly Dictionary<string, PackedScene> Scenes = new(StringComparer.Ordinal);

    /// <summary>A class whose things <paramref name="make"/> makes.</summary>
    /// <param name="make">Makes one, in no tree.</param>
    private ModClass(Func<GodotObject> make) => _make = make;

    /// <summary>
    /// The class <typeparamref name="T"/>. Godot finds its constructors by name; a game compiled ahead of time keeps them, as it
    /// keeps the whole of the project's own assembly, which the generated classes are in (GodotProject.props).
    /// </summary>
    /// <typeparam name="T">The generated class.</typeparam>
    public static ModClass Of<T>()
        where T : GodotObject, new() => new(static () => new T());

    /// <summary>Makes a thing of the class, in no tree.</summary>
    public GodotObject Make() => _make();

    /// <summary>The code of <paramref name="thing"/>, which its data names; and whether its data is known, and names none.</summary>
    /// <param name="thing">A thing of a generated class.</param>
    internal static (ModPart? Code, bool None) Open(object thing) =>
        ((IHasModCode)thing).ModCode is not { } code ? (null, false) : code.File.Length > 0 ? (new ModPart(code.Content, code.File, thing), false) : (null, true);

    /// <summary>The part of <paramref name="thing"/> code names.</summary>
    /// <param name="thing">The thing, a node with colliders.</param>
    /// <param name="name">What the code gave: the name of one of them.</param>
    /// <exception cref="ArgumentException">It has no part of the name.</exception>
    internal static Collider Part(object thing, ModValue name) =>
        World.EntityNode.CollidersOf((Node)thing).FirstOrDefault(part => part.Name == name.Text) ?? throw new ArgumentException($"It has no part \"{name.Text}\".");

    /// <summary>The end of a move code made in place of the game's own, of which code says only whether it was stopped.</summary>
    /// <param name="blocked">What the code gave: true for a move that was stopped.</param>
    internal static MoveResult Moved(ModValue blocked) => new(Pixels.Zero, blocked.Boolean, blocked.Boolean, null);

    /// <summary>A hit code has <paramref name="thing"/> do.</summary>
    /// <param name="thing">The thing whose hit it is, an enemy.</param>
    /// <param name="damage">What the code gave for the damage.</param>
    /// <param name="kinds">What the code gave for the hit's kinds, with a space between each.</param>
    internal static Hit HitOf(object thing, ModValue damage, ModValue kinds) =>
        new(ModValues.WholeNumber(damage), HitSide.Enemies, [.. kinds.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static kind => new HitKind(kind))]) { Source = thing };

    /// <summary>The scene at <paramref name="path"/> with the thing at its root of the class generated from its own.</summary>
    /// <param name="path">The scene's path in the project.</param>
    /// <param name="plain">The scene as the project has it.</param>
    /// <returns>The scene, made the first time it is asked for.</returns>
    /// <exception cref="InvalidOperationException">Mods' code cannot override what is at its root.</exception>
    internal static PackedScene SceneOf(string path, PackedScene plain)
    {
        if (Scenes.TryGetValue(path, out PackedScene? made))
            return made;
        Node root = Over(plain.Instantiate());
        var scene = new PackedScene();
        Error error = scene.Pack(root);
        root.Free();
        if (error != Error.Ok)
            throw new InvalidOperationException($"\"{path}\" could not be made over for mods' code: {error}.");
        return Scenes[path] = scene;
    }

    /// <summary>The class a thing of <paramref name="type"/> is made as where its data names code.</summary>
    /// <param name="type">The game's own class.</param>
    /// <exception cref="InvalidOperationException">Mods' code cannot override it.</exception>
    internal static ModClass For(Type type) => ModApi.ClassFor(type) ?? throw new InvalidOperationException($"Mods' code cannot override a {type.Name}.");

    /// <summary><paramref name="node"/>, just made as the game's own, as the class generated from its own.</summary>
    /// <param name="node">The thing, in no room yet; one that is of such a class already is given back.</param>
    /// <exception cref="InvalidOperationException">Mods' code cannot override it.</exception>
    internal static Node Over(Node node) => node is IModded ? node : For(node.GetType()).Recast(node);

    /// <summary><paramref name="node"/> as a thing of the class, its settings and all beneath it as they are.</summary>
    /// <param name="node">A thing of the class this one is generated from, whose own object is let go of.</param>
    /// <returns>The same node of Godot's, as the new object of it.</returns>
    private Node Recast(Node node)
    {
        var settings = new List<(StringName Name, Variant Value)>();
        foreach (Godot.Collections.Dictionary property in node.GetPropertyList())
        {
            if (((PropertyUsageFlags)property["usage"].AsInt64()).HasFlag(PropertyUsageFlags.ScriptVariable | PropertyUsageFlags.Storage))
                settings.Add((property["name"].AsStringName(), node.Get(property["name"].AsStringName())));
        }

        ulong id = node.GetInstanceId();
        node.SetScript(ScriptOf());
        var made = (Node)GodotObject.InstanceFromId(id)!;
        foreach ((StringName name, Variant value) in settings)
            made.Set(name, value);
        return made;
    }

    /// <summary>The script Godot knows the class by, which it has of any thing of it.</summary>
    private Script ScriptOf()
    {
        if (_script is not null)
            return _script;
        GodotObject one = Make();
        _script = one.GetScript().As<Script>() ?? throw new InvalidOperationException($"Godot has no script for a {one.GetType().Name}.");
        one.Free();
        return _script;
    }
}
