using Godot;

namespace Engine.Core;

/// <summary>
/// The game's own shaders, each made once from its text and kept for as long as the program runs: everything that draws
/// with a shader is given the one object, and so is the drawing of the shaders before play (<see cref="ShaderSetup"/>).
/// </summary>
/// <remarks>
/// Godot keeps what a graphics card compiles of a shader (its pipelines) with the <see cref="Shader"/> object, and lets
/// go of it with that object. A shader made again from the same text is compiled again, and one made for each thing is
/// compiled for each thing: every room of the game compiled some as it was entered, on several threads at once, which
/// crashed the compiler of a PowerVR card's Vulkan driver (#4898), and what was drawn before play was of no use to it.
/// A shader a player's file gives (a filter's) is not the game's: it is its filter's, and goes with it.
/// </remarks>
public static class KeptShaders
{
    /// <summary>The shaders made so far, by their text; none is ever let go of.</summary>
    private static readonly Dictionary<string, Shader> Made = new(StringComparer.Ordinal);

    /// <summary>Held while <see cref="Made"/> is looked in or added to: a shader may be asked for from any thread.</summary>
    private static readonly System.Threading.Lock Making = new();

    /// <summary>The shader whose code is <paramref name="text"/>, a constant, so that the build has it drawn before play.</summary>
    /// <param name="text">The shader's whole code; the same letter for letter, it is the same shader.</param>
    public static Shader Of(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        lock (Making)
        {
            if (!Made.TryGetValue(text, out Shader? shader))
                Made[text] = shader = new Shader { Code = text };
            return shader;
        }
    }

    /// <summary>Whether the shader whose code is <paramref name="text"/> has been made already, and is kept.</summary>
    /// <param name="text">The shader's whole code; asking makes nothing.</param>
    public static bool Holds(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        lock (Making)
            return Made.ContainsKey(text);
    }
}
