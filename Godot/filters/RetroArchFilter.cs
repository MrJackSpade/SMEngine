using System.Globalization;
using System.Text.RegularExpressions;
using Engine.Core;
using Godot;

namespace Engine.Filters;

/// <summary>
/// The game's picture drawn through a RetroArch shader preset (#4288), as RetroArch draws a core's frames: the picture
/// taken at the game's own pixels as the preset's original, each pass drawn into a picture of its own size in turn and
/// the last over the window, with the textures and values each pass's shader asks for by RetroArch's names: the pass
/// before's, the original's, earlier passes', the frames before's, the last frame of a pass, the preset's own pictures,
/// their sizes, the frame count and the preset's parameters. The frames before and the last frames move on with each of
/// the game's updates, as a core's frames do.
/// </summary>
public sealed partial class RetroArchFilter : PictureFilter
{
    /// <summary>What a texture a pass reads is: one of RetroArch's, by its kind and number.</summary>
    private enum Source
    {
        /// <summary>What the pass before drew, or the original for the first.</summary>
        Previous,

        /// <summary>The game's picture at its own pixels, as this frame has it.</summary>
        Original,

        /// <summary>The original as it was a number of frames before.</summary>
        History,

        /// <summary>What a pass drew this frame.</summary>
        Output,

        /// <summary>What a pass drew the frame before.</summary>
        Feedback,

        /// <summary>One of the preset's own pictures.</summary>
        Lut,
    }

    /// <summary>What a uniform of a pass is given.</summary>
    private abstract record Meaning;

    /// <summary>It is given a texture to read.</summary>
    /// <param name="Source">Whether that is the original, a pass's drawing, one of the preset's pictures, and so on.</param>
    /// <param name="Index">Which of that kind: how many frames before, which pass, or which of the preset's pictures; 0 for a kind of one.</param>
    private sealed record TextureOf(Source Source, int Index) : Meaning;

    /// <summary>It is given the size of a texture, in that texture's pixels.</summary>
    /// <param name="Source">The kind of texture measured.</param>
    /// <param name="Index">Which of that kind, counted as <see cref="TextureOf"/> counts them.</param>
    private sealed record SizeOf(Source Source, int Index) : Meaning;

    /// <summary>It is given the size of what the pass draws, in pixels.</summary>
    private sealed record OutputSize : Meaning;

    /// <summary>It is given the size of the game's picture on the window, in the window's pixels.</summary>
    private sealed record FinalViewportSize : Meaning;

    /// <summary>It is given the number of the frame, counted in the game's updates and set again on each.</summary>
    private sealed record FrameCount : Meaning;

    /// <summary>The original's width over its height.</summary>
    private sealed record OriginalAspect : Meaning;

    /// <summary>It is given one of the shaders' parameters.</summary>
    /// <param name="Value">What the preset sets the parameter to, or else what its shader starts it at.</param>
    private sealed record ParameterValue(float Value) : Meaning;

    /// <summary>It is given a value that never changes.</summary>
    /// <param name="Value">A number, a vector or a matrix; none at all for a uniform left as it starts.</param>
    private sealed record Fixed(Variant Value) : Meaning;

    /// <summary>A uniform as it is set: its name in the shader and what it is given.</summary>
    /// <param name="Uniform">The uniform as the pass was written with it, whose name and type it is set by.</param>
    /// <param name="Meaning">What RetroArch gives a uniform of that name.</param>
    private sealed record Binding(PassUniform Uniform, Meaning Meaning);

    /// <summary>
    /// One pass, read and written: its settings, its shader compiled, each uniform's meaning, whether it draws floats, and
    /// how many pictures it draws: one, or one for each of the unsigned numbers each of its texels holds (#4914).
    /// </summary>
    /// <param name="Settings">The pass as the preset sets it out, which gives its size and its frame count's wrap.</param>
    /// <param name="Shader">The Godot shader written of it, compiled.</param>
    /// <param name="Bindings">Its uniforms, each with what it is given.</param>
    /// <param name="Float">Whether what it draws into holds floats, as the preset or the shader asks, and not eight bits a colour.</param>
    /// <param name="Pictures">How many pictures it draws, 1 at least.</param>
    private sealed record Pass(PresetPass Settings, Shader Shader, IReadOnlyList<Binding> Bindings, bool Float, int Pictures);

