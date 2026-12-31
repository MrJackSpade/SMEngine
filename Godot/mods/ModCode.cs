using Engine.Content;
using Engine.Scripting;

namespace Engine.Mods;

/// <summary>
/// The code of the mods laid over the assets (#4979): each folder laid has its own, apart from the others', opened when a
/// file of it is first asked for. What is laid changing begins another, and what was made from this one keeps it.
/// </summary>
public sealed class ModCode
{
    /// <summary>The code opened so far, by the folder it is laid from and whether it is the folder's looks' code.</summary>
    private readonly Dictionary<(string Folder, bool Looks), ModThings> _byFolder = new(new FolderComparer());

    /// <summary>The files of code run so far, by where each is on disk, with the number of its functions in its mod's code.</summary>
    private readonly Dictionary<string, (ModThings Things, int Module)> _files = new(StringComparer.Ordinal);

    /// <summary>
    /// The functions of the file of code at <paramref name="path"/>, held by the folder at <paramref name="folder"/> as
    /// <paramref name="file"/>, run as <c>require</c> runs it, so that a file one file requires and another loads is one;
    /// <paramref name="source"/> gives the text of each file of the folder's code by its path (#5242). A look's code is run in
    /// a state of the folder's code of its own (<see cref="ModCodeFor.Looks"/>).
    /// </summary>
    /// <param name="path">The file's path in the mod.</param>
    /// <param name="folder">The folder on disk the mod is laid from.</param>
    /// <param name="file">The file's full path on disk.</param>
    /// <param name="source">Gives a file's text, by its path in the mod; it throws for one there is not.</param>
    /// <param name="option">Whether the mod's option of an id is on; it throws for one the mod has not.</param>
    /// <param name="forLooks">Whether it is a look's code, not code that plays.</param>
    /// <returns>The mod's code, and the number in it of the file's functions.</returns>
    /// <exception cref="ModCodeException">The code cannot be run.</exception>
    internal (ModThings Things, int Module) Load(string path, string folder, string file, Func<string, string> source, Func<string, bool> option, bool forLooks)
    {
        if (_files.TryGetValue(file, out (ModThings Things, int Module) loaded))
            return loaded;
        if (!_byFolder.TryGetValue((folder, forLooks), out ModThings? things))
            _byFolder[(folder, forLooks)] = things = new ModThings(folder, source, option, HungScript.Watch, forLooks);
        loaded = (things, things.Code.Require(path));
        _files[file] = loaded;
        return loaded;
    }

    /// <summary>Folders compared as the player's file system may name one folder: in any case.</summary>
    private sealed class FolderComparer : IEqualityComparer<(string Folder, bool Looks)>
    {
        /// <inheritdoc/>
        public bool Equals((string Folder, bool Looks) x, (string Folder, bool Looks) y) =>
            x.Looks == y.Looks && string.Equals(x.Folder, y.Folder, StringComparison.OrdinalIgnoreCase);

        /// <inheritdoc/>
        public int GetHashCode((string Folder, bool Looks) obj) => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Folder), obj.Looks);
    }

    /// <summary>Lets go of what code was given of things that are gone, as a room and what stood in it go.</summary>
    internal void LetGoOfGone()
    {
        foreach (ModThings things in _byFolder.Values)
            things.LetGoOfGone();
    }
}

/// <summary>One of the game's functions, as a mod's code calls it: what it was given, the thing it is called on first, and where its results go; how many there are.</summary>
/// <param name="mod">The mod's code that calls it, which knows the things its values are.</param>
/// <param name="given">What the code gave, the thing first.</param>
/// <param name="results">Where the results are written, from the first on.</param>
/// <returns>How many results were written.</returns>
internal delegate int OfferedToMods(ModThings mod, ReadOnlySpan<ModValue> given, Span<ModValue> results);

/// <summary>One mod's code, and the game's things it knows, each by its handle.</summary>
public sealed class ModThings
{
    /// <summary>Found before any mod's code is opened, a look's among them, which every one is through this class.</summary>
    static ModThings() => FindLuau();

#if TOOLS
    /// <summary>Whether Luau's library has been found.</summary>
    private static bool _luauFound;
#endif

