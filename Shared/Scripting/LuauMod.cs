using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Engine.Scripting;

/// <summary>
/// The Luau code of one mod, apart from every other mod's. It reaches no file, network or clock, and no source of chance
/// but what the game offers it (<see cref="Offer(string, string, ModFunction)"/>). Used on one thread, but for <see cref="Stop"/>.
/// </summary>
public sealed unsafe partial class LuauMod : IDisposable
{
    /// <summary>The most values one call gives or takes.</summary>
    public const int MostValues = 16;

    /// <summary>The most bytes of an error's text the bridge writes, the zero at its end among them.</summary>
    private const int ErrorSize = 1024;

    /// <summary>The game's functions offered, each at the number the bridge calls it by.</summary>
    private readonly List<ModFunction> _offered = [];

    /// <summary>Told for how many milliseconds a call of the code has gone on, and null once such a call is over.</summary>
    private readonly Action<LuauMod, long?> _goesOn;

    /// <summary>Gives the text of one of the mod's files of code by its path; it throws for one there is not.</summary>
    private readonly Func<string, string> _source;

    /// <summary>The text of the file <c>require</c> was last given, which Luau has compiled by the time it next asks.</summary>
    private byte* _required;

    /// <summary>The file each table of functions is of, by its number.</summary>
    private readonly Dictionary<int, string> _files = [];

    /// <summary>When the call of the code now under way began; null while none is. One the code brought about within another is the other's.</summary>
    private long? _began;

    /// <summary>Whether the game was told the call now under way goes on.</summary>
    private bool _told;

    /// <summary>The values last given the code as results, which Luau has copied by the time it next calls the game.</summary>
    private readonly List<Crossed> _given = [];

    /// <summary>What Luau looks at now and then as it runs: 1 stops the code there, 0 lets it go on. Written from any thread.</summary>
    private readonly int* _stop;

    /// <summary>What the bridge hands back to the static functions it calls, by which each finds this; weak, so that it keeps nothing alive.</summary>
    private GCHandle _self;

    /// <summary>The bridge's own of the code, which every call of it is given; 0 once it is closed.</summary>
    private nint _native;

    /// <summary>The exception one of the game's functions threw, kept while Luau returns from the code that called it.</summary>
    private Exception? _failure;

    /// <summary>Opens a mod's code, with none loaded.</summary>
    /// <param name="mod">What the mod is called, which its errors name.</param>
    /// <param name="goesOn">
    /// Told, now and then, that a call of the code goes on, and for how many milliseconds it has; and once such a call is
    /// over, with null. It may ask the code to <see cref="Stop"/>.
    /// </param>
    /// <param name="source">The text of the mod's file of code a path names, as <c>require</c> asks for it (#5242); it throws for one there is not.</param>
    public LuauMod(string mod, Action<LuauMod, long?> goesOn, Func<string, string> source)
    {
        Mod = mod;
        _goesOn = goesOn;
        _source = source;
        _stop = (int*)NativeMemory.AllocZeroed(sizeof(int));
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        byte* error = stackalloc byte[ErrorSize];
        _native = ModOpen(&Called, &Goes, &Sourced, GCHandle.ToIntPtr(_self), _stop, error, ErrorSize);
        if (_native == 0)
        {
            ModCodeException failed = Failed(error);
            Dispose();
            throw failed;
        }
    }

    /// <summary>What the mod is called.</summary>
    public string Mod { get; }

    /// <summary>Has the code know things of a kind that the game offers no function of.</summary>
    /// <param name="kind">What code calls the kind, before a thing of it is made (<see cref="Make"/>).</param>
    public void Know(string kind)
    {
        byte* error = stackalloc byte[ErrorSize];
        if (ModOffer(_native, kind, null, 0, error, ErrorSize) == 0)
            throw Failed(error);
    }