    /// <summary>
    /// The shader that takes the game's picture at its own pixels, each from one of the window's pixels within it, the
    /// middle one or the one after the middle (<c>scale</c> of them across each), and the one that copies a picture as
    /// it is. The middle of a pixel an even scale across lies between two of the window's, and which of them a GPU reads
    /// there is chance, which loses a line of words that is not on the grid (#5221).
    /// </summary>
    private const string TakeCode = """
        shader_type canvas_item;
        render_mode unshaded, blend_disabled;
        uniform sampler2D picture : filter_nearest, repeat_disable;
        uniform float scale = 1.0;
        void fragment() {
            vec2 window = vec2(textureSize(picture, 0));
            vec2 pixel = floor(UV * window / scale);
            COLOR = vec4(texture(picture, (pixel * scale + floor(scale / 2.0) + 0.5) / window).rgb, 1.0);
        }
        """;

    /// <summary>The shader that copies a picture as it is: for the frames before, the last frames, and a last pass drawn into a picture of its own.</summary>
    private const string CopyCode = """
        shader_type canvas_item;
        render_mode unshaded, blend_disabled;
        uniform sampler2D picture : filter_nearest, repeat_disable;
        void fragment() {
            COLOR = texture(picture, UV);
        }
        """;

    /// <summary>The uniform the taking and the copying shader read their picture by.</summary>
    private static readonly StringName PictureUniform = "picture";

    /// <summary>The uniform the taking shader is told by how many of the window's pixels each of the game's takes across.</summary>
    private static readonly StringName ScaleUniform = "scale";

    /// <summary>The uniform a pass is told the size of what it draws by (<see cref="GodotShaderWriter.OutputPixelsUniform"/>).</summary>
    private static readonly StringName OutputPixelsUniform = GodotShaderWriter.OutputPixelsUniform;

    /// <summary>The uniform a GLSL pass is told by that it draws onto the window (<see cref="GodotShaderWriter.BottomUpUniform"/>).</summary>
    private static readonly StringName BottomUpUniform = GodotShaderWriter.BottomUpUniform;

    /// <summary>The uniform a pass of several numbers a texel is told by which of them it draws (<see cref="GodotShaderWriter.WordUniform"/>).</summary>
    private static readonly StringName WordUniform = GodotShaderWriter.WordUniform;

    /// <summary>The preset's passes, in the order they are drawn.</summary>
    private readonly IReadOnlyList<Pass> _passes;

    /// <summary>The preset's own pictures, each with how it is read, in the preset's order.</summary>
    private readonly IReadOnlyList<(PresetTexture Settings, Texture2D Texture)> _luts;

    /// <summary>The shader made of <see cref="TakeCode"/>.</summary>
    private readonly Shader _take = KeptShaders.Of(TakeCode);

    /// <summary>The shader made of <see cref="CopyCode"/>.</summary>
    private readonly Shader _copy = KeptShaders.Of(CopyCode);

    /// <summary>The materials of the passes, each with its pass, as last built, and the pictures moved on each update.</summary>
    private readonly List<(Pass Pass, ShaderMaterial Material)> _materials = [];

    /// <summary>The pictures drawn once for each of the game's updates, not for each frame of the display: the frames before and the last frames.</summary>
    private readonly List<SubViewport> _movedOnEachUpdate = [];

    /// <summary>A filter of a preset already read, showing nothing yet.</summary>
    /// <param name="preset">The preset's file, which it says it draws by.</param>
    /// <param name="passes">Its passes, compiled, in the order they are drawn.</param>
    /// <param name="luts">Its own pictures, loaded, each with how it is read.</param>
    private RetroArchFilter(string preset, IReadOnlyList<Pass> passes, IReadOnlyList<(PresetTexture, Texture2D)> luts)
    {
        Preset = preset;
        _passes = passes;
        _luts = luts;
    }

    /// <summary>The preset it draws by.</summary>
    public string Preset { get; }