    /// <summary>
    /// In the editor's builds alone, loads Luau's library from the folder Godot builds into, once, and has every call of it go
    /// there. The editor loads the game's assembly from memory, so .NET knows no folder to find the library in beside it; an
    /// exported game has it linked in, and asks for none. Its functions are called through the library as loaded, each found
    /// by its name (<see cref="LuauMod.UseLibrary"/>): no resolver is told of an assembly, which would be reflection. What opens
    /// Luau's code without this class, as a check of a mod's Luau alone does, asks for it first.
    /// </summary>
    internal static void FindLuau()
    {
#if TOOLS
        if (_luauFound)
            return;
        // Found once, as code is let go of after Godot has closed.
        string folder = Godot.ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/");
        LuauMod.UseLibrary(System.Runtime.InteropServices.NativeLibrary.Load(folder + (OperatingSystem.IsWindows() ? "engine_luau.dll" : OperatingSystem.IsMacOS() ? "libengine_luau.dylib" : "libengine_luau.so")));
        _luauFound = true;
#endif
    }

    /// <summary>
    /// The version of what the game offers mods' code, which a mod's manifest says its code is written for: one more with
    /// every change that code written for the one before would not bear.
    /// </summary>
    public const int Api = 1;

    /// <summary>The things the code knows, by the numbers of their handles.</summary>
    private readonly Dictionary<int, object> _things = [];

    /// <summary>The handle of each thing the code knows, by the thing itself, not by what it equals.</summary>
    private readonly Dictionary<object, ModHandle> _handles = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Opens the code of the mod laid from the folder at <paramref name="folder"/>, offering it what each kind of thing does
    /// for code (<see cref="ModApi"/>); <paramref name="source"/> gives the text of each of its files of code by its path, as
    /// <c>require</c> asks for one (#5242).
    /// </summary>
    /// <param name="folder">The folder on disk, which the code's errors name.</param>
    /// <param name="source">Gives a file's text, by its path in the mod; it throws for one there is not.</param>
    /// <param name="option">Whether the mod's option of an id is on; it throws for one the mod has not.</param>
    public ModThings(string folder, Func<string, string> source, Func<string, bool> option)
        : this(folder, source, option, HungScript.Watch)
    {
    }

    /// <summary>Opens it with <paramref name="goesOn"/> told how long a call of it goes on (<see cref="LuauMod"/>): for code run off the game's own thread (#5242).</summary>
    /// <param name="folder">The folder on disk, which the code's errors name.</param>
    /// <param name="source">Gives a file's text, by its path in the mod; it throws for one there is not.</param>
    /// <param name="option">Whether the mod's option of an id is on; it throws for one the mod has not.</param>
    /// <param name="goesOn">Given the code and how long a call of it has gone on, in milliseconds, or null as the call ends.</param>
    public ModThings(string folder, Func<string, string> source, Func<string, bool> option, Action<LuauMod, long?> goesOn)
        : this(folder, source, option, goesOn, forLooks: false)
    {
    }

    /// <summary>
    /// Opens it, offering it what a look's code is offered and nothing else where <paramref name="forLooks"/>
    /// (<see cref="ModCodeFor.Looks"/>), and otherwise what code that plays is.
    /// </summary>
    /// <param name="folder">The folder on disk, which the code's errors name.</param>
    /// <param name="source">Gives a file's text, by its path in the mod; it throws for one there is not.</param>
    /// <param name="option">Whether the mod's option of an id is on; it throws for one the mod has not.</param>
    /// <param name="goesOn">Given the code and how long a call of it has gone on, in milliseconds, or null as the call ends.</param>
    /// <param name="forLooks">Whether it is a look's code, not code that plays.</param>
    internal ModThings(string folder, Func<string, string> source, Func<string, bool> option, Action<LuauMod, long?> goesOn, bool forLooks)
    {
        Source = source;
        Option = option;
        ForLooks = forLooks;
        Code = new LuauMod(folder, goesOn, source);
        Code.Offer("option", (given, results) =>
        {
            results[0] = ModValue.Of(option(ModValues.At(given, 0).Text));
            return 1;
        });
        if (forLooks)
            ModApi.OfferToLooks(this);
        else
            ModApi.OfferTo(this);
    }

