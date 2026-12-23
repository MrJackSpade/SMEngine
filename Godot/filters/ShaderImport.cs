using System.IO.Compression;
using Engine.Content;

namespace Engine.Filters;

/// <summary>
/// RetroArch shaders as they are downloaded, made into a mod of their own on the MODS page's IMPORT, each laid in the
/// mod's filters folder (<see cref="FilterPresets.Folder"/>) and the mod named for it
/// (<see cref="InstalledMods.MadeManifest"/>), so that the same one imported again takes its place:
/// <list type="bullet">
/// <item>A pack's zip (#4884): libretro's <c>shaders_slang.zip</c> or <c>shaders_glsl.zip</c>, or a zip of RetroArch's
/// <c>shaders</c> folder, holding presets and no manifest. The pack is laid whole, every folder of it kept, so that its
/// presets find their shaders and pictures where they always did: a zip whose files all lie in one folder as it is, that
/// folder the pack's, and any other in a folder named for the zip.</item>
/// <item>A single shader file (#4885), a <c>.slang</c> or a <c>.glsl</c>, laid with a preset of one pass beside it that
/// names it, as RetroArch makes of a shader file loaded by itself: the pass draws to the window, filtered as the driver
/// filters, so that it is listed under the filters folder itself by the shader's name.</item>
/// </list>
/// </summary>
public static class ShaderImport
{
    /// <summary>What the id of a pack's mod begins with.</summary>
    private const string PackKind = "filters";

    /// <summary>What the id of a single shader's mod begins with.</summary>
    private const string ShaderKind = "shader";

    /// <summary>The kinds of shader file a preset names, in either of RetroArch's formats.</summary>
    private static readonly string[] ShaderKinds = [".slang", ".glsl"];

    /// <summary>Whether the file at <paramref name="path"/> is a single shader: a <c>.slang</c> or a <c>.glsl</c>.</summary>
    /// <param name="path">A path or a name alone, of which only the ending is looked at, in capitals or not.</param>
    public static bool IsShader(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ShaderKinds.Any(kind => path.EndsWith(kind, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Makes the pack in <paramref name="archive"/>, a zip named <paramref name="name"/>, into a mod in <paramref name="folder"/>.</summary>
    /// <param name="archive">The zip as downloaded, open for reading, every file of which is laid in the mod.</param>
    /// <param name="name">What the zip is called, which names the mod and its folder where the zip's files do not all lie in one folder of their own.</param>
    /// <param name="folder">Where the mod is made, its filters folder and its manifest directly in it.</param>
    /// <exception cref="InvalidDataException">The archive holds no preset, or names a file outside itself.</exception>
    public static void MakeOfPack(ZipArchive archive, string name, string folder)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        (ZipArchiveEntry Entry, string Path)[] files = [.. archive.Entries
            .Select(entry => (entry, entry.FullName.Replace('\\', '/')))
            .Where(file => !file.Item2.EndsWith('/'))];
        if (!files.Any(file => FilterPresets.IsPreset(file.Path)))
        {
            throw new InvalidDataException(
                $"The archive has no {InstalledMods.ManifestFile} at its top or at the top of its one folder, no RetroArch preset (.slangp, .glslp), and nothing else the game takes as a mod.");
        }

        string[] tops = [.. files.Select(file => file.Path.Contains('/') ? file.Path[..file.Path.IndexOf('/')] : "").Distinct()];
        bool inOneFolder = tops is [{ Length: > 0 }];
        string pack = inOneFolder ? tops[0] : name;
        string within = inOneFolder ? FilterPresets.Folder : $"{FilterPresets.Folder}/{name}";
        foreach ((ZipArchiveEntry entry, string path) in files)
            entry.ExtractToFile(InstalledMods.PlaceIn(folder, $"{within}/{path}"));
        WriteManifest(folder, PackKind, pack);
    }

    /// <summary>
    /// Makes the shader <paramref name="shader"/>, of the file named <paramref name="file"/> (a <c>.slang</c> or a
    /// <c>.glsl</c>), into a mod in <paramref name="folder"/>, with its preset of one pass.
    /// </summary>
    /// <param name="shader">The bytes of the shader's file, laid as they are.</param>
    /// <param name="file">What the file is called, its ending with it; without the ending it names the mod.</param>
    /// <param name="folder">Where the mod is made, its filters folder and its manifest directly in it.</param>
    /// <exception cref="InvalidDataException">The file's name is no shader's, or leads outside the mod.</exception>
    public static void MakeOfShader(byte[] shader, string file, string folder)
    {
        ArgumentNullException.ThrowIfNull(shader);
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!IsShader(file))
            throw new InvalidDataException($"{file} is not a RetroArch shader (.slang, .glsl).");
        string name = Path.GetFileNameWithoutExtension(file);
        File.WriteAllBytes(InstalledMods.PlaceIn(folder, $"{FilterPresets.Folder}/{file}"), shader);
        File.WriteAllText(InstalledMods.PlaceIn(folder, $"{FilterPresets.Folder}/{name}{Path.GetExtension(file).ToLowerInvariant()}p"), $"shaders = 1\nshader0 = \"{file}\"\n");
        WriteManifest(folder, ShaderKind, name);
    }

    /// <summary>Writes the manifest of the mod in <paramref name="folder"/>, made of the <paramref name="kind"/> named <paramref name="name"/>.</summary>
    /// <param name="folder">Where the mod is made, which the manifest is written directly in.</param>
    /// <param name="kind">What its id begins with: <see cref="PackKind"/> or <see cref="ShaderKind"/>.</param>
    /// <param name="name">What the pack or the shader is called, which the mod is named for.</param>
    private static void WriteManifest(string folder, string kind, string name) =>
        File.WriteAllText(InstalledMods.PlaceIn(folder, InstalledMods.ManifestFile), InstalledMods.MadeManifest(kind, name).Serialize());
}
