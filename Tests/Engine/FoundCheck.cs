namespace Engine.Tests;

/// <summary>One check, as the checks generator finds it in the project (<see cref="FoundChecks"/>).</summary>
/// <param name="Class">The name of the class it is in.</param>
/// <param name="Method">Its own name.</param>
/// <param name="File">The source file it is written in, an absolute path of the machine that built it: a mod's checks are known by it.</param>
/// <param name="SplitsCases">Whether it splits its cases among the processes run side by side (<see cref="CheckAttribute.SplitsCases"/>).</param>
/// <param name="Run">Runs it, on a new one of its class.</param>
public sealed record FoundCheck(string Class, string Method, string File, bool SplitsCases, Action Run)
{
    /// <summary>Whether the check is written in <paramref name="folder"/> or a folder of it.</summary>
    /// <param name="folder">The folder's absolute path.</param>
    public bool IsKeptIn(string folder)
    {
        string path = Path.GetRelativePath(folder, File);
        return !Path.IsPathRooted(path) && path.Split(Path.DirectorySeparatorChar)[0] != "..";
    }
}