    /// <summary>The filter of the preset at <paramref name="path"/>: its passes read, written as Godot shaders and compiled, and its pictures loaded.</summary>
    /// <param name="path">The preset's file, a <c>.glslp</c> or a <c>.slangp</c>, from which its shaders and pictures are found.</param>
    /// <param name="framesPerSecond">The frames a second the game's picture is said to come at, as RetroArch tells a shader a core's.</param>
    /// <exception cref="GlslException">A shader cannot be read, or uses what cannot be drawn.</exception>
    /// <exception cref="FormatException">The preset is malformed.</exception>
    /// <exception cref="IOException">A file of the preset cannot be read.</exception>
    public static RetroArchFilter Load(string path, float framesPerSecond)
    {
        RetroArchPreset preset = RetroArchPreset.Read(path, File.ReadAllText);
        RetroArchShader[] shaders = [.. preset.Passes.Select(pass => RetroArchShader.Read(pass.Shader, File.ReadAllText))];
        var parameters = new Dictionary<string, float>();
        foreach (ShaderParameter parameter in shaders.SelectMany(shader => shader.Parameters))
            parameters.TryAdd(parameter.Name, preset.Parameter(parameter.Name) ?? parameter.Initial);

        var luts = new List<(PresetTexture, Texture2D)>();
        foreach (PresetTexture texture in preset.Textures)
        {
            Image image = Image.LoadFromFile(texture.Path) ?? throw new IOException($"The picture \"{texture.Path}\" of the preset {path} cannot be read.");
            if (texture.Mipmap)
                image.GenerateMipmaps();
            luts.Add((texture, ImageTexture.CreateFromImage(image)));
        }

        var passes = new List<Pass>();
        for (int index = 0; index < shaders.Length; index++)
        {
            RetroArchShader shader = shaders[index];
            var meanings = new Dictionary<string, Meaning>();
            GodotPassShader written = shader.Write(name =>
            {
                Meaning meaning = MeaningOf(name, GlslType.Sampler2D, index, preset, shader.Slang, parameters, shaders, framesPerSecond);
                meanings[name] = meaning;
                return meaning is TextureOf texture ? LookOf(texture, index, preset, shaders) : new SamplerLook(false, TextureWrap.ClampToBorder, false);
            });
            var bindings = new List<Binding>();
            foreach (PassUniform uniform in written.Uniforms)
            {
                Meaning meaning = meanings.TryGetValue(uniform.Name, out Meaning? known)
                    ? known
                    : MeaningOf(uniform.Name, uniform.Type, index, preset, shader.Slang, parameters, shaders, framesPerSecond);
                bindings.Add(new Binding(uniform, meaning));
            }

            var compiled = new Shader { Code = written.Code };
            if (compiled.GetShaderUniformList().Count == 0)
                throw new GlslException($"{shader.Path}: Godot could not compile the pass written from it; its errors are in the log above.\n{written.Code}");
            PresetPass settings = preset.Passes[index];
            bool isFloat = settings.FloatFramebuffer || settings.SrgbFramebuffer
                || (shader.Format is { } format && (format.Contains("FLOAT", StringComparison.Ordinal) || format.Contains("SRGB", StringComparison.Ordinal)));
            if (index == shaders.Length - 1 && shader.Words > 1)
                throw new GlslException($"{shader.Path}: the last pass draws {shader.Words} numbers a texel, which are no colour to show.");
            passes.Add(new Pass(settings, compiled, bindings, isFloat, Math.Max(1, shader.Words)));
        }

        return new RetroArchFilter(path, passes, luts);
    }

    /// <summary>
    /// How a pass samples a texture: the source as the pass says, the original and frames before as the first pass does,
    /// a pass's drawing as the pass after it does; and a pass's drawing of unsigned numbers by as many pictures as it draws.
    /// </summary>
    /// <param name="texture">What is sampled, whose kind says which pass's settings it is read by.</param>
    /// <param name="pass">The pass that samples it, counted from nought.</param>
    /// <param name="preset">The preset, whose passes' and pictures' settings say how each is read.</param>
    /// <param name="shaders">The passes' shaders, in order, which say how many numbers a texel each draws.</param>
    private static SamplerLook LookOf(TextureOf texture, int pass, RetroArchPreset preset, IReadOnlyList<RetroArchShader> shaders)
    {
        PresetPass ReadBy(int index) => preset.Passes[Math.Min(index, preset.Passes.Count - 1)];
        SamplerLook From(PresetPass settings, int drawnBy = -1) =>
            new(settings.Linear ?? false, settings.Wrap, settings.MipmapInput, drawnBy < 0 ? 1 : Math.Max(1, shaders[drawnBy].Words));
        return texture.Source switch
        {
            Source.Previous => From(preset.Passes[pass], pass - 1),
            Source.Original or Source.History => From(preset.Passes[0]),
            Source.Output or Source.Feedback => From(ReadBy(texture.Index + 1), texture.Index),
            _ => new SamplerLook(preset.Textures[texture.Index].Linear, preset.Textures[texture.Index].Wrap, preset.Textures[texture.Index].Mipmap),
        };
    }

