using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Engine.Filters;

/// <summary>A setting of a RetroArch shader the player could move: its name, what it is called, and its starting value, range and step.</summary>
/// <param name="Name">What the shader's code and its preset call it.</param>
/// <param name="Description">What it is called to the player, in the shader's own words.</param>
/// <param name="Initial">What it is where the preset sets it to nothing.</param>
/// <param name="Minimum">The least it may be.</param>
/// <param name="Maximum">The most it may be.</param>
/// <param name="Step">How far one move of it takes it; 0 where the shader does not say.</param>
public sealed record ShaderParameter(string Name, string Description, float Initial, float Minimum, float Maximum, float Step);

/// <summary>
/// One pass's shader as RetroArch writes them: a GLSL file (<c>.glsl</c>) whose vertex and fragment stages are chosen by
/// the macros VERTEX and FRAGMENT, as RetroArch's GL drivers run them on GLES 3, or a Vulkan GLSL file (<c>.slang</c>)
/// split into its stages by <c>#pragma stage</c>; either read and checked, ready to be written as a Godot shader.
/// </summary>
public sealed partial class RetroArchShader
{
    /// <summary>A shader read and checked.</summary>
    /// <param name="path">The file it was read from.</param>
    /// <param name="slang">Whether it is in the slang format; otherwise it is GLSL.</param>
    /// <param name="name">What it calls its pass; null for nothing, as a GLSL one always is.</param>
    /// <param name="format">The format it asks its pass to draw to; null for none, as a GLSL one always has.</param>
    /// <param name="parameters">What the player could move in it, in the order they are written.</param>
    /// <param name="vertex">The stage that places the quad, checked.</param>
    /// <param name="fragment">The stage that colours each pixel, checked.</param>
    private RetroArchShader(string path, bool slang, string? name, string? format, IReadOnlyList<ShaderParameter> parameters, GlslProgram vertex, GlslProgram fragment)
    {
        Path = path;
        Slang = slang;
        Name = name;
        Format = format;
        Parameters = parameters;
        Vertex = vertex;
        Fragment = fragment;
    }

    /// <summary>The file it was read from.</summary>
    public string Path { get; }

    /// <summary>Whether it is in the slang format; otherwise it is GLSL.</summary>
    public bool Slang { get; }

    /// <summary>The name a slang shader gives its pass (<c>#pragma name</c>), if any.</summary>
    public string? Name { get; }

    /// <summary>The format a slang shader asks its pass to draw to (<c>#pragma format</c>), if any.</summary>
    public string? Format { get; }

    /// <summary>Its parameters, in the order they are written.</summary>
    public IReadOnlyList<ShaderParameter> Parameters { get; }

    /// <summary>Its vertex stage, checked, which places the quad the pass is drawn over.</summary>
    public GlslProgram Vertex { get; }

    /// <summary>Its fragment stage, checked, which gives each pixel its colour.</summary>
    public GlslProgram Fragment { get; }

    /// <summary>How many unsigned numbers each texel its pass draws holds (RetroArch's UINT formats): none if it draws a colour.</summary>
    public int Words => GodotShaderWriter.WordsDrawn(Fragment);

    /// <summary>The macros a GLSL shader is read with, besides its stage's: as RetroArch runs it on GLES 3, its parameters uniforms.</summary>
    private static readonly Dictionary<string, string> GlslDefined = new()
    {
        ["__VERSION__"] = "300",
        ["GL_ES"] = "1",
        ["GL_FRAGMENT_PRECISION_HIGH"] = "1",
        ["PARAMETER_UNIFORM"] = "1",
    };

    /// <summary>Reads the shader at <paramref name="path"/>, its files read by <paramref name="readFile"/>.</summary>
    /// <param name="path">The shader's file; one that ends in <c>.slang</c> is in the slang format, and any other is GLSL.</param>
    /// <param name="readFile">Gives a file's text by its path; its errors are its own.</param>
    /// <exception cref="GlslException">The shader cannot be read, or uses what cannot be drawn.</exception>
    public static RetroArchShader Read(string path, Func<string, string> readFile)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(readFile);
        bool slang = path.EndsWith(".slang", StringComparison.OrdinalIgnoreCase);
        string text = Included(path, readFile, depth: 0);
        List<ShaderParameter> parameters = ParametersIn(text, path);
        (string, string) NoInclude(string from, string written) =>
            throw new GlslException($"{from}: an #include is met where all of them were read already.");
        if (!slang)
        {
            GlslProgram ReadStage(string stage)
            {
                var defined = new Dictionary<string, string>(GlslDefined) { [stage] = "1" };
                List<GlslToken> words = new GlslPreprocessor(defined, NoInclude).Run(text, path);
                return GlslChecker.Check(GlslParser.Parse(words), stage == "VERTEX");
            }

            return new RetroArchShader(path, slang: false, null, null, parameters, ReadStage("VERTEX"), ReadStage("FRAGMENT"));
        }

