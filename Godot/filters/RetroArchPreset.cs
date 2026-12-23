using System.Globalization;
using System.Text.RegularExpressions;

namespace Engine.Filters;

/// <summary>How a pass's size is set along one side, as RetroArch's presets name the ways.</summary>
public enum ScaleKind
{
    /// <summary>A multiple of what the pass reads: the pass before it, or the game's picture for the first.</summary>
    Source,

    /// <summary>A multiple of what the last pass draws to: the window's picture of the game.</summary>
    Viewport,

    /// <summary>A number of pixels.</summary>
    Absolute,

    /// <summary>A multiple of the game's picture.</summary>
    Original,
}

/// <summary>One side's size of a pass: how it is set, the multiple, and the pixels for an absolute size.</summary>
/// <param name="Kind">What it is a multiple of, or that it is a number of pixels.</param>
/// <param name="Factor">How many times that size it is; not read for a number of pixels.</param>
/// <param name="Pixels">How many pixels it is; not read for a multiple.</param>
public sealed record PassScale(ScaleKind Kind, float Factor, int Pixels)
{
    /// <summary>The size along the side, given what the pass reads, what the last pass draws to, and the game's picture, along it.</summary>
    /// <param name="source">How long the side of what the pass reads is, in pixels.</param>
    /// <param name="viewport">How long the side of the game's picture on the window is, in the window's pixels.</param>
    /// <param name="original">How long the side of the game's picture is, in the game's pixels.</param>
    public int Of(int source, int viewport, int original) => Kind switch
    {
        ScaleKind.Absolute => Pixels,
        ScaleKind.Viewport => Rounded(viewport * Factor),
        ScaleKind.Original => Rounded(original * Factor),
        _ => Rounded(source * Factor),
    };

    /// <summary>A size to the nearest whole pixel, a half away from nought, and never less than one.</summary>
    /// <param name="pixels">The side multiplied out, which may fall between two pixels.</param>
    private static int Rounded(float pixels) => Math.Max(1, (int)MathF.Round(pixels, MidpointRounding.AwayFromZero));
}

/// <summary>
/// One pass of a preset: its shader, how it reads what it is given (smoothed or not, unset leaving it to the frontend,
/// which RetroArch leaves unsmoothed), its wrapping, its frame count's wrap, what it draws to, and its size along each side
/// (none for the last pass's size, which is the window's picture).
/// </summary>
/// <param name="Shader">The full path of its shader's file.</param>
/// <param name="Linear">Whether what it reads is smoothed between texels; null where the preset does not say.</param>
/// <param name="Wrap">What it reads beyond the edges of what it is given.</param>
/// <param name="FrameCountMod">The count its frame count goes round at; 0 to let it run on.</param>
/// <param name="FloatFramebuffer">Whether it draws into a picture of floats.</param>
/// <param name="SrgbFramebuffer">Whether it asks for an sRGB picture to draw into, in place of which it is given one of floats.</param>
/// <param name="MipmapInput">Whether it reads smaller copies of what it is given for lower levels.</param>
/// <param name="Alias">The name other passes know what it draws by; null for none.</param>
/// <param name="ScaleX">How wide it draws; null where the preset sets no size.</param>
/// <param name="ScaleY">How tall it draws; null where the preset sets no size.</param>
public sealed record PresetPass(
    string Shader, bool? Linear, TextureWrap Wrap, int FrameCountMod, bool FloatFramebuffer, bool SrgbFramebuffer,
    bool MipmapInput, string? Alias, PassScale? ScaleX, PassScale? ScaleY);

/// <summary>A picture a preset reads besides the game's: its name, its file, and how it is read.</summary>
/// <param name="Name">What the shaders call the sampler that reads it.</param>
/// <param name="Path">The full path of the picture's file.</param>
/// <param name="Linear">Whether it is smoothed between texels.</param>
/// <param name="Wrap">What is read beyond its edges.</param>
/// <param name="Mipmap">Whether smaller copies of it are made and read for lower levels.</param>
public sealed record PresetTexture(string Name, string Path, bool Linear, TextureWrap Wrap, bool Mipmap);