    /// <summary>Whether it is a look's code (<see cref="ModCodeFor.Looks"/>), which knows things of a look's kinds alone.</summary>
    public bool ForLooks { get; }

    /// <summary>The text of each of the mod's files of code, by its path.</summary>
    public Func<string, string> Source { get; }

    /// <summary>Whether the mod's option of an id is on, which its code asks by <c>option</c>; it throws for one the mod has not.</summary>
    public Func<string, bool> Option { get; }

    /// <summary>The code.</summary>
    public LuauMod Code { get; }

    /// <summary>The code's side of <paramref name="thing"/>, whose functions are those of the file of code numbered <paramref name="module"/>, laid over those offered things of <paramref name="kind"/>.</summary>
    /// <param name="module">The number of the file's functions in the code; 0 for a thing with none of the mod's.</param>
    /// <param name="kind">The kind's name to code (<see cref="ModKindAttribute.Name"/>).</param>
    /// <param name="thing">The thing, which the code does not know yet.</param>
    public ModHandle Add(int module, string kind, object thing)
    {
        Know(kind, firstUse: true);
        ModHandle handle = Code.Make(module, kind);
        _things.Add(handle.Number, thing);
        _handles[thing] = handle;
        return handle;
    }

    /// <summary>The value code is given for <paramref name="thing"/>, the same for as long as the thing is there, but for a picture or a state another each time, to be given once; none for what code knows nothing of.</summary>
    /// <param name="thing">The thing; null for nothing.</param>
    /// <exception cref="InvalidOperationException">A look's code is given a thing of a kind that is not a look's, or other code one that is.</exception>
    public ModValue HandleOf(object? thing) =>
        thing is null || ModApi.KindOf(thing) is not { } kind ? ModValue.Nil
            : ModValue.Of(_handles.TryGetValue(thing, out ModHandle known) ? known
                : ModApi.IsLent(thing) ? Lend(Fitting(kind), thing) : Add(module: 0, Fitting(kind), thing));

    /// <summary>
    /// The handle of a thing made as the code asks for it, as a picture is, which would otherwise be known for as long as the
    /// code runs: it is the code's to keep, and its number is another's once the code holds it no more.
    /// </summary>
    /// <param name="kind">The thing's kind.</param>
    /// <param name="thing">The thing.</param>
    private ModHandle Lend(string kind, object thing)
    {
        Know(kind, firstUse: true);
        ModHandle handle = Code.Make(module: 0, kind, lent: true);
        _things[handle.Number] = thing;
        return handle;
    }

    /// <summary><paramref name="kind"/>, which this code knows: a look's code knows a look's kinds alone, and other code none of them.</summary>
    /// <param name="kind">The kind's name to code (<see cref="ModKindAttribute.Name"/>).</param>
    /// <exception cref="InvalidOperationException">It does not know it.</exception>
    private string Fitting(string kind) => ModApi.IsForLooks(kind) == ForLooks ? kind
        : throw new InvalidOperationException(ForLooks ? $"A look's code is given a {kind}, which is no look's to see." : $"Code that plays is given a {kind}, which is a look's.");

    /// <summary>Forgets a thing that is gone.</summary>
    /// <param name="handle">The thing's handle: code that kept it fails as it next gives it to the game.</param>
    public void Remove(ModHandle handle)
    {
        if (_things.Remove(handle.Number, out object? thing))
            _handles.Remove(thing);
        Code.Forget(handle);
    }

    /// <summary>Forgets every thing Godot has let go of.</summary>
    internal void LetGoOfGone()
    {
        foreach ((int number, object thing) in _things.ToArray())
        {
            if (IsGone(thing))
                Remove(new ModHandle(number));
        }
    }

