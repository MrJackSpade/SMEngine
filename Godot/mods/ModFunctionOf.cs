using Engine.Content;
using Engine.Scripting;

namespace Engine.Mods;

/// <summary>One function of a file of a mod's code, which is no thing's: what answers a decision or a moment (#4979), or is stepped with the room (#4798).</summary>
internal sealed class ModFunctionOf
{
    /// <summary>The function's number in its mod's code.</summary>
    private readonly int _function;

    /// <summary>The function numbered <paramref name="function"/> of the code of <paramref name="things"/>.</summary>
    /// <param name="things">The mod's code, and the things it knows.</param>
    /// <param name="function">The function's number.</param>
    private ModFunctionOf(ModThings things, int function) => (Things, _function) = (things, function);

    /// <summary>The things the code knows.</summary>
    public ModThings Things { get; }

    /// <summary>The function <paramref name="name"/> of <paramref name="content"/>'s file of code <paramref name="file"/>.</summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="file">The file of code, by its path in the mod.</param>
    /// <param name="name">The function's name, as the file writes it.</param>
    /// <exception cref="ContentException">No mod laid over the assets holds the file.</exception>
    /// <exception cref="ModCodeException">The code cannot be run, or has no such function.</exception>
    public static ModFunctionOf Named(ContentLibrary content, string file, string name)
    {
        (ModThings things, int module) = content.LoadCode(file);
        return new(things, things.Code.Find(module, name) ?? throw new ModCodeException(things.Code.Mod, $"{file}:1: gives no function \"{name}\""));
    }

    /// <summary>
    /// The functions <paramref name="name"/> of the files of code that answer moments and step for the mods laid over
    /// <paramref name="content"/> (<see cref="ContentLibrary.EventsFile"/>, #5386): one for each mod whose file gives it,
    /// the mod laid over all the rest last.
    /// </summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="name">The function's name, as the files write it.</param>
    /// <exception cref="ModCodeException">One of the files cannot be run.</exception>
    public static IReadOnlyList<ModFunctionOf> OfEvents(ContentLibrary content, string name)
    {
        var all = new List<ModFunctionOf>();
        foreach ((ModThings things, int module) in content.LoadEventCode())
        {
            if (things.Code.Find(module, name) is { } function)
                all.Add(new(things, function));
        }

        return all;
    }

    /// <summary>Calls it.</summary>
    /// <param name="arguments">What it is given.</param>
    /// <exception cref="ModCodeException">It failed.</exception>
    public void Call(params ReadOnlySpan<ModValue> arguments) => Things.Code.Call(_function, arguments, []);

    /// <summary>What it answers, yes or no.</summary>
    /// <param name="arguments">What it is given.</param>
    /// <exception cref="ModCodeException">It failed, or answered neither.</exception>
    public bool Answer(params ReadOnlySpan<ModValue> arguments)
    {
        Span<ModValue> results = new ModValue[1];
        if (Things.Code.Call(_function, arguments, results) != 1 || results[0].Kind != ModValueKind.Boolean)
            throw new ModCodeException(Things.Code.Mod, "a decision's answer is neither true nor false");
        return results[0].Boolean;
    }
}