/// <summary>
/// A RetroArch shader preset (<c>.glslp</c> or <c>.slangp</c>): its passes, the pictures it reads, and the values it
/// sets its shaders' parameters to. A preset may begin from another (<c>#reference</c>), whose settings its own override;
/// each path is read from the file it is written in.
/// </summary>
public sealed partial class RetroArchPreset
{
    /// <summary>One setting, with the folder of the file it was written in.</summary>
    /// <param name="Value">What it is set to, its quotes taken off.</param>
    /// <param name="Folder">Where that file lies, which a path the setting holds is read from.</param>
    private sealed record Entry(string Value, string Folder);

    /// <summary>Every setting of the preset and of what it references, by name, the last written standing.</summary>
    private readonly Dictionary<string, Entry> _entries;

    /// <summary>A preset made of its settings.</summary>
    /// <param name="path">The preset's file, which its errors name.</param>
    /// <param name="entries">Every setting read, by name, from which its passes and pictures are put together.</param>
    /// <exception cref="FormatException">The settings give no passes, or one of them cannot be used.</exception>
    private RetroArchPreset(string path, Dictionary<string, Entry> entries)
    {
        Path = path;
        _entries = entries;
        int count = Int("shaders") ?? throw new FormatException($"{path}: the preset says not how many shaders it has.");
        if (count < 1)
            throw new FormatException($"{path}: the preset has {count} shaders.");
        Passes = [.. Enumerable.Range(0, count).Select(Pass)];
        Textures = Get("textures") is { } list
            ? [.. list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Texture)]
            : [];
        FeedbackPass = Int("feedback_pass");
    }

    /// <summary>The preset's file.</summary>
    public string Path { get; }

    /// <summary>Its passes, in the order they are drawn; at least one.</summary>
    public IReadOnlyList<PresetPass> Passes { get; }

    /// <summary>The pictures it reads besides the game's, in the order it lists them.</summary>
    public IReadOnlyList<PresetTexture> Textures { get; }

    /// <summary>The pass a GLSL preset's "Feedback" textures read the last frame of, if it names one.</summary>
    public int? FeedbackPass { get; }

    /// <summary>The value the preset sets the parameter <paramref name="name"/> to, if it sets it.</summary>
    /// <param name="name">What the shader that declares the parameter calls it, which the preset's setting is named for.</param>
    public float? Parameter(string name) => Get(name) is { } value ? Number(value) : null;

    /// <summary>
    /// The number <paramref name="text"/> begins with, as RetroArch reads one (its <c>config_get_float</c>, which is
    /// C's strtod): whatever follows it is passed over, so "0.0.001" is nought, and a text that begins with no number
    /// is nought too (#4730: console-border's <c>BORDER</c>, a picture's name and a parameter's).
    /// </summary>
    /// <param name="text">A setting as written, in a preset or a shader, the spaces about it passed over.</param>
    public static float Number(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Match number = LeadingNumber().Match(text.Trim());
        return number.Success ? float.Parse(number.Value, NumberStyles.Float, CultureInfo.InvariantCulture) : 0f;
    }

    /// <summary>The number in decimal a text begins with, with its sign, its point and its exponent where it has them.</summary>
    [GeneratedRegex(@"^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?")]
    private static partial Regex LeadingNumber();

    /// <summary>Reads the preset at <paramref name="path"/>, its files read by <paramref name="readFile"/>.</summary>
    /// <param name="path">The preset's file, from whose folder what it names is found.</param>
    /// <param name="readFile">Gives a file's text by its full path; its errors are its own.</param>
    /// <exception cref="FormatException">The preset is malformed.</exception>
    public static RetroArchPreset Read(string path, Func<string, string> readFile)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(readFile);
        var entries = new Dictionary<string, Entry>();
        ReadInto(System.IO.Path.GetFullPath(path), readFile, entries, depth: 0);
        return new RetroArchPreset(path, entries);
    }

    /// <summary>Reads the settings of a preset file into <paramref name="entries"/>, those of what it references first, so that its own override them.</summary>
    /// <param name="path">The full path of the file, from whose folder what it references is found.</param>
    /// <param name="readFile">Gives a file's text by its full path.</param>
    /// <param name="entries">Where the settings are put, by name, one of the same name replaced.</param>
    /// <param name="depth">How many presets deep it is referenced, 0 for the preset itself.</param>
    private static void ReadInto(string path, Func<string, string> readFile, Dictionary<string, Entry> entries, int depth)
    {
        if (depth > 16)
            throw new FormatException($"{path}: presets reference each other more than 16 deep.");
        string folder = System.IO.Path.GetDirectoryName(path) ?? "";
        bool inComment = false;
        foreach (string raw in readFile(path).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            // A comment between /* and */ may run over lines, as RetroArch's config files allow.
            string line = raw.Trim();
            if (inComment)
            {
                int end = line.IndexOf("*/", StringComparison.Ordinal);
                if (end < 0)
                    continue;
                inComment = false;
                line = line[(end + 2)..].Trim();
            }

            if (line.StartsWith("/*", StringComparison.Ordinal))
            {
                int end = line.IndexOf("*/", 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    inComment = true;
                    continue;
                }

                line = line[(end + 2)..].Trim();
            }

            if (line.StartsWith("#reference", StringComparison.Ordinal) || line.StartsWith("#include", StringComparison.Ordinal))
            {
                string referenced = Unquoted(line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..].Trim());
                ReadInto(System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, referenced)), readFile, entries, depth + 1);
                continue;
            }

            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            // A line with no = is no entry, and RetroArch's config reader passes over it (#4734, patchy-blastem's
            // pn_modulator_luma_filter_level "2.7").
            int equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals < 0)
                continue;
            string key = line[..equals].Trim();
            string value = line[(equals + 1)..].Trim();
            // An unquoted value ends at the first space, as RetroArch reads it: whatever follows is a comment.
            if (!value.StartsWith('"'))
            {
                int end = value.IndexOfAny([' ', '\t', '#']);
                if (end >= 0)
                    value = value[..end];
            }

            entries[key] = new Entry(Unquoted(value), folder);
        }
    }

    /// <summary>A value without the quotes about it, what follows the closing one dropped; one that begins with no quote is as it is.</summary>
    /// <param name="value">What stands after a setting's "=", or after #reference.</param>
    private static string Unquoted(string value)
    {
        if (!value.StartsWith('"'))
            return value;
        int close = value.IndexOf('"', 1);
        return close < 0 ? value[1..] : value[1..close];
    }

    /// <summary>What a setting is set to; null where it is not set.</summary>
    /// <param name="key">What the preset calls the setting, as "scale_type0".</param>
    private string? Get(string key) => _entries.TryGetValue(key, out Entry? entry) ? entry.Value : null;

    /// <summary>The full path of the file a setting names, from the folder of the file it was written in; null where it is not set.</summary>
    /// <param name="key">What the preset calls the setting, as "shader0".</param>
    private string? PathOf(string key) =>
        _entries.TryGetValue(key, out Entry? entry) ? System.IO.Path.GetFullPath(System.IO.Path.Combine(entry.Folder, entry.Value)) : null;

    /// <summary>The whole number a setting is set to, a fraction taken to the nearest; null where it is not set.</summary>
    /// <param name="key">What the preset calls the setting, as "shaders".</param>
    private int? Int(string key) => Get(key) is { } value
        ? int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole)
            ? whole
            : (int)MathF.Round(Number(value), MidpointRounding.AwayFromZero)
        : null;

    /// <summary>The number a setting is set to, read as <see cref="Number"/> reads one; null where it is not set.</summary>
    /// <param name="key">What the preset calls the setting, as "scale0".</param>
    private float? Float(string key) => Get(key) is { } value ? Number(value) : null;

    /// <summary>Whether a setting is set to true, written as "true" or "1"; null where it is not set.</summary>
    /// <param name="key">What the preset calls the setting, as "filter_linear0".</param>
    /// <exception cref="FormatException">It is set to neither true nor false.</exception>
    private bool? Bool(string key) => Get(key) switch
    {
        null => null,
        "true" or "1" => true,
        "false" or "0" => false,
        { } other => throw new FormatException($"{Path}: \"{key}\" is \"{other}\", which is neither true nor false."),
    };

    /// <summary>
    /// A wrap mode, as RetroArch's <c>video_shader_wrap_str_to_mode</c> reads one: a name it does not know is its
    /// default, clamp_to_border, as unset is (#4736: shutter-to-side-by-side's "edge", cathode-retro's "clamp").
    /// </summary>
    /// <param name="key">What the preset calls the setting, as "wrap_mode0".</param>
    private TextureWrap Wrap(string key) => Get(key) switch
    {
        "clamp_to_edge" => TextureWrap.ClampToEdge,
        "repeat" => TextureWrap.Repeat,
        "mirrored_repeat" => TextureWrap.MirroredRepeat,
        _ => TextureWrap.ClampToBorder,
    };

    /// <summary>One pass, by the settings that end in its number; those not set are RetroArch's defaults.</summary>
    /// <param name="index">Which pass, counted from nought, as the settings' names count them.</param>
    /// <exception cref="FormatException">It names no shader, or a setting of its cannot be used.</exception>
    private PresetPass Pass(int index)
    {
        string shader = PathOf($"shader{index}") ?? throw new FormatException($"{Path}: the preset names no shader{index}.");
        string? both = Get($"scale_type{index}");
        string? typeX = both ?? Get($"scale_type_x{index}");
        string? typeY = both ?? Get($"scale_type_y{index}");
        PassScale? scaleX = null, scaleY = null;
        if (typeX is not null || typeY is not null)
        {
            scaleX = Scale(typeX, index, "x");
            scaleY = Scale(typeY, index, "y");
        }

        return new PresetPass(
            shader,
            Bool($"filter_linear{index}"),
            Wrap($"wrap_mode{index}"),
            Int($"frame_count_mod{index}") ?? 0,
            Bool($"float_framebuffer{index}") ?? false,
            Bool($"srgb_framebuffer{index}") ?? false,
            Bool($"mipmap_input{index}") ?? false,
            Get($"alias{index}") is { Length: > 0 } alias ? alias : null,
            scaleX,
            scaleY);
    }

    /// <summary>One side's size of pass <paramref name="index"/>: by the kind written for it, or a multiple of one of what it reads.</summary>
    /// <param name="kind">How the size is set, as the preset writes it; null where only the other side's is written.</param>
    /// <param name="index">Which pass, counted from nought, as the settings' names count them.</param>
    /// <param name="side">"x" for its width and "y" for its height, as the settings of one side are named.</param>
    private PassScale Scale(string? kind, int index, string side)
    {
        ScaleKind scaleKind = kind switch
        {
            null or "source" => ScaleKind.Source,
            "viewport" => ScaleKind.Viewport,
            "absolute" => ScaleKind.Absolute,
            "original" => ScaleKind.Original,
            _ => throw new FormatException($"{Path}: the pass {index}'s size is set by \"{kind}\", which is no way of setting it."),
        };
        if (scaleKind == ScaleKind.Absolute)
        {
            int pixels = Int($"scale{index}") ?? Int($"scale_{side}{index}")
                ?? throw new FormatException($"{Path}: the pass {index}'s absolute size gives no pixels.");
            return new PassScale(scaleKind, 1, pixels);
        }

        return new PassScale(scaleKind, Float($"scale{index}") ?? Float($"scale_{side}{index}") ?? 1, 0);
    }

    /// <summary>One of the preset's own pictures, by the settings that begin with its name.</summary>
    /// <param name="name">What the preset's list of its pictures calls it; one no file is set for is an error.</param>
    private PresetTexture Texture(string name) => new(
        name,
        PathOf(name) ?? throw new FormatException($"{Path}: the picture \"{name}\" names no file."),
        Bool($"{name}_linear") ?? false,
        Wrap($"{name}_wrap_mode"),
        Bool($"{name}_mipmap") ?? false);
}