    /// <summary>Offers the mod's code one of the game's functions, as a method of things of a kind.</summary>
    /// <param name="kind">The kind of thing it is called on, which the code then knows.</param>
    /// <param name="name">What code calls it by, after a thing and a colon.</param>
    /// <param name="function">What is run, on the thread that called the code; what it throws is thrown again by that call.</param>
    public void Offer(string kind, string name, ModFunction function)
    {
        byte* error = stackalloc byte[ErrorSize];
        _offered.Add(function);
        if (ModOffer(_native, kind, name, _offered.Count - 1, error, ErrorSize) == 0)
            throw Failed(error);
    }

    /// <summary>Offers the mod's code one of the game's functions, called by its name alone and on no thing, by every file run from now on.</summary>
    /// <param name="name">What code calls it by.</param>
    /// <param name="function">What is run, on the thread that called the code; what it throws is thrown again by that call.</param>
    public void Offer(string name, ModFunction function)
    {
        byte* error = stackalloc byte[ErrorSize];
        _offered.Add(function);
        if (ModOffer(_native, null, name, _offered.Count - 1, error, ErrorSize) == 0)
            throw Failed(error);
    }

    /// <summary>Runs a file of code, and gives the number of the table of functions it returns.</summary>
    /// <param name="file">The file's name, which errors in it name.</param>
    /// <param name="source">Its text.</param>
    public int Load(string file, string source)
    {
        byte* error = stackalloc byte[ErrorSize];
        byte[] text = Encoding.UTF8.GetBytes(source);
        fixed (byte* start = text)
        {
            // It is the module of its name, which require gives again.
            bool outermost = Begin();
            int module = ModLoad(_native, file, start, text.Length, error, ErrorSize);
            End(outermost);
            if (module == 0)
                throw Failed(error);
            _files[module] = file;
            return module;
        }
    }

    /// <summary>Runs the mod's file of code <paramref name="file"/> as <c>require</c> does, once, and gives the number of the table of functions it returns.</summary>
    /// <param name="file">The file's path in the mod, which its text is asked for by and errors in it name.</param>
    /// <exception cref="ModCodeException">It cannot be run.</exception>
    public int Require(string file)
    {
        ObjectDisposedException.ThrowIf(_native == 0, this);
        byte* error = stackalloc byte[ErrorSize];
        bool outermost = Begin();
        int module;
        try
        {
            module = ModRequire(_native, file, error, ErrorSize);
        }
        finally
        {
            End(outermost);
        }

        if (module == 0)
            throw Failed(error);
        _files[module] = file;
        return module;
    }

    /// <summary>The number of a function of a file's table, or null where it has none of that name.</summary>
    /// <param name="module">The number of the table, as running the file gave it (<see cref="Load"/>, <see cref="Require"/>).</param>
    /// <param name="name">What the table calls the function.</param>
    /// <exception cref="ModCodeException">The table has something of that name that is no function.</exception>
    public int? Find(int module, string name)
    {
        byte* error = stackalloc byte[ErrorSize];
        int found = ModFind(_native, module, name, error, ErrorSize);
        return found switch { > 0 => found, 0 => null, _ => throw Failed(error, _files[module] + ":1: ") };
    }

    /// <summary>Makes the code's side of one of the game's things, whose functions are a file's, or none's where that is 0, and those offered its kind.</summary>
    /// <param name="module">The number of the file's table of functions; 0 for a thing whose own functions no file gives.</param>
    /// <param name="kind">What kind of thing it is, one the code has been offered or told of.</param>
    /// <param name="lent">Whether it is given to the code once and is the code's from then on: never forgotten (<see cref="Forget"/>), but gone once the code holds it no more, its handle then given to the next one lent.</param>
    /// <returns>What the code knows it by from now on, until it is forgotten.</returns>
    public ModHandle Make(int module, string kind, bool lent = false)
    {
        byte* error = stackalloc byte[ErrorSize];
        int thing = ModMake(_native, module, kind, lent ? 1 : 0, error, ErrorSize);
        return thing != 0 ? new(thing) : throw Failed(error);
    }