    /// <summary>Whether Godot has let go of a thing, or, for what a look sees of one, of the thing seen.</summary>
    /// <param name="thing">The thing; one that is no object of Godot's, nor a view of one, is never gone.</param>
    private static bool IsGone(object thing) =>
        (thing is Godot.GodotObject made && !Godot.GodotObject.IsInstanceValid(made))
        || (thing is Looks.IViewOf view && !Godot.GodotObject.IsInstanceValid(view.Seen));

    /// <summary>
    /// Answers whether the thing a look sees that the code gave first is gone (<see cref="Looks.IViewOf.Gone"/>): the one question
    /// asked of a gone thing that does not fail.
    /// </summary>
    /// <param name="given">What the code gave, the thing first.</param>
    /// <param name="results">Where the answer is written, first.</param>
    /// <returns>How many results were written: 1.</returns>
    internal int Gone(ReadOnlySpan<ModValue> given, Span<ModValue> results)
    {
        object thing = _things[ModValues.At(given, 0).Thing.Number];
        results[0] = ModValue.Of(((Looks.IViewOf)thing).Gone);
        return 1;
    }

    /// <summary>The thing a value the code gave is.</summary>
    /// <typeparam name="T">The class of thing wanted.</typeparam>
    /// <param name="value">What the code gave, which carries the number the thing was handed to it under.</param>
    /// <exception cref="ArgumentException">It is a thing of another kind, or one that is gone.</exception>
    public T The<T>(ModValue value)
        where T : class
    {
        object thing = _things[value.Thing.Number];
        if (IsGone(thing))
            throw new ArgumentException($"The {ModApi.KindOf(thing)} is gone.");
        return thing as T ?? throw new ArgumentException($"Another kind of thing than a {ModApi.KindOf(thing)} is wanted here.");
    }

    /// <summary>The thing the value at <paramref name="at"/> of those the code gave is.</summary>
    /// <typeparam name="T">The class of thing wanted.</typeparam>
    /// <param name="given">What the code gave.</param>
    /// <param name="at">The value's place, the first being 0.</param>
    /// <exception cref="ArgumentException">Fewer were given, or it is no such thing: as where a method is called with "." for ":".</exception>
    internal T The<T>(ReadOnlySpan<ModValue> given, int at)
        where T : class => The<T>(ModValues.At(given, at));

    /// <summary>Offers the code a function of things of <paramref name="kind"/>.</summary>
    /// <param name="kind">The kind's name to code.</param>
    /// <param name="name">What code calls the function.</param>
    /// <param name="function">What it does.</param>
    internal void Offer(string kind, string name, OfferedToMods function) =>
        Code.Offer(kind, name, (given, results) => function(this, given, results));

    /// <summary>The kinds the code has been given a thing of.</summary>
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    /// <summary>
    /// Offers the code what things of <paramref name="kind"/> do, the first time it is given one, where it is a kind mods' code
    /// may override: there are many of those, and a mod's code meets few.
    /// </summary>
    /// <param name="kind">The kind's name to code.</param>
    /// <param name="firstUse">Whether the code is being given a thing of it.</param>
    private void Know(string kind, bool firstUse)
    {
        if (firstUse && _used.Add(kind))
        {
            if (kind == GamesOwn)
                Know(kind);
            ModApi.OfferOverridable(this, kind);
        }
    }

    /// <summary>What a thing the code knows nothing of is to it: something to keep and to give back.</summary>
    private const string GamesOwn = "games_own";

    /// <summary>
    /// The value code is given for something of a class mods' code may override, whatever it is: a thing of a kind the code
    /// knows as it knows it, and anything else to be kept and given back (<see cref="Kept"/>).
    /// </summary>
    /// <param name="value">What it is; null for nothing.</param>
    internal ModValue Held(object? value) =>
        value is null ? ModValue.Nil : ModApi.KindOf(value) is { } kind && ModApi.IsForLooks(kind) == ForLooks ? HandleOf(value) : ModValue.Of(Lend(GamesOwn, value));