    /// <summary>
    /// What the uniform <paramref name="name"/> of pass <paramref name="pass"/> is given, by RetroArch's names: the
    /// slang format's, or GLSL's. A slang shader's uniform with no meaning is an error, as in RetroArch; a GLSL shader's
    /// is left as it starts, as GL leaves it: a sampler at texture unit 0, which RetroArch gives the pass's input
    /// (<c>Texture</c>), so that a sampler of a name of its own (Cg's <c>decal</c>) reads that (#4721).
    /// </summary>
    /// <param name="name">What the shader calls the uniform, by which alone RetroArch knows what to give it.</param>
    /// <param name="type">Its type, by which a sampler is told from a value of the same name.</param>
    /// <param name="pass">The pass it is a uniform of, counted from nought.</param>
    /// <param name="preset">The preset, whose passes' and pictures' names it may be.</param>
    /// <param name="slang">Whether the pass's shader is in the slang format, and not GLSL.</param>
    /// <param name="parameters">The value of each of the shaders' parameters, by its name.</param>
    /// <param name="shaders">The passes' shaders, in order, which may name their own pass.</param>
    /// <param name="framesPerSecond">The frames a second the game's picture is said to come at.</param>
    private static Meaning MeaningOf(string name, GlslType type, int pass, RetroArchPreset preset, bool slang, IReadOnlyDictionary<string, float> parameters, IReadOnlyList<RetroArchShader> shaders, float framesPerSecond)
    {
        // RetroArch binds a sampler only to a texture by its name, and a parameter's value only to a number: a sampler named
        // as a parameter is still the picture of its name (#4732, console-border's BORDER).
        bool sampler = type.Shape == GlslShape.Sampler;
        if (!sampler && parameters.TryGetValue(name, out float parameter))
            return new ParameterValue(parameter);
        int lut = sampler ? IndexOf(preset.Textures, texture => texture.Name == name) : -1;
        if (lut >= 0)
            return new TextureOf(Source.Lut, lut);
        Meaning? meaning = slang ? SlangMeaning(name, pass, preset, shaders) : GlslMeaning(name, pass, preset);
        if (meaning is not null)
            return meaning;
        meaning = CommonMeaning(name, framesPerSecond);
        if (meaning is not null)
            return meaning;
        if (slang)
            throw new GlslException($"{preset.Passes[pass].Shader}: the uniform \"{name}\" means nothing to RetroArch.");
        return type.Shape == GlslShape.Sampler ? new TextureOf(Source.Previous, 0) : new Fixed(default);
    }

    /// <summary>The values RetroArch gives both formats' shaders by the same names.</summary>
    /// <param name="name">What the shader calls the uniform, as "OutputSize".</param>
    /// <param name="framesPerSecond">The frames a second the game's picture is said to come at.</param>
    /// <returns>What it is given; null for a name that is none of these.</returns>
    private static Meaning? CommonMeaning(string name, float framesPerSecond) => name switch
    {
        "MVP" or "MVPMatrix" => new Fixed(new Projection(new Vector4(2, 0, 0, 0), new Vector4(0, 2, 0, 0), new Vector4(0, 0, 1, 0), new Vector4(-1, -1, 0, 1))),
        "OutputSize" => new OutputSize(),
        "FinalViewportSize" => new FinalViewportSize(),
        "FrameCount" => new FrameCount(),
        "OriginalAspect" or "OriginalAspectRotated" => new OriginalAspect(),
        "FrameDirection" => new Fixed(1),
        "FrameTimeDelta" => new Fixed((int)MathF.Round(1_000_000 / framesPerSecond)),
        "OriginalFPS" => new Fixed(framesPerSecond),
        "Rotation" => new Fixed(0),
        "TotalSubFrames" or "CurrentSubFrame" or "SwapCount" => new Fixed(1),
        "Gyroscope" or "Accelerometer" or "AccelerometerRest" => new Fixed(Vector3.Zero),

        // The game's picture is drawn as a standard one: HDR is off, at RetroArch's own levels for it.
        "EnableHDR" or "HDRMode" or "HDR10" or "SourceHDR" or "Passthrough" or "InverseTonemap" or "TonemapOperator"
            or "ExpandGamut" or "Scanlines" or "SubpixelLayout" or "MinNits" => new Fixed(0),
        "PaperWhiteNits" or "BrightnessNits" => new Fixed(200),
        "PeakNits" or "MaxNits" => new Fixed(1000),
        _ => null,
    };