    /// <summary>Forgets a thing that is gone; code that kept it fails when it next gives it to the game.</summary>
    /// <param name="thing">The handle the thing was made with, which is used no more.</param>
    public void Forget(ModHandle thing)
    {
        byte* error = stackalloc byte[ErrorSize];
        if (ModForget(_native, thing.Number, error, ErrorSize) == 0)
            throw Failed(error);
    }

    /// <summary>Calls a function of the mod's, and gives how many results it wrote.</summary>
    /// <param name="function">The function's number (<see cref="Find"/>).</param>
    /// <param name="arguments">What it is given, at most <see cref="MostValues"/>.</param>
    /// <param name="results">Where what it gives back is written, from the first on; more than there is room for is an error.</param>
    /// <exception cref="ModCodeException">The code, or a function of the game's it called, failed.</exception>
    public int Call(int function, ReadOnlySpan<ModValue> arguments, Span<ModValue> results)
    {
        ObjectDisposedException.ThrowIf(_native == 0, this);
        if (arguments.Length > MostValues)
            throw new ArgumentException($"At most {MostValues} values are given in one call.", nameof(arguments));
        byte* error = stackalloc byte[ErrorSize];
        Crossed* given = stackalloc Crossed[MostValues];
        Crossed* taken = stackalloc Crossed[MostValues];
        int count;
        bool outermost = Begin();
        try
        {
            for (int at = 0; at < arguments.Length; at++)
                given[at] = Crossed.From(arguments[at]);
            count = ModCall(_native, function, given, arguments.Length, taken, error, ErrorSize);
            GC.KeepAlive(this);
        }
        finally
        {
            for (int at = 0; at < arguments.Length; at++)
                given[at].Free();
            End(outermost);
        }

        if (count < 0)
            throw Failed(error);
        if (count > results.Length)
            throw new ModCodeException(Mod, $"a function gave {count} values where at most {results.Length} are wanted");
        try
        {
            for (int at = 0; at < count; at++)
                results[at] = taken[at].Value;
        }
        finally
        {
            ModRelease(taken, count);
        }

        return count;
    }

    /// <summary>Stops the code where it is, as the player asks when it hangs; it fails there, its line named. Called from any thread.</summary>
    public void Stop() => Volatile.Write(ref *_stop, 1);

    /// <summary>A call of the code begins; whether it is one the game makes, and not one within another.</summary>
    private bool Begin()
    {
        if (_began is not null)
            return false;
        (_began, _told) = (Environment.TickCount64, false);
        return true;
    }

    /// <summary>A call of the code is over. One that was stopped is stopped no more: the next runs.</summary>
    /// <param name="outermost">What <see cref="Begin"/> gave for the call: one within another ends nothing.</param>
    private void End(bool outermost)
    {
        if (!outermost)
            return;
        _began = null;
        Volatile.Write(ref *_stop, 0);
        if (_told)
            _goesOn(this, null);
    }

    /// <summary>The code goes on.</summary>
    /// <param name="context">The handle of the mod's code (<see cref="_self"/>), as the bridge was given it.</param>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Goes(nint context)
    {
        var mod = (LuauMod)GCHandle.FromIntPtr(context).Target!;
        try
        {
            mod._told = true;
            mod._goesOn(mod, Environment.TickCount64 - (mod._began ?? Environment.TickCount64));
        }
        catch (Exception exception)
        {
            // The boundary: nothing is thrown through Luau. The code is stopped, and fails with what the game did.
            mod._failure = exception;
            mod.Stop();
        }
    }