    /// <summary>What code was given to keep (<see cref="Held"/>), given back.</summary>
    /// <typeparam name="T">The class wanted.</typeparam>
    /// <param name="value">What the code gave.</param>
    /// <exception cref="ArgumentException">It is something else, or gone.</exception>
    internal T Kept<T>(ModValue value)
    {
        object thing = _things[value.Thing.Number];
        if (IsGone(thing))
            throw new ArgumentException("What was given is gone.");
        return thing is T kept ? kept : throw new ArgumentException($"A {typeof(T).Name} is wanted here, and a {thing.GetType().Name} was given.");
    }

    /// <summary>Has the code know of things of <paramref name="kind"/>, which have no function of the game's.</summary>
    /// <param name="kind">The kind's name to code.</param>
    internal void Know(string kind) => Code.Know(kind);
}

/// <summary>What generated code does with the values that cross (<see cref="ModApi"/>).</summary>
internal static class ModValues
{
    /// <summary>The value at <paramref name="at"/>.</summary>
    /// <param name="values">What the code gave.</param>
    /// <param name="at">The value's place, the first being 0.</param>
    /// <exception cref="ArgumentException">Fewer were given.</exception>
    public static ModValue At(ReadOnlySpan<ModValue> values, int at) =>
        at < values.Length ? values[at] : throw new ArgumentException($"{at + 1} values are wanted, and {values.Length} were given.");

    /// <summary>Whether no value was given at <paramref name="at"/>, or nil was.</summary>
    /// <param name="values">What the code gave.</param>
    /// <param name="at">The value's place, the first being 0.</param>
    public static bool IsAbsent(ReadOnlySpan<ModValue> values, int at) => at >= values.Length || values[at].Kind == ModValueKind.Nil;

    /// <summary>The whole number a value is.</summary>
    /// <param name="value">The value, a number; one too large for the type given overflows.</param>
    /// <exception cref="ArgumentException">It is not whole.</exception>
    public static int WholeNumber(ModValue value) => checked((int)LongNumber(value));

    /// <inheritdoc cref="WholeNumber"/>
    public static long LongNumber(ModValue value) =>
        value.Number == Math.Floor(value.Number) ? checked((long)value.Number) : throw new ArgumentException($"A whole number is wanted, and {value.Number} was given.");

    /// <summary>Every value given from <paramref name="first"/> on, as a last parameter takes them (<c>params ModValue[]</c>).</summary>
    /// <param name="given">What the code gave.</param>
    /// <param name="first">The place of the first taken, the first given being 0.</param>
    /// <returns>The values; none where fewer were given.</returns>
    public static ModValue[] Rest(ReadOnlySpan<ModValue> given, int first) => first < given.Length ? given[first..].ToArray() : [];

    /// <summary>A table of the values of <paramref name="items"/>, by 1 to their count: a list as code holds one.</summary>
    /// <typeparam name="T">What the values are to the game.</typeparam>
    /// <param name="items">The values, in the list's order.</param>
    /// <param name="crossed">Makes each the value code is given.</param>
    public static ModValue Listed<T>(IEnumerable<T> items, Func<T, ModValue> crossed) =>
        ModValue.Of([.. items.Select((item, at) => new KeyValuePair<ModValue, ModValue>(ModValue.Of((double)(at + 1)), crossed(item)))]);

    /// <summary>A table of the values of <paramref name="items"/>, by their keys: text keyed as code keys it.</summary>
    /// <typeparam name="T">What the values are to the game.</typeparam>
    /// <param name="items">The values, each by its key.</param>
    /// <param name="crossed">Makes each the value code is given.</param>
    public static ModValue Keyed<T>(IEnumerable<KeyValuePair<string, T>> items, Func<T, ModValue> crossed) =>
        ModValue.Of([.. items.Select(item => new KeyValuePair<ModValue, ModValue>(ModValue.Of(item.Key), crossed(item.Value)))]);