        // A slang file's lines before its first stage are both stages'; its name and format are the pass's. Each stage
        // is given a blank line for each of the other's, so that both keep the file's line numbers.
        var vertex = new StringBuilder();
        var fragment = new StringBuilder();
        string? stage = null, name = null, format = null;
        bool seenVertex = false, seenFragment = false;
        foreach (string line in text.Split('\n'))
        {
            Match pragma = PragmaLine().Match(line);
            string value = pragma.Success ? pragma.Groups[2].Value.Trim() : "";
            if (pragma.Success && pragma.Groups[1].Value == "stage")
            {
                stage = value switch
                {
                    "vertex" or "fragment" => value,
                    _ => throw new GlslException($"{path}: there is no stage \"{value}\"; a slang shader has a vertex and a fragment stage."),
                };
                seenVertex |= value == "vertex";
                seenFragment |= value == "fragment";
                vertex.Append('\n');
                fragment.Append('\n');
                continue;
            }

            if (pragma.Success && pragma.Groups[1].Value == "name")
                name = value;
            if (pragma.Success && pragma.Groups[1].Value == "format")
                format = value;
            vertex.Append(stage is null or "vertex" ? line : "").Append('\n');
            fragment.Append(stage is null or "fragment" ? line : "").Append('\n');
        }

        if (!seenVertex || !seenFragment)
            throw new GlslException($"{path}: a slang shader has a vertex and a fragment stage, each begun by #pragma stage.");
        GlslProgram Check(StringBuilder stage, bool isVertex) =>
            GlslChecker.Check(GlslParser.Parse(new GlslPreprocessor(new Dictionary<string, string>(), NoInclude).Run(stage.ToString(), path)), isVertex);
        return new RetroArchShader(path, slang: true, name, format, parameters, Check(vertex, isVertex: true), Check(fragment, isVertex: false));
    }

    /// <summary>
    /// Writes the pass as a Godot shader, each sampler reading as <paramref name="lookOf"/> says for its name, each
    /// attribute given what RetroArch gives it: in the slang format by its location, in GLSL by its name.
    /// </summary>
    /// <param name="lookOf">Gives how a sampler is read, by its uniform's name as the shader has it.</param>
    public GodotPassShader Write(Func<string, SamplerLook> lookOf) =>
        GodotShaderWriter.Write(Vertex, Fragment, byLocation: Slang, lookOf, variable => Slang
            ? variable.Location switch
            {
                0 => AttributeValue.Position,
                1 => AttributeValue.TexCoord,
                _ => AttributeValue.Unset,
            }
            : variable.Name switch
            {
                "VertexCoord" => AttributeValue.Position,
                "Color" => AttributeValue.White,
                { } named when named.EndsWith("TexCoord", StringComparison.Ordinal) => AttributeValue.TexCoord,
                _ => AttributeValue.Unset,
            });

    /// <summary>
    /// The text of <paramref name="path"/> with every file it includes put in its place, as RetroArch reads a shader:
    /// before anything else, whatever conditional the include stands in, each path from the file that includes it.
    /// </summary>
    /// <param name="path">The shader's file, or that of one it includes, from whose folder its own includes are found.</param>
    /// <param name="readFile">Gives a file's text by its path.</param>
    /// <param name="depth">How many files deep it is included, 0 for the shader itself.</param>
    private static string Included(string path, Func<string, string> readFile, int depth)
    {
        if (depth > 32)
            throw new GlslException($"{path}: files include each other more than 32 deep.");
        string text = readFile(path);
        var output = new StringBuilder(text.Length);
        foreach (string line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            Match include = IncludeLine().Match(line);
            if (!include.Success)
            {
                output.Append(line).Append('\n');
                continue;
            }

            string directory = System.IO.Path.GetDirectoryName(path) ?? "";
            string included = System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, include.Groups[1].Value));
            output.Append(Included(included, readFile, depth + 1));
        }

        return output.ToString();
    }

    /// <summary>The parameters the text declares by <c>#pragma parameter</c>, each once by its name.</summary>
    /// <param name="text">The whole shader, every file it includes in its place.</param>
    /// <param name="path">The shader's file, which the error of a parameter declared twice differently names.</param>
    private static List<ShaderParameter> ParametersIn(string text, string path)
    {
        var parameters = new List<ShaderParameter>();
        foreach (string line in text.Split('\n'))
        {
            Match match = ParameterLine().Match(line);
            if (!match.Success)
                continue;
            float Number(int group) => RetroArchPreset.Number(match.Groups[group].Value);
            string name = match.Groups[1].Value;
            var parameter = new ShaderParameter(name, match.Groups[2].Value, Number(3), Number(4), Number(5), match.Groups[6].Success ? Number(6) : 0);
            if (parameters.FirstOrDefault(each => each.Name == name) is { } known)
            {
                if (known != parameter)
                    throw new GlslException($"{path}: the parameter \"{name}\" is declared twice, differently.");
                continue;
            }

            parameters.Add(parameter);
        }

        return parameters;
    }

    /// <summary>A line that includes a file: the path in its quotes.</summary>
    [GeneratedRegex(@"^\s*#\s*include\s+""([^""]+)""")]
    private static partial Regex IncludeLine();

    /// <summary>A slang shader's line that begins a stage, or names its pass or the format it draws to: which of them, and what it says.</summary>
    [GeneratedRegex(@"^\s*#\s*pragma\s+(stage|name|format)\s+(.*)$")]
    private static partial Regex PragmaLine();

    // RetroArch reads the numbers as C's strtod does, each after any spaces: the first may follow the description's
    // closing quote with none (#4727, kaizer's "sy").
    /// <summary>A line that declares a parameter: its name, its description, its starting value, its least and its most, and its step if it is written.</summary>
    [GeneratedRegex(@"^\s*#\s*pragma\s+parameter\s+(\S+)\s+""([^""]*)""\s*(\S+)\s+(\S+)\s+(\S+)(?:\s+(\S+))?")]
    private static partial Regex ParameterLine();
}