    /// <summary>The text of a file of the mod's code is asked for by <c>require</c>.</summary>
    /// <param name="context">The handle of the mod's code (<see cref="_self"/>), as the bridge was given it.</param>
    /// <param name="name">The file's path in the mod, in UTF-8, ended by a zero.</param>
    /// <param name="text">Set to the file's text in UTF-8, kept until the next is asked for.</param>
    /// <param name="length">Set to how many bytes the text is.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>1 where the text is given; 0 for an error.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Sourced(nint context, byte* name, byte** text, int* length, byte* error, int errorSize)
    {
        var mod = (LuauMod)GCHandle.FromIntPtr(context).Target!;
        try
        {
            NativeMemory.Free(mod._required);
            mod._required = null;
            byte[] source = Encoding.UTF8.GetBytes(mod._source(Marshal.PtrToStringUTF8((nint)name)!));
            mod._required = (byte*)NativeMemory.Alloc((nuint)Math.Max(1, source.Length));
            source.CopyTo(new Span<byte>(mod._required, source.Length));
            *text = mod._required;
            *length = source.Length;
            return 1;
        }
        catch (Exception exception)
        {
            // The boundary: told to Luau as the error of the require that asked, and thrown again by what called the mod.
            mod._failure = exception;
            int written = Encoding.UTF8.GetBytes(exception.Message.AsSpan()[..Math.Min(exception.Message.Length, errorSize / 4)], new Span<byte>(error, errorSize - 1));
            error[written] = 0;
            return 0;
        }
    }

    /// <summary>Lets go of the code once nothing made from it is left.</summary>
    ~LuauMod() => Close();

    /// <inheritdoc/>
    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    /// <summary>Closes the code and frees all that was kept for the bridge outside the collector's reach; done twice, it does nothing more.</summary>
    private void Close()
    {
        if (_native != 0)
            ModClose(_native);
        _native = 0;
        if (!_self.IsAllocated)
            return;
        _self.Free();
        NativeMemory.Free(_stop);
        NativeMemory.Free(_required);
        _required = null;
        FreeGiven();
    }

    /// <summary>Frees the values last given the code as results.</summary>
    private void FreeGiven()
    {
        foreach (Crossed value in _given)
            value.Free();
        _given.Clear();
    }

    /// <summary>The exception a failed call of the bridge is told by, and with it what one of the game's functions threw, if that was the cause.</summary>
    /// <param name="error">What the bridge wrote of it, in UTF-8, ended by a zero.</param>
    /// <param name="at">The file and line it is of, where the bridge's words do not name them; empty where they do.</param>
    private ModCodeException Failed(byte* error, string at = "")
    {
        Exception? cause = _failure;
        _failure = null;
        return new(Mod, at + Marshal.PtrToStringUTF8((nint)error), cause);
    }

    /// <summary>One of the game's functions is called by the mod's code.</summary>
    /// <param name="context">The handle of the mod's code (<see cref="_self"/>), as the bridge was given it.</param>
    /// <param name="function">Which of the functions offered it is, by its number.</param>
    /// <param name="arguments">What the code gave, the thing it is called on first; the bridge's own, good for the length of the call.</param>
    /// <param name="count">How many it gave.</param>
    /// <param name="results">Where what the function gives back is written, with room for <see cref="MostValues"/>.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>How many results were written; -1 for an error.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Called(nint context, int function, Crossed* arguments, int count, Crossed* results, byte* error, int errorSize)
    {
        var mod = (LuauMod)GCHandle.FromIntPtr(context).Target!;
        try
        {
            mod._failure = null;
            var given = new ValueBuffer();
            var written = new ValueBuffer();
            for (int at = 0; at < count; at++)
                given[at] = arguments[at].Value;
            int wrote = mod._offered[function](((ReadOnlySpan<ModValue>)given)[..count], written);
            mod.FreeGiven();
            for (int at = 0; at < wrote; at++)
            {
                results[at] = Crossed.From(written[at]);
                mod._given.Add(results[at]);
            }

            return wrote;
        }
        catch (Exception exception)
        {
            // The boundary: kept, told to Luau as an error at the line that called, and thrown again by what called the mod.
            mod._failure = exception;
            int length = Encoding.UTF8.GetBytes(exception.Message.AsSpan()[..Math.Min(exception.Message.Length, errorSize / 4)], new Span<byte>(error, errorSize - 1));
            error[length] = 0;
            return -1;
        }
    }