    /// <summary>The list a table code gave holds: its values by 1 to their count, and nothing else.</summary>
    /// <typeparam name="T">What each value is to the game.</typeparam>
    /// <param name="value">What the code gave where a list is wanted; its keys may come in any order.</param>
    /// <param name="read">Reads each value, throwing for one it cannot.</param>
    /// <exception cref="ArgumentException">It is no table, or not a list.</exception>
    public static List<T> ListOf<T>(ModValue value, Func<ModValue, T> read)
    {
        if (value.Kind != ModValueKind.Table)
            throw new ArgumentException($"A list is wanted, and a {value.Kind} was given.");
        var items = new T[value.Entries.Count];
        foreach ((ModValue key, ModValue item) in value.Entries)
        {
            if (key.Kind != ModValueKind.Number || key.Number != Math.Floor(key.Number) || key.Number < 1 || key.Number > items.Length)
                throw new ArgumentException($"A list is wanted, its values by 1 to their count, and a table with the key {Said(key)} was given.");
            items[(int)key.Number - 1] = read(item);
        }

        return [.. items];
    }

    /// <summary>The values a table code gave holds by text, each by its key.</summary>
    /// <typeparam name="T">What each value is to the game.</typeparam>
    /// <param name="value">What the code gave where values named by text are wanted.</param>
    /// <param name="read">Reads each value, throwing for one it cannot.</param>
    /// <exception cref="ArgumentException">It is no table, or has a key that is not text.</exception>
    public static Dictionary<string, T> KeyedOf<T>(ModValue value, Func<ModValue, T> read)
    {
        if (value.Kind != ModValueKind.Table)
            throw new ArgumentException($"A table keyed by text is wanted, and a {value.Kind} was given.");
        var items = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach ((ModValue key, ModValue item) in value.Entries)
        {
            if (key.Kind != ModValueKind.Text)
                throw new ArgumentException($"A table keyed by text is wanted, and one with the key {Said(key)} was given.");
            items[key.Text] = read(item);
        }

        return items;
    }

    /// <summary>A table of <paramref name="fields"/>, each by its name.</summary>
    /// <param name="fields">The table's values, by the names code reads them by.</param>
    public static ModValue Fields(params ReadOnlySpan<(string Name, ModValue Value)> fields)
    {
        var entries = new List<KeyValuePair<ModValue, ModValue>>(fields.Length);
        foreach ((string name, ModValue value) in fields)
            entries.Add(new(ModValue.Of(name), value));
        return ModValue.Of(entries);
    }

    /// <summary>The fields of a table code gave for a record of <paramref name="record"/>, each by its name.</summary>
    /// <param name="value">What the code gave where the record is wanted; no field is judged here, only that each is named by text.</param>
    /// <param name="record">What code calls the record (<see cref="ModRecordAttribute.Name"/>), for what is said where it is wrong.</param>
    /// <exception cref="ArgumentException">It is no table, or has a key that is not text.</exception>
    public static Dictionary<string, ModValue> FieldsOf(ModValue value, string record)
    {
        if (value.Kind != ModValueKind.Table)
            throw new ArgumentException($"A {record} is wanted, and a {value.Kind} was given.");
        var fields = new Dictionary<string, ModValue>(StringComparer.Ordinal);
        foreach ((ModValue key, ModValue field) in value.Entries)
            fields[key.Kind == ModValueKind.Text ? key.Text : throw new ArgumentException($"A {record} has fields named by text, and one was given the key {Said(key)}.")] = field;
        return fields;
    }

    /// <summary>The field <paramref name="name"/> of a record of <paramref name="record"/>, which it must have.</summary>
    /// <param name="fields">The record's fields, by name.</param>
    /// <param name="name">The field's name, as code writes it.</param>
    /// <param name="record">What code calls the record, for what is said where the field is missing.</param>
    /// <exception cref="ArgumentException">It has none.</exception>
    public static ModValue Field(Dictionary<string, ModValue> fields, string name, string record) =>
        fields.TryGetValue(name, out ModValue field) && field.Kind != ModValueKind.Nil ? field : throw new ArgumentException($"A {record} has a field \"{name}\", and this one has none.");