    /// <summary>A fixed value as a uniform of <paramref name="type"/> takes it: a number as the uniform's kind of number.</summary>
    /// <param name="value">What the uniform is given; anything but a single number is given back as it is.</param>
    /// <param name="type">What the uniform is declared as: a float, a bool or a whole number.</param>
    private static Variant Typed(Variant value, GlslType type) => (value.VariantType, type) switch
    {
        (Variant.Type.Int or Variant.Type.Float, { Shape: GlslShape.Scalar, Scalar: GlslScalar.Float }) => value.AsSingle(),
        (Variant.Type.Int or Variant.Type.Float, { Shape: GlslShape.Scalar, Scalar: GlslScalar.Bool }) => value.AsSingle() != 0,
        (Variant.Type.Int or Variant.Type.Float, { Shape: GlslShape.Scalar }) => value.AsInt32(),
        _ => value,
    };

    /// <summary>A slang shader's names: Source, Original, OriginalHistory#, PassOutput#, PassFeedback#, User#, the passes' aliases, and each with Size.</summary>
    /// <param name="name">What the shader calls the uniform, as "PassOutput2" or "PassOutputSize2".</param>
    /// <param name="pass">The pass it is a uniform of, counted from nought; reading what a pass at or after it draws this frame is an error.</param>
    /// <param name="preset">The preset, whose passes' aliases and pictures' names it may be.</param>
    /// <param name="shaders">The passes' shaders, in order, whose own names stand for passes with no alias.</param>
    /// <returns>What it is given; null for a name that is none of these.</returns>
    private static Meaning? SlangMeaning(string name, int pass, RetroArchPreset preset, IReadOnlyList<RetroArchShader> shaders)
    {
        bool size = false;
        string texture = name;
        Match numberedSize = NumberedSize().Match(name);
        if (numberedSize.Success)
        {
            size = true;
            texture = numberedSize.Groups[1].Value + numberedSize.Groups[2].Value;
        }
        else if (name.EndsWith("Size", StringComparison.Ordinal))
        {
            size = true;
            texture = name[..^4];
        }

        (Source Source, int Index)? found = texture switch
        {
            "Source" => (Source.Previous, 0),
            "Original" or "OriginalHistory0" => (Source.Original, 0),
            _ => null,
        };
        found ??= Numbered(texture, "OriginalHistory", Source.History) ?? Numbered(texture, "PassOutput", Source.Output)
            ?? Numbered(texture, "PassFeedback", Source.Feedback) ?? Numbered(texture, "User", Source.Lut);
        for (int index = 0; found is null && index < preset.Passes.Count; index++)
        {
            string? alias = preset.Passes[index].Alias ?? shaders[index].Name;
            if (alias is null)
                continue;
            if (texture == alias)
                found = (Source.Output, index);
            else if (texture == alias + "Feedback")
                found = (Source.Feedback, index);
        }

        int lut = IndexOf(preset.Textures, each => each.Name == texture);
        if (found is null && lut >= 0)
            found = (Source.Lut, lut);
        if (found is not { } source)
            return null;
        if (source.Source == Source.Output && source.Index >= pass)
            throw new GlslException($"{preset.Passes[pass].Shader}: the pass {pass} reads what the pass {source.Index} draws, which is drawn after it.");
        return size ? new SizeOf(source.Source, source.Index) : new TextureOf(source.Source, source.Index);
    }

    /// <summary>
    /// A GLSL shader's names: Texture, TextureSize and InputSize for the source; Orig, PassPrev#, Pass#, Prev, Prev#,
    /// Feedback and the passes' aliases each with Texture, TextureSize or InputSize after it.
    /// </summary>
    /// <param name="name">What the shader calls the uniform, as "PassPrev2Texture".</param>
    /// <param name="pass">The pass it is a uniform of, counted from nought, which PassPrev# is counted back from.</param>
    /// <param name="preset">The preset, whose passes' aliases it may be and which names the pass "Feedback" is of.</param>
    /// <returns>What it is given; null for a name that is none of these.</returns>
    private static Meaning? GlslMeaning(string name, int pass, RetroArchPreset preset)
    {
        if (name is "Texture")
            return new TextureOf(Source.Previous, 0);
        if (name is "TextureSize" or "InputSize")
            return new SizeOf(Source.Previous, 0);
        Match match = GlslFrameName().Match(name);
        if (!match.Success)
            return null;
        string frame = match.Groups[1].Value;
        bool texture = match.Groups[2].Value == "Texture";
        (Source Source, int Index)? found = null;
        if (frame == "Orig" || frame == $"PassPrev{pass + 1}")
            found = (Source.Original, 0);
        else if (frame == "Prev")
            found = (Source.History, 1);
        else if (frame == "Feedback" && preset.FeedbackPass is { } feedback)
            found = (Source.Feedback, feedback);
        else if (frame.StartsWith("Prev", StringComparison.Ordinal) && int.TryParse(frame[4..], NumberStyles.None, CultureInfo.InvariantCulture, out int back))
            found = (Source.History, back + 1);
        else
        {
            for (int index = 0; index < pass && found is null; index++)
            {
                if (frame == $"Pass{index + 1}" || frame == $"PassPrev{pass - index}" || frame == preset.Passes[index].Alias)
                    found = (Source.Output, index);
            }
        }

        return found is not { } source ? null : texture ? new TextureOf(source.Source, source.Index) : new SizeOf(source.Source, source.Index);
    }

