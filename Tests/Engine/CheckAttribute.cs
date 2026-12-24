using System.Runtime.CompilerServices;

namespace Engine.Tests;

/// <summary>Marks a public, parameterless method as one check. The test runner runs every such method.</summary>
/// <param name="file">The source file the check is written in, which the compiler gives: a mod's checks are known by it.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CheckAttribute([CallerFilePath] string file = "") : Attribute
{
    /// <summary>The source file the check is written in, an absolute path of the machine that built it.</summary>
    public string File { get; } = file;

    /// <summary>Whether the check is written in <paramref name="folder"/> or a folder of it.</summary>
    /// <param name="folder">The folder's absolute path.</param>
    public bool IsKeptIn(string folder)
    {
        string path = Path.GetRelativePath(folder, File);
        return !Path.IsPathRooted(path) && path.Split(Path.DirectorySeparatorChar)[0] != "..";
    }

    /// <summary>
    /// Whether the check plays many cases and asks for each whether this process plays it (<see cref="CheckShard.Takes"/>):
    /// run side by side, every process runs it with its share of the cases, and one that never asks fails.
    /// </summary>
    public bool SplitsCases { get; init; }
}