    /// <summary>Whether a record has no field <paramref name="name"/>, or nil there.</summary>
    /// <param name="fields">The record's fields, by name.</param>
    /// <param name="name">The field's name, as code writes it.</param>
    public static bool Lacks(Dictionary<string, ModValue> fields, string name) => !fields.TryGetValue(name, out ModValue field) || field.Kind == ModValueKind.Nil;

    /// <summary>A table's key as an error names it: text in quotes, a number as it is, and anything else by its kind.</summary>
    /// <param name="key">The key found wrong, of whatever kind the code used.</param>
    private static string Said(ModValue key) => key.Kind switch
    {
        ModValueKind.Text => $"\"{key.Text}\"",
        ModValueKind.Number => key.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => key.Kind.ToString(),
    };

    /// <summary>The word a choice is to code: its name in lower-case words joined by underscores, as files write it.</summary>
    /// <typeparam name="T">The enumeration the choice is of.</typeparam>
    /// <param name="choice">The member of the enumeration code is told of.</param>
    public static ModValue Word<T>(T choice)
        where T : struct, Enum => ModValue.Of(World.PlacedKind.SnakeCase(choice.ToString()));

    /// <summary>The word a state is to code: its class's name in lower-case words joined by underscores, as a choice's is.</summary>
    /// <param name="name">What the state is called (<see cref="Engine.Actors.Components.State{TOwner}.Name"/>).</param>
    public static ModValue StateWord(string name) => ModValue.Of(World.PlacedKind.SnakeCase(name));

    /// <summary>The choice a word is.</summary>
    /// <typeparam name="T">The enumeration the choice is of.</typeparam>
    /// <param name="value">The word, as <see cref="Word{T}"/> writes it.</param>
    /// <exception cref="ArgumentException">It is none of them.</exception>
    public static T Choice<T>(ModValue value)
        where T : struct, Enum
    {
        foreach (T choice in Enum.GetValues<T>())
        {
            if (World.PlacedKind.SnakeCase(choice.ToString()) == value.Text)
                return choice;
        }

        throw new ArgumentException($"\"{value.Text}\" is none of {string.Join(", ", Enum.GetValues<T>().Select(choice => World.PlacedKind.SnakeCase(choice.ToString())))}.");
    }
}

/// <summary>
/// The code of one thing that stands in for a mod's (<see cref="ModStandInAttribute"/>): the functions of the file of code
/// its data names, each looked for once, and the thing's own side in it.
/// </summary>
public sealed class ModPart
{
    /// <summary>The functions looked for so far, by name, each by its number in the code; null for one the file has not.</summary>
    private readonly Dictionary<string, int?> _functions = new(StringComparer.Ordinal);

    /// <summary>The number of the file's functions in its mod's code.</summary>
    private readonly int _module;

    /// <summary>The file of code, by its path in the mod.</summary>
    private readonly string _file;

    /// <summary>The thing as code is given it, first in every call.</summary>
    private readonly ModValue _self;

