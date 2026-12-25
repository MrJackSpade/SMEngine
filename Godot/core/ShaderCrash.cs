using Godot;

namespace Engine.Core;

/// <summary>
/// What is known of a start that ended while it drew a shader before play (#4970): a graphics driver that crashes takes
/// the program with it, so nothing can be caught or said as it happens. Before each shader is drawn the facts of it are
/// kept in a file (<see cref="Keep"/>), which is taken away once none is being drawn (<see cref="Clear"/>); one still there
/// as the game starts is a start that ended so (<see cref="Left"/>).
/// </summary>
/// <param name="file">The path on disk of the file the facts are kept in.</param>
public sealed class ShaderCrash(string file)
{
    /// <summary>The facts kept, by the names the words that show them have them under in braces.</summary>
    public const string Step = "step", Steps = "steps", Shader = "shader", Version = "version", Shaders = "shaders", Card = "card", Driver = "driver",
        Renderer = "renderer", Device = "device", System = "system";

    /// <summary>Every fact, in the order they are written.</summary>
    public static IReadOnlyList<string> Facts { get; } = [Step, Steps, Shader, Version, Shaders, Card, Driver, Renderer, Device, System];

    /// <summary>The name a mod's folder is kept under, beside the facts.</summary>
    private const string Folder = "folder";

    /// <summary>What this device keeps of the game's own shaders, with Godot's compiled shaders.</summary>
    public static ShaderCrash OfDevice { get; } = new(ProjectSettings.GlobalizePath("user://shader_cache/drawing.txt"));

    /// <summary>
    /// What this device keeps of the shaders of the mods' looks (#5733), apart from the game's own: those are drawn first, and
    /// would take the place of what is kept of a mod's before the player was told of it.
    /// </summary>
    public static ShaderCrash OfLooks { get; } = new(ProjectSettings.GlobalizePath("user://shader_cache/drawing_looks.txt"));

    /// <summary>Keeps <paramref name="facts"/> of the shader about to be drawn, in place of the last one's.</summary>
    /// <param name="facts">Every one of <see cref="Facts"/>, by its name; one of several lines is kept as one line.</param>
    /// <param name="folder">The folder laid over the assets that the shader is in, a mod's or its option's; null for a shader of the game's.</param>
    public void Keep(IReadOnlyDictionary<string, string> facts, string? folder = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        IEnumerable<string> lines = Facts.Select(fact => $"{fact}: {facts[fact].ReplaceLineEndings(" ")}");
        File.WriteAllLines(file, folder is null ? lines : lines.Append($"{Folder}: {folder}"));
    }

    /// <summary>The facts a start that ended drawing a shader left, each not found in the file empty; null where no start did.</summary>
    public IReadOnlyDictionary<string, string>? Left()
    {
        if (!File.Exists(file))
            return null;
        string[] lines = File.ReadAllLines(file);
        return Facts.ToDictionary(fact => fact, fact => In(lines, fact) ?? "");
    }

    /// <summary>The mod's folder the shader was in that a start ended drawing; null where none did, or the shader was the game's.</summary>
    public string? LeftFolder() => File.Exists(file) ? In(File.ReadAllLines(file), Folder) : null;

    /// <summary>What is kept under <paramref name="name"/> in <paramref name="lines"/>; null where nothing is.</summary>
    /// <param name="lines">The file's lines.</param>
    /// <param name="name">A fact's name, or the folder's.</param>
    private static string? In(string[] lines, string name) =>
        lines.FirstOrDefault(line => line.StartsWith(name + ": ", StringComparison.Ordinal))?[(name.Length + 2)..];

    /// <summary>Takes the facts kept away: no shader is being drawn.</summary>
    public void Clear()
    {
        if (File.Exists(file))
            File.Delete(file);
    }
}