    /// <summary>Room for the most values one call gives or takes, on the stack.</summary>
    [InlineArray(MostValues)]
    private struct ValueBuffer
    {
        /// <summary>The first of them, which the runtime lays the rest after.</summary>
        private ModValue _first;
    }

    /// <summary>A value as the bridge lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Crossed
    {
        /// <summary>What kind of value it is, by the number of its <see cref="ModValueKind"/>.</summary>
        private int _kind;

        /// <summary>How many bytes its text is, or how many entries its table has.</summary>
        private int _length;

        /// <summary>Its number; 1 or 0 for true or false, and a thing's handle.</summary>
        private double _number;

        /// <summary>Its text in UTF-8; or for a table its entries, a key and then its value for each, laid as this is.</summary>
        private byte* _text;

        /// <summary><paramref name="value"/> laid out for the bridge: its text, or a table's entries, made here, which <see cref="Free"/> lets go of.</summary>
        /// <param name="value">The value as the game holds it, whose tables may hold tables.</param>
        public static Crossed From(ModValue value)
        {
            var crossed = new Crossed { _kind = (int)value.Kind, _number = value.Crossing };
            if (value.Kind == ModValueKind.Table)
            {
                IReadOnlyList<KeyValuePair<ModValue, ModValue>> entries = value.Entries;
                var laid = (Crossed*)NativeMemory.AllocZeroed((nuint)Math.Max(1, entries.Count * 2), (nuint)sizeof(Crossed));
                crossed._text = (byte*)laid;
                for (int at = 0; at < entries.Count; at++)
                {
                    laid[at * 2] = From(entries[at].Key);
                    laid[at * 2 + 1] = From(entries[at].Value);
                    crossed._length = at + 1;
                }

                return crossed;
            }

            if (value.Kind != ModValueKind.Text)
                return crossed;
            int length = Encoding.UTF8.GetByteCount(value.Text);
            crossed._text = (byte*)NativeMemory.Alloc((nuint)length + 1);
            crossed._length = Encoding.UTF8.GetBytes(value.Text, new Span<byte>(crossed._text, length));
            return crossed;
        }

        /// <summary>The value as the game holds it, its text and its entries copied, so that the bridge may let go of its own.</summary>
        public readonly ModValue Value => (ModValueKind)_kind switch
        {
            ModValueKind.Nil => ModValue.Nil,
            ModValueKind.Boolean => ModValue.Of(_number != 0),
            ModValueKind.Number => ModValue.Of(_number),
            ModValueKind.Text => ModValue.Of(Encoding.UTF8.GetString(_text, _length)),
            ModValueKind.Thing => ModValue.Of(new ModHandle((int)_number)),
            ModValueKind.Table => ModValue.Of(Entries()),
            ModValueKind.Function => ModValue.OfFunction(Encoding.UTF8.GetString(_text, _length)),
            _ => throw new InvalidOperationException($"The bridge gave a value of kind {_kind}."),
        };

        /// <summary>A table's entries as the bridge laid them, each a key and a value.</summary>
        private readonly List<KeyValuePair<ModValue, ModValue>> Entries()
        {
            var laid = (Crossed*)_text;
            var entries = new List<KeyValuePair<ModValue, ModValue>>(_length);
            for (int at = 0; at < _length; at++)
                entries.Add(new(laid[at * 2].Value, laid[at * 2 + 1].Value));
            return entries;
        }

        /// <summary>Lets go of what <see cref="From"/> made for it: its text, or a table's entries and what they hold.</summary>
        public readonly void Free()
        {
            if (_kind == (int)ModValueKind.Table && _text is not null)
            {
                var laid = (Crossed*)_text;
                for (int at = 0; at < _length * 2; at++)
                    laid[at].Free();
            }

            NativeMemory.Free(_text);
        }
    }