    /// <summary>The code in <paramref name="content"/>'s file <paramref name="file"/> for <paramref name="thing"/>, run for what <paramref name="runFor"/> says.</summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="file">The file of code, by its path in the mod.</param>
    /// <param name="thing">The thing, of a kind mods' code knows.</param>
    /// <param name="runFor">Whether it is code that plays or a look's.</param>
    /// <exception cref="ContentException">No mod laid over the assets holds the file, or it is not code of that purpose.</exception>
    /// <exception cref="ModCodeException">The code cannot be run.</exception>
    public ModPart(ContentLibrary content, string file, object thing, ModCodeFor runFor = ModCodeFor.Play)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrEmpty(file);
        _file = file;
        (Things, _module) = content.LoadCode(file, runFor);
        _self = ModValue.Of(Things.Add(_module, ModApi.KindOf(thing) ?? throw new ArgumentException($"A {thing.GetType().Name} is of no kind mods' code knows.", nameof(thing)), thing));
    }

    /// <summary>The things the code knows.</summary>
    public ModThings Things { get; }

    /// <summary>The thing as code is given it.</summary>
    internal ModValue Self => _self;

    /// <summary>The code's function named <paramref name="name"/>; null where it has none.</summary>
    /// <param name="name">The function's name, as the file writes it.</param>
    /// <returns>The function's number, to call it by (<see cref="Call(int, ReadOnlySpan{ModValue})"/>).</returns>
    public int? Find(string name)
    {
        if (!_functions.TryGetValue(name, out int? function))
            _functions[name] = function = Things.Code.Find(_module, name);
        return function;
    }

    /// <summary>Calls the code's function <paramref name="function"/> with the thing and then <paramref name="arguments"/>.</summary>
    /// <param name="function">The function's number (<see cref="Find"/>).</param>
    /// <param name="arguments">What it is given after the thing.</param>
    public void Call(int function, ReadOnlySpan<ModValue> arguments) => Call(function, arguments, []);

    /// <summary>Calls the code's function <paramref name="function"/> with the thing and then <paramref name="arguments"/>, and gives how many results it wrote.</summary>
    /// <param name="function">The function's number (<see cref="Find"/>).</param>
    /// <param name="arguments">What it is given after the thing.</param>
    /// <param name="results">Where its results are written; giving more than there is room for is a failure of the code.</param>
    /// <exception cref="ModCodeException">The code failed.</exception>
    public int Call(int function, ReadOnlySpan<ModValue> arguments, Span<ModValue> results)
    {
        Span<ModValue> given = new ModValue[arguments.Length + 1];
        given[0] = _self;
        arguments.CopyTo(given[1..]);
        return Things.Code.Call(function, given, results);
    }

    /// <summary>What each call under way that code is answering was given, by the member's name, for the game's own of it to be given again.</summary>
    private Dictionary<string, object?[]>? _running;

    /// <summary>Notes what the call of <paramref name="name"/> that begins was given, or, as it ends, what the one it was made within was.</summary>
    /// <param name="name">The member's name to code.</param>
    /// <param name="given">What it was given; null for no call.</param>
    /// <returns>What the call under way before was given; null for none.</returns>
    internal object?[]? Run(string name, object?[]? given)
    {
        object?[]? before = Running(name);
        _running ??= new(StringComparer.Ordinal);
        if (given is null)
            _running.Remove(name);
        else
            _running[name] = given;
        return before;
    }

    /// <summary>The member whose next call the thing answers as the game's own, by its name to code; null for none.</summary>
    private string? _itself;

    /// <summary>Has the thing answer the next call of <paramref name="name"/> as the game's own, and not by its code.</summary>
    /// <param name="name">The member's name to code, which is called at once.</param>
    internal void AnswerItself(string name) => _itself = name;

    /// <summary>Whether this call of <paramref name="name"/> is the one the thing is to answer as the game's own, which it is asked once.</summary>
    /// <param name="name">The member's name to code.</param>
    internal bool IsToAnswerItself(string name)
    {
        if (_itself != name)
            return false;
        _itself = null;
        return true;
    }

    /// <summary>What the call of <paramref name="name"/> under way was given; null while there is none.</summary>
    /// <param name="name">The member's name to code.</param>
    internal object?[]? Running(string name) => _running?.GetValueOrDefault(name);

    /// <summary>The failure of code that gives no function <paramref name="name"/>, without which it can do nothing.</summary>
    /// <param name="name">The function's name.</param>
    /// <returns>The failure, for whoever needs the function to throw.</returns>
    public ModCodeException Lacks(string name) => new(Things.Code.Mod, $"{_file}:1: gives no function \"{name}\"");

    /// <summary>The thing is gone, and its side with it.</summary>
    public void LetGo() => Things.Remove(_self.Thing);
}