    /// <summary>The texture a name with a number after it stands for, as "PassOutput2".</summary>
    /// <param name="name">What the shader calls the texture, any "Size" taken out of it.</param>
    /// <param name="prefix">What it must begin with; all that follows must be the number.</param>
    /// <param name="source">The kind of texture that beginning stands for.</param>
    /// <returns>The kind and the number; null for a name that is not so written.</returns>
    private static (Source, int)? Numbered(string name, string prefix, Source source) =>
        name.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(name[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? (source, index)
            : null;

    /// <summary>The place of the first of a list that matches, counted from nought; -1 when none does.</summary>
    /// <typeparam name="T">What the list is of, as the preset's pictures.</typeparam>
    /// <param name="list">What is looked through, from its first on.</param>
    /// <param name="matches">Asked of each in turn, whether it is the one looked for.</param>
    private static int IndexOf<T>(IReadOnlyList<T> list, Func<T, bool> matches)
    {
        for (int index = 0; index < list.Count; index++)
        {
            if (matches(list[index]))
                return index;
        }

        return -1;
    }

    /// <summary>
    /// Builds the pictures the passes draw into for a picture <paramref name="size"/> of the game's pixels, each
    /// <paramref name="scale"/> of the window's across: in the order they are drawn, the frames before and the last
    /// frames first, as they must be copied before what they copy is drawn again, then the original, then the passes.
    /// </summary>
    /// <param name="picture">What the game draws, at the window's scale, which the original is taken from.</param>
    /// <param name="size">The width and height of the game's picture, in the game's pixels.</param>
    /// <param name="scale">How many of the window's pixels each of the game's takes across.</param>
    public override void Show(Texture2D picture, Vector2I size, int scale)
    {
        ArgumentNullException.ThrowIfNull(picture);
        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }

        _materials.Clear();
        _movedOnEachUpdate.Clear();
        Vector2I viewport = size * scale;
        var bindings = _passes.SelectMany(pass => pass.Bindings).ToList();
        int histories = bindings.Select(binding => binding.Meaning).Select(meaning => meaning switch
        {
            TextureOf { Source: Source.History } texture => texture.Index,
            SizeOf { Source: Source.History } sized => sized.Index,
            _ => 0,
        }).DefaultIfEmpty(0).Max();
        HashSet<int> fedBack = [.. bindings.Select(binding => binding.Meaning).OfType<TextureOf>().Where(texture => texture.Source == Source.Feedback).Select(texture => texture.Index)];

        // Each pass's size: as its preset sets it; the last, if its size is not set and nothing reads it back, is the window's.
        var sizes = new Vector2I[_passes.Count];
        Vector2I source = size;
        for (int index = 0; index < _passes.Count; index++)
        {
            PresetPass settings = _passes[index].Settings;
            sizes[index] = settings.ScaleX is { } scaleX && settings.ScaleY is { } scaleY
                ? new Vector2I(scaleX.Of(source.X, viewport.X, size.X), scaleY.Of(source.Y, viewport.Y, size.Y))
                : index == _passes.Count - 1 ? viewport : source;
            source = sizes[index];
        }

        int last = _passes.Count - 1;
        bool lastDrawnInPlace = _passes[last].Settings.ScaleX is null && !fedBack.Contains(last);

        var history = new SubViewport[histories + 1];
        for (int back = histories; back >= 1; back--)
            history[back] = Target($"History{back}", size, isFloat: false, movedOnEachUpdate: true);
        // A pass of several unsigned numbers a texel is drawn into a picture for each, as are its last frames (#4914).
        SubViewport[] Pictures(string name, int pass, bool movedOnEachUpdate) =>
            [.. Enumerable.Range(0, _passes[pass].Pictures).Select(word => Target(word == 0 ? name : $"{name}Word{word}", sizes[pass], _passes[pass].Float, movedOnEachUpdate))];
        var feedback = new Dictionary<int, SubViewport[]>();
        foreach (int index in fedBack.Order())
            feedback[index] = Pictures($"Feedback{index}", index, movedOnEachUpdate: true);
        SubViewport original = Target("Original", size, isFloat: false, movedOnEachUpdate: false);
        var outputs = new SubViewport[]?[_passes.Count];
        for (int index = 0; index < _passes.Count; index++)
        {
            if (index != last || !lastDrawnInPlace)
                outputs[index] = Pictures($"Pass{index}", index, movedOnEachUpdate: false);
        }

        history[0] = original;
        DrawInto(original, size, _take, material =>
        {
            material.SetShaderParameter(PictureUniform, picture);
            material.SetShaderParameter(ScaleUniform, (float)scale);
        });
        for (int back = 1; back <= histories; back++)
        {
            Texture2D before = history[back - 1].GetTexture();
            DrawInto(history[back], size, _copy, material => material.SetShaderParameter(PictureUniform, before));
        }

        foreach ((int index, SubViewport[] copies) in feedback)
        {
            for (int word = 0; word < copies.Length; word++)
            {
                Texture2D drawn = outputs[index]![word].GetTexture();
                DrawInto(copies[word], sizes[index], _copy, material => material.SetShaderParameter(PictureUniform, drawn));
            }
        }

        Texture2D TextureFor(Source kind, int index, int pass, int word) => kind switch
        {
            Source.Previous => pass == 0 ? original.GetTexture() : outputs[pass - 1]![word].GetTexture(),
            Source.Original => original.GetTexture(),
            Source.History => history[index].GetTexture(),
            Source.Output => outputs[index]![word].GetTexture(),
            Source.Feedback => feedback[index][word].GetTexture(),
            _ => _luts[index].Texture,
        };
        Vector2I SizeFor(Source kind, int index, int pass) => kind switch
        {
            Source.Previous => pass == 0 ? size : sizes[pass - 1],
            Source.Original or Source.History => size,
            Source.Output or Source.Feedback => sizes[index],
            _ => new Vector2I(_luts[index].Texture.GetWidth(), _luts[index].Texture.GetHeight()),
        };

        for (int index = 0; index < _passes.Count; index++)
        {
            int pass = index;
            Vector2I drawn = sizes[index];
            void Bind(ShaderMaterial material, int word)
            {
                if (_passes[pass].Pictures > 1)
                    material.SetShaderParameter(WordUniform, word);
                material.SetShaderParameter(OutputPixelsUniform, (Vector2)drawn);
                material.SetShaderParameter(BottomUpUniform, pass == last && lastDrawnInPlace);
                foreach ((PassUniform uniform, Meaning meaning) in _passes[pass].Bindings)
                {
                    Variant value = meaning switch
                    {
                        TextureOf texture => TextureFor(texture.Source, texture.Index, pass, uniform.Word),
                        SizeOf sized => SizeValue(SizeFor(sized.Source, sized.Index, pass), uniform.Type),
                        OutputSize => SizeValue(drawn, uniform.Type),
                        FinalViewportSize => SizeValue(viewport, uniform.Type),
                        FrameCount => default,
                        OriginalAspect => (float)size.X / size.Y,
                        ParameterValue parameter => parameter.Value,
                        Fixed { Value.VariantType: Variant.Type.Nil } => default,
                        Fixed fixedValue => Typed(fixedValue.Value, uniform.Type),
                        _ => throw new InvalidOperationException($"The uniform \"{uniform.Name}\" has no value."),
                    };
                    if (value.VariantType != Variant.Type.Nil)
                        material.SetShaderParameter(uniform.WrittenAs, value);
                }

                _materials.Add((_passes[pass], material));
            }

            if (outputs[index] is { } targets)
            {
                for (int word = 0; word < targets.Length; word++)
                {
                    int drawnWord = word;
                    DrawInto(targets[word], drawn, _passes[index].Shader, material => Bind(material, drawnWord));
                }

                continue;
            }

            AddChild(new ColorRect { Name = "Shown", Size = size, MouseFilter = Control.MouseFilterEnum.Ignore, Material = MaterialOf(_passes[index].Shader, material => Bind(material, 0)) });
        }

        if (!lastDrawnInPlace)
        {
            Texture2D drawnLast = outputs[last]![0].GetTexture();
            AddChild(new ColorRect
            {
                Name = "Shown",
                Size = size,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Material = MaterialOf(_copy, material => material.SetShaderParameter(PictureUniform, drawnLast)),
            });
        }

        ShowFrameCount();
    }

    /// <summary>A picture a pass or copy is drawn into, of <paramref name="size"/>, in the order pictures are drawn.</summary>
    /// <param name="name">What its node is called, as "Pass0" or "History1".</param>
    /// <param name="size">How wide and tall it is, in pixels of its own.</param>
    /// <param name="isFloat">Whether it holds floats, and not eight bits a colour.</param>
    /// <param name="movedOnEachUpdate">Whether it is drawn once for each of the game's updates; otherwise it is drawn for every frame of the display.</param>
    private SubViewport Target(string name, Vector2I size, bool isFloat, bool movedOnEachUpdate)
    {
        var target = new SubViewport
        {
            Name = name,
            Size = size,
            TransparentBg = true,
            Disable3D = true,
            UseHdr2D = isFloat,
            GuiDisableInput = true,
            RenderTargetUpdateMode = movedOnEachUpdate ? SubViewport.UpdateMode.Once : SubViewport.UpdateMode.Always,
        };
        AddChild(target);
        if (movedOnEachUpdate)
            _movedOnEachUpdate.Add(target);
        return target;
    }

    /// <summary>Draws <paramref name="shader"/> over the whole of <paramref name="target"/>.</summary>
    /// <param name="target">The picture drawn into, which is given a rectangle that covers it.</param>
    /// <param name="size">How wide and tall that rectangle is, in pixels: as the picture is.</param>
    /// <param name="shader">What colours the rectangle: a pass's shader, or the taking or copying one.</param>
    /// <param name="bind">Gives the shader's material its uniforms.</param>
    private static void DrawInto(SubViewport target, Vector2I size, Shader shader, Action<ShaderMaterial> bind) =>
        target.AddChild(new ColorRect { Name = "Drawn", Size = size, MouseFilter = Control.MouseFilterEnum.Ignore, Material = MaterialOf(shader, bind) });

    /// <summary>A new material of a shader, its uniforms given.</summary>
    /// <param name="shader">What the material draws with; the same shader may have many materials.</param>
    /// <param name="bind">Gives the material its uniforms, once it is made.</param>
    private static ShaderMaterial MaterialOf(Shader shader, Action<ShaderMaterial> bind)
    {
        var material = new ShaderMaterial { Shader = shader };
        bind(material);
        return material;
    }

    /// <summary>A size as a uniform of <paramref name="type"/> takes it: a vec2 of the size, or a vec4 of it and its reciprocals.</summary>
    /// <param name="size">The width and height told, in pixels.</param>
    /// <param name="type">What the uniform is declared as; one of four components is given the reciprocals too.</param>
    private static Variant SizeValue(Vector2I size, GlslType type) => type.Size == 4
        ? new Vector4(size.X, size.Y, 1f / size.X, 1f / size.Y)
        : new Vector2(size.X, size.Y);

    /// <summary>Each of the game's updates is a frame of the core's: the frame count moves on, and the frames before and last frames are copied once.</summary>
    /// <param name="delta">The update's length in seconds, which nothing here goes by.</param>
    public override void _PhysicsProcess(double delta)
    {
        foreach (SubViewport moved in _movedOnEachUpdate)
            moved.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        ShowFrameCount();
    }

    /// <summary>Tells every pass that asks for it the number of the frame, wrapped where the preset wraps it for that pass.</summary>
    private void ShowFrameCount()
    {
        // RetroArch counts a shader's frames from when the content starts, on across a change of shader (#4729): here the
        // game's updates since it started, which Godot counts as its physics frames.
        long frames = (long)Godot.Engine.GetPhysicsFrames();
        foreach ((Pass pass, ShaderMaterial shown) in _materials)
        {
            foreach (Binding binding in pass.Bindings.Where(binding => binding.Meaning is FrameCount))
            {
                long count = pass.Settings.FrameCountMod > 0 ? frames % pass.Settings.FrameCountMod : frames;
                Variant value = binding.Uniform.Type.Scalar == GlslScalar.Float ? (float)count : (Variant)(int)(count & int.MaxValue);
                shown.SetShaderParameter(binding.Uniform.WrittenAs, value);
            }
        }
    }

    /// <summary>A slang shader's name for the size of a numbered texture, whose "Size" stands before the number: the texture's name, and the number.</summary>
    [GeneratedRegex(@"^(OriginalHistory|PassOutput|PassFeedback|User)Size(\d+)$")]
    private static partial Regex NumberedSize();

    /// <summary>A GLSL shader's name for a frame's texture or its size: what the frame is called, and which of the three words follows.</summary>
    [GeneratedRegex(@"^(.+?)(Texture|TextureSize|InputSize)$")]
    private static partial Regex GlslFrameName();
}
