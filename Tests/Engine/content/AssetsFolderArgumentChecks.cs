using Engine.Content;

namespace Engine.Tests.Content;

/// <summary>Checks of an argument that names a folder, as the one a game has its assets read from (<see cref="ContentLibrary.AskedFolder"/>).</summary>
public sealed class AssetsFolderArgumentChecks
{
    /// <summary>Arguments that say nothing of the assets give no folder.</summary>
    [Check]
    public void NoArgumentAsksForNoFolder()
    {
        Expect.Equal(null, ContentLibrary.AskedFolder(["--play=x.json", "--record"], "--assets="));
    }

    /// <summary>The folder the argument names, among others, is given by its whole path.</summary>
    [Check]
    public void TheFolderNamedIsGivenAsAnAbsolutePath()
    {
        using var assets = new TempAssets();

        Expect.Equal(Path.GetFullPath(assets.Folder), ContentLibrary.AskedFolder(["--record", $"--assets={assets.Folder}"], "--assets="));
    }

    /// <summary>The argument with nothing after its "=" throws, and does not pass for none.</summary>
    [Check]
    public void AnArgumentNamingNoFolderFails()
    {
        Expect.Throws<ArgumentException>(() => ContentLibrary.AskedFolder(["--assets="], "--assets="));
    }

    /// <summary>The argument naming a folder that does not exist throws as it is read.</summary>
    [Check]
    public void AFolderThatIsNotThereFails()
    {
        string missing = Path.Combine(Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));

        Expect.Throws<DirectoryNotFoundException>(() => ContentLibrary.AskedFolder([$"--assets={missing}"], "--assets="));
    }
}
