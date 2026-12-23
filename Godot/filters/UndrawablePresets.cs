using Engine.Core;

namespace Engine.Filters;

/// <summary>
/// The RetroArch presets whose filters lost Godot's rendering context on this device (#4934), kept in a file, one
/// preset's place a line: the player's (<see cref="OfPlayer"/>). A handheld's driver can drop the context, with
/// everything in it, drawing a filter's work (artcnn's and nnedi3's heaviest upscalers on an Adreno A12), and the game
/// starts again; such a preset is not drawn on the device again, and the options say it cannot be used.
/// </summary>
/// <param name="file">The path of the file they are kept in, which need not be there yet.</param>
public sealed class UndrawablePresets(string file)
{
    /// <summary>The player's file, by its name in the player's folder.</summary>
    public const string FileName = "undrawable-filters.txt";

    /// <summary>The presets kept in the player's folder.</summary>
    public static UndrawablePresets OfPlayer() => new(PlayerFiles.PathOf(FileName));

    /// <summary>The file they are kept in.</summary>
    public string File { get; } = file;

    /// <summary>Whether the preset at <paramref name="place"/> is one whose filter lost the context.</summary>
    /// <param name="place">Where the preset lies within the filters folder, its folders parted by "/", as the file keeps it.</param>
    public bool Has(string place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return System.IO.File.Exists(File) && System.IO.File.ReadAllLines(File).Contains(place, StringComparer.Ordinal);
    }

    /// <summary>Keeps the preset at <paramref name="place"/> as one whose filter lost the context.</summary>
    /// <param name="place">Where the preset lies within the filters folder; one kept already is not written twice.</param>
    public void Add(string place)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(place);
        if (!Has(place))
            System.IO.File.AppendAllLines(File, [place]);
    }
}