    /// <summary>
    /// The library as it was loaded by its path, where .NET cannot find it beside the assembly (an editor's build, which loads
    /// the game's assembly from memory): its functions are called through it. Null where it is linked in, or found beside the
    /// assembly, and called by name.
    /// </summary>
    private static Loaded? _loaded;

    /// <summary>Has every call of Luau's library go to <paramref name="library"/>, loaded by its path (<see cref="NativeLibrary.Load(string)"/>).</summary>
    /// <param name="library">The library's handle.</param>
    public static void UseLibrary(nint library) => _loaded = new Loaded(library);

    /// <summary>The functions of Luau's library as it was loaded by its path, each found by its name.</summary>
    /// <param name="library">The library's handle.</param>
    private sealed class Loaded(nint library)
    {
        public readonly delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int>, delegate* unmanaged[Cdecl]<nint, void>, delegate* unmanaged[Cdecl]<nint, byte*, byte**, int*, byte*, int, int>, nint, int*, byte*, int, nint> Open = (delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int>, delegate* unmanaged[Cdecl]<nint, void>, delegate* unmanaged[Cdecl]<nint, byte*, byte**, int*, byte*, int, int>, nint, int*, byte*, int, nint>)NativeLibrary.GetExport(library, "ModOpen");
        public readonly delegate* unmanaged[Cdecl]<nint, void> Close = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(library, "ModClose");
        public readonly delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, byte*, int, int> Offer = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, byte*, int, int>)NativeLibrary.GetExport(library, "ModOffer");
        public readonly delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, byte*, int, int> Load = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, byte*, int, int>)NativeLibrary.GetExport(library, "ModLoad");
        public readonly delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, int> Require = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, int, int>)NativeLibrary.GetExport(library, "ModRequire");
        public readonly delegate* unmanaged[Cdecl]<nint, int, byte*, byte*, int, int> Find = (delegate* unmanaged[Cdecl]<nint, int, byte*, byte*, int, int>)NativeLibrary.GetExport(library, "ModFind");
        public readonly delegate* unmanaged[Cdecl]<nint, int, byte*, int, byte*, int, int> Make = (delegate* unmanaged[Cdecl]<nint, int, byte*, int, byte*, int, int>)NativeLibrary.GetExport(library, "ModMake");
        public readonly delegate* unmanaged[Cdecl]<nint, int, byte*, int, int> Forget = (delegate* unmanaged[Cdecl]<nint, int, byte*, int, int>)NativeLibrary.GetExport(library, "ModForget");
        public readonly delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int> Call = (delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int>)NativeLibrary.GetExport(library, "ModCall");
        public readonly delegate* unmanaged[Cdecl]<Crossed*, int, void> Release = (delegate* unmanaged[Cdecl]<Crossed*, int, void>)NativeLibrary.GetExport(library, "ModRelease");
    }

    /// <summary>Text as the library takes it: UTF-8, ended by a zero; null for none.</summary>
    /// <param name="text">The text.</param>
    private static byte[]? Utf8(string? text) => text is null ? null : Encoding.UTF8.GetBytes(text + '\0');

    // Each function of the library, called through the library as it was loaded where it was, and by name where it is linked in.
    private static nint ModOpen(delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int> call, delegate* unmanaged[Cdecl]<nint, void> goes, delegate* unmanaged[Cdecl]<nint, byte*, byte**, int*, byte*, int, int> source, nint context, int* stop, byte* error, int errorSize) =>
        _loaded is { } loaded ? loaded.Open(call, goes, source, context, stop, error, errorSize) : LinkedModOpen(call, goes, source, context, stop, error, errorSize);

    private static void ModClose(nint mod)
    {
        if (_loaded is { } loaded)
            loaded.Close(mod);
        else
            LinkedModClose(mod);
    }

    private static int ModOffer(nint mod, string? kind, string? name, int function, byte* error, int errorSize)
    {
        if (_loaded is not { } loaded)
            return LinkedModOffer(mod, kind, name, function, error, errorSize);
        fixed (byte* kindText = Utf8(kind), nameText = Utf8(name))
            return loaded.Offer(mod, kindText, nameText, function, error, errorSize);
    }

    private static int ModLoad(nint mod, string name, byte* source, int length, byte* error, int errorSize)
    {
        if (_loaded is not { } loaded)
            return LinkedModLoad(mod, name, source, length, error, errorSize);
        fixed (byte* nameText = Utf8(name))
            return loaded.Load(mod, nameText, source, length, error, errorSize);
    }

    private static int ModRequire(nint mod, string name, byte* error, int errorSize)
    {
        if (_loaded is not { } loaded)
            return LinkedModRequire(mod, name, error, errorSize);
        fixed (byte* nameText = Utf8(name))
            return loaded.Require(mod, nameText, error, errorSize);
    }

    private static int ModFind(nint mod, int module, string name, byte* error, int errorSize)
    {
        if (_loaded is not { } loaded)
            return LinkedModFind(mod, module, name, error, errorSize);
        fixed (byte* nameText = Utf8(name))
            return loaded.Find(mod, module, nameText, error, errorSize);
    }

    private static int ModMake(nint mod, int module, string kind, int lent, byte* error, int errorSize)
    {
        if (_loaded is not { } loaded)
            return LinkedModMake(mod, module, kind, lent, error, errorSize);
        fixed (byte* kindText = Utf8(kind))
            return loaded.Make(mod, module, kindText, lent, error, errorSize);
    }

    private static int ModForget(nint mod, int thing, byte* error, int errorSize) =>
        _loaded is { } loaded ? loaded.Forget(mod, thing, error, errorSize) : LinkedModForget(mod, thing, error, errorSize);

    private static int ModCall(nint mod, int function, Crossed* arguments, int count, Crossed* results, byte* error, int errorSize) =>
        _loaded is { } loaded ? loaded.Call(mod, function, arguments, count, results, error, errorSize) : LinkedModCall(mod, function, arguments, count, results, error, errorSize);

    private static void ModRelease(Crossed* values, int count)
    {
        if (_loaded is { } loaded)
            loaded.Release(values, count);
        else
            LinkedModRelease(values, count);
    }

    /// <summary>The library that holds Luau and the bridge (<c>native/ModBridge.cpp</c>), linked into a game compiled ahead of time and a file beside any other.</summary>
    /// <remarks>
    /// Each import below names the bridge's own function as its entry point (<c>ModOpen</c>, <c>ModCall</c> ...): a game compiled
    /// ahead of time links them by that name, and fails to load at all where one is missing, as v2.2.11 did on Android.
    /// </remarks>
    private const string Library = "engine_luau";

    /// <summary>Opens a mod's code, with none loaded.</summary>
    /// <param name="call">Called as the code calls one of the game's functions (<see cref="Called"/>).</param>
    /// <param name="goes">Called now and then while the code runs (<see cref="Goes"/>).</param>
    /// <param name="source">Called as the code requires a file not yet run (<see cref="Sourced"/>).</param>
    /// <param name="context">What each of those three is handed first.</param>
    /// <param name="stop">Looked at as the code runs: where it is not 0 the code fails there.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>The code, to give every other function here; 0 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModOpen")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint LinkedModOpen(delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int> call, delegate* unmanaged[Cdecl]<nint, void> goes,
        delegate* unmanaged[Cdecl]<nint, byte*, byte**, int*, byte*, int, int> source, nint context, int* stop, byte* error, int errorSize);

    /// <summary>Closes a mod's code and frees all of it.</summary>
    /// <param name="mod">The code, given to nothing here again.</param>
    [LibraryImport(Library, EntryPoint = "ModClose")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void LinkedModClose(nint mod);

    /// <summary>Has the code know a kind of thing, and offers it one function of things of it.</summary>
    /// <param name="mod">The code offered to.</param>
    /// <param name="kind">What the code calls the kind; null for a function called on no thing.</param>
    /// <param name="name">What the code calls the function; null to offer none, and only have the kind known.</param>
    /// <param name="function">The number the game is called back with for it.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>0 for an error, and otherwise another number.</returns>
    [LibraryImport(Library, EntryPoint = "ModOffer", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModOffer(nint mod, string? kind, string? name, int function, byte* error, int errorSize);

    /// <summary>Compiles and runs a file of code given by its text, which is then the module of its name.</summary>
    /// <param name="mod">The code it joins.</param>
    /// <param name="name">What the file is called, by errors in it and by <c>require</c>.</param>
    /// <param name="source">Its text, in UTF-8, read before this returns.</param>
    /// <param name="length">How many bytes the text is.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>The number of the table of functions the file returns; 0 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModLoad", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModLoad(nint mod, string name, byte* source, int length, byte* error, int errorSize);

    /// <summary>Runs one of the mod's files as <c>require</c> does, once however often it is asked for.</summary>
    /// <param name="mod">The code the file is of.</param>
    /// <param name="name">The file's path in the mod.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>The number of the table of functions the file returns; 0 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModRequire", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModRequire(nint mod, string name, byte* error, int errorSize);

    /// <summary>Finds a function in a file's table.</summary>
    /// <param name="mod">The code the file is of.</param>
    /// <param name="module">The table's number.</param>
    /// <param name="name">What the table calls the function.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>The function's number; 0 where the table has nothing of that name, and -1 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModFind", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModFind(nint mod, int module, string name, byte* error, int errorSize);

    /// <summary>Makes the code's side of one of the game's things.</summary>
    /// <param name="mod">The code that is to know it.</param>
    /// <param name="module">The number of the table whose functions are its own; 0 for none.</param>
    /// <param name="kind">Its kind, whose offered functions it has too.</param>
    /// <param name="lent">1 for one kept only for as long as the code holds it once given it; 0 for one kept until it is forgotten.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>The thing's handle; 0 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModMake", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModMake(nint mod, int module, string kind, int lent, byte* error, int errorSize);

    /// <summary>Forgets a thing that is gone: code that kept it is told so when it next gives it to the game.</summary>
    /// <param name="mod">The code that knows it.</param>
    /// <param name="thing">The handle the thing was made with, which <c>ModMake</c> gave.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>1 once it is forgotten; 0 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModForget")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModForget(nint mod, int thing, byte* error, int errorSize);

    /// <summary>Calls one of the code's functions.</summary>
    /// <param name="mod">The loaded code the function belongs to.</param>
    /// <param name="function">The number the library knows the function by.</param>
    /// <param name="arguments">What it is given.</param>
    /// <param name="count">How many it is given.</param>
    /// <param name="results">Where what it gives back is written; its text is good until the code is next called, and its tables until they are let go of.</param>
    /// <param name="error">Where what went wrong is written, in UTF-8, ended by a zero.</param>
    /// <param name="errorSize">How many bytes there is room for there.</param>
    /// <returns>How many results it gave; -1 for an error.</returns>
    [LibraryImport(Library, EntryPoint = "ModCall")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int LinkedModCall(nint mod, int function, Crossed* arguments, int count, Crossed* results, byte* error, int errorSize);

    /// <summary>Lets go of the tables among a call's results, once the game has read them.</summary>
    /// <param name="values">The results, as the call wrote them.</param>
    /// <param name="count">How many there are.</param>
    [LibraryImport(Library, EntryPoint = "ModRelease")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void LinkedModRelease(Crossed* values, int count);
}
