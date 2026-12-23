using Engine.Content;

namespace Engine.Tests.Content;

/// <summary>Checks of assets held in memory (<see cref="MemoryAssets"/>), and of a library that reads them.</summary>
public sealed class MemoryAssetsChecks
{
    /// <summary>Assets given as bytes are read by their paths, and one there is not is an error.</summary>
    [Check]
    public void AssetsGivenAreReadByTheirPaths()
    {
        var assets = new MemoryAssets(new Dictionary<string, byte[]> { ["data/a.txt"] = "first"u8.ToArray() }, "the check's");

        Expect.True(assets.Has("data/a.txt"));
        Expect.False(assets.Has("data/b.txt"));
        Expect.Equal("first", System.Text.Encoding.UTF8.GetString(assets.Read("data/a.txt")));
        Expect.Equal("the check's/data/a.txt", assets.Where("data/a.txt"));
        Expect.Throws<ContentException>(() => assets.Read("data/b.txt"));
    }

    /// <summary>A library made of assets that are in no folder reads their files and their data files' values.</summary>
    [Check]
    public void ALibraryReadsAssetsThatAreInNoFolder()
    {
        var library = new ContentLibrary(new MemoryAssets(new Dictionary<string, byte[]>
        {
            [PictureNames.File] = """{ "pictures": {} }"""u8.ToArray(),
            ["data/a.txt"] = "first"u8.ToArray(),
            ["data/values.json"] = """{ "speed": 3 }"""u8.ToArray(),
        }, "the check's"));

        Expect.Equal("first", library.ReadText("data/a.txt"));
        Expect.True(library.Has("data/values.json"));
        Expect.Throws<ContentException>(() => library.ReadText("data/b.txt"));
        Expect.Throws<ContentException>(() => library.ModFileOf("data/a.txt"));
    }

    /// <summary>A mod's folder on the disk is laid over assets held in memory: its file is read in place of theirs.</summary>
    [Check]
    public void AFolderOnTheDiskIsLaidOverAssetsInMemory()
    {
        var library = new ContentLibrary(new MemoryAssets(new Dictionary<string, byte[]>
        {
            [PictureNames.File] = """{ "pictures": {} }"""u8.ToArray(),
            ["data/a.txt"] = "the assets'"u8.ToArray(),
        }, "the check's"));
        string folder = Path.Combine(Path.GetTempPath(), "engine-checks", "mod-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "data"));
        try
        {
            File.WriteAllText(Path.Combine(folder, "data", "a.txt"), "the mod's");
            library.LayOver([folder]);

            Expect.Equal("the mod's", library.ReadText("data/a.txt"));
            Expect.Equal(Path.GetFullPath(Path.Combine(folder, "data", "a.txt")), library.ModFileOf("data/a.txt"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A folder's files are read into memory whole, each by its path below the folder.</summary>
    [Check]
    public void AFoldersFilesAreReadIntoMemory()
    {
        using var assets = new TempAssets();
        assets.With("data/deep/a.txt", "first");

        MemoryAssets read = MemoryAssets.OfFolder(assets.Folder);

        Expect.Equal("first", System.Text.Encoding.UTF8.GetString(read.Read("data/deep/a.txt")));
        Expect.True(read.Has(PictureNames.File));
    }
}
