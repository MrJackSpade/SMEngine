using Engine.Content;

namespace Engine.Tests.Content;

/// <summary>Checks of the clips a repository's mods are shown by before they are had (<see cref="ModClip"/>).</summary>
public sealed class ModClipChecks
{
    /// <summary>A clip gives back the files it was made of, and the same files, in any order, make the same clip.</summary>
    [Check]
    public void AClipHoldsItsFilesAndIsTheSameForTheSame()
    {
        (string, byte[]) scene = ("preview.json", [1, 2, 3]), shader = ("looks/a/one.gdshader", [4]);
        byte[] clip = ModClip.Of([scene, shader]);
        Expect.Equal("looks/a/one.gdshader 4, preview.json 1 2 3", string.Join(", ", ModClip.FilesIn(clip).Select(static file => $"{file.Path} {string.Join(' ', file.Bytes)}")));
        Expect.Equal(Convert.ToHexString(clip), Convert.ToHexString(ModClip.Of([shader, scene])));
        Expect.Equal(InstalledMods.ManifestFile, ModClip.FilesIn(ModClip.Of([(InstalledMods.ManifestFile, [1])])).Single().Path, "the mod's own manifest comes with it");
    }

    /// <summary>What is no clip is refused as wrong data: no zip, and more than a clip may be.</summary>
    [Check]
    public void WhatIsNoClipIsRefused()
    {
        Expect.Throws<InvalidDataException>(() => ModClip.FilesIn([1, 2, 3]));
        byte[] large = new byte[ModClip.Most + 1];
        new Random(1).NextBytes(large);
        Expect.Throws<InvalidDataException>(() => ModClip.Of([("large", large)]));
    }

    /// <summary>The mods with a clip are told from the folder's list: those with a file of their id that is no larger than one may be.</summary>
    [Check]
    public void AModHasTheClipOfItsIdWhereItIsNotTooLarge()
    {
        string listed = $$"""
            [ { "name": "README.md", "type": "file", "size": 10 }, { "name": "a.clip", "type": "file", "size": {{ModClip.Most}} },
              { "name": "b.clip", "type": "file", "size": {{ModClip.Most + 1}} }, { "name": "c.clip", "type": "dir", "size": 0 } ]
            """;
        Expect.Equal("a", string.Join(' ', ModRepository.ClipsIn(listed)));
    }
}
