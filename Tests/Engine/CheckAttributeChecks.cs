namespace Engine.Tests;

/// <summary>A check is known by the folder it is written in, by which a mod's are run alone.</summary>
public sealed class CheckAttributeChecks
{
    /// <summary>A check is kept in the folder of its file and in those over it, and in none beside them.</summary>
    [Check]
    public void ACheckIsKeptWhereItIsWritten()
    {
        FoundCheck check = FoundChecks.All.Single(found => found.Class == nameof(CheckAttributeChecks) && found.Method == nameof(ACheckIsKeptWhereItIsWritten));
        Expect.Equal(nameof(CheckAttributeChecks) + ".cs", Path.GetFileName(check.File));
        string folder = Path.GetDirectoryName(check.File)!, over = Path.GetDirectoryName(folder)!;
        Expect.True(check.IsKeptIn(folder), "the file's folder");
        Expect.True(check.IsKeptIn(over), "the one over it");
        Expect.False(check.IsKeptIn(Path.Combine(folder, "core")), "one in it");
        Expect.False(check.IsKeptIn(folder[..^1]), "one whose name begins the same");
        Expect.False(check.IsKeptIn(Path.Combine(over, "Game")), "one beside it");
    }
}
