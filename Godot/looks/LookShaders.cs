using System.Text;
using Engine.Content;
using Engine.Core;
using Godot;

namespace Engine.Looks;

/// <summary>
/// The shaders of looks (#5311): files of Godot's shading language in a look's folder, which take in the parts every look
/// may (<see cref="LookPieces"/>). Each is made through <see cref="KeptShaders"/>, as the game's own are, so that it is
/// compiled once and drawn before play (<see cref="ShaderSetup"/>); one that does not compile is its mod's error, naming the
/// file and the line.
/// </summary>
public static partial class LookShaders
{
    /// <summary>What the file of a look's shader ends in.</summary>
    public const string Ending = ".gdshader";

    /// <summary>A shader of a look's, its parts put in, with the file and line each of its lines came from.</summary>
    /// <param name="Text">The whole shader.</param>
    /// <param name="Lines">For each line of it, from the first, the line of the look's file it is, or the line that took in the part it is of.</param>
    public sealed record Expanded(string Text, IReadOnlyList<int> Lines);

    /// <summary>
    /// <paramref name="text"/>, the shader of a look's file <paramref name="file"/>, with each part it takes in put in place of
    /// the line that names it, once, and the parts those take in before them, each one of <paramref name="pieces"/>, the engine's and the game's
    /// (<see cref="GameDefinition.AllLookPieces"/>).
    /// </summary>
    /// <param name="file">The file's path within the assets tree, for what is said where a line is wrong.</param>
    /// <param name="text">The file's whole text.</param>
    /// <param name="pieces">The parts it may take in, each by its name: the engine's and the game's.</param>
    /// <exception cref="ContentException">A line takes in a part there is not, or a file of the mod's own.</exception>
    public static Expanded Expand(string file, string text, IReadOnlyDictionary<string, string> pieces)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pieces);
        var written = new StringBuilder();
        var lines = new List<int>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        string[] own = text.Replace("\r\n", "\n").Split('\n');
        for (int at = 0; at < own.Length; at++)
            Put(own[at], at + 1);
        return new Expanded(written.ToString(), lines);

        void Put(string line, int from)
        {
            if (PartOf(line) is not { } part)
            {
                written.Append(line).Append('\n');
                lines.Add(from);
                return;
            }

            if (!pieces.TryGetValue(part, out string? piece))
                throw new ContentException(file, $"line {from} takes in \"{part}\", and a look's shader takes in only the parts {string.Join(", ", pieces.Keys.Select(name => LookPieces.Prefix + name))}.");
            if (!taken.Add(part))
                return;
            foreach (string pieceLine in piece.Replace("\r\n", "\n").Split('\n'))
                Put(pieceLine, from);
        }
    }

    /// <summary>The part a line takes in, by its name after <see cref="LookPieces.Prefix"/>; null for a line that takes in none.</summary>
    /// <param name="line">The line, as the file has it; what it names without the prefix is given back as it is.</param>
    /// <exception cref="ContentException">It takes in something that is not a part of a look's.</exception>
    private static string? PartOf(string line)
    {
        string trimmed = line.Trim();
        if (!trimmed.StartsWith("#include", StringComparison.Ordinal))
            return null;
        string named = trimmed["#include".Length..].Trim().Trim('"');
        return named.StartsWith(LookPieces.Prefix, StringComparison.Ordinal) ? named[LookPieces.Prefix.Length..] : named;
    }

    /// <summary>
    /// The shader of the look's file at <paramref name="path"/>, read through <paramref name="content"/>, made once and kept
    /// (<see cref="KeptShaders"/>), the parts it takes in from <paramref name="pieces"/>.
    /// </summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="path">The file's path within the assets tree.</param>
    /// <param name="pieces">The parts it may take in, each by its name: the engine's and the game's.</param>
    /// <exception cref="ContentException">It is no shader file, takes in what is not a part of a look's, or does not compile, the line named.</exception>
    public static Shader Of(ContentLibrary content, string path, IReadOnlyDictionary<string, string> pieces)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!path.EndsWith(Ending, StringComparison.Ordinal) || !path.StartsWith(LookFile.Folder + "/", StringComparison.Ordinal))
            throw new ContentException(path, $"is no shader of a look's: a look's shader is a file ending in {Ending} under {LookFile.Folder}/.");
        // A shader is no data file: it is read from the file the path reads, as a filter's shaders are.
        Expanded expanded = Expand(path, content.ReadText(path), pieces);
        (Shader shader, ShaderError? error) = Compiled(expanded.Text);
        if (error is null)
            return shader;
        int line = error.Line >= 1 && error.Line <= expanded.Lines.Count ? expanded.Lines[error.Line - 1] : 0;
        throw new ContentException(path, $"does not compile: {error.Message}")
        {
            InMod = content.LaidFolderOf(path) is { } folder ? new ModPlace(folder, path, line) : null,
        };
    }

    /// <summary>
    /// The shader of the look's file at <paramref name="path"/>, which was made as the mods were laid (<see cref="Check"/>),
    /// and drawn before play: what a pen draws with, so that no shader of a look is first made in a room.
    /// </summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="path">The file's path within the assets tree.</param>
    /// <param name="pieces">The parts it may take in, each by its name: the engine's and the game's.</param>
    /// <exception cref="InvalidOperationException">It was not made as the mods were laid.</exception>
    public static Shader Kept(ContentLibrary content, string path, IReadOnlyDictionary<string, string> pieces)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.LookShaders.TryGetValue(path, out Shader? made))
            return made;
        if (!KeptShaders.Holds(Expand(path, content.ReadText(path), pieces).Text))
            throw new InvalidOperationException($"The look's shader {path} was not made as the mods were laid, and would be first made in a room.");
        return Of(content, path, pieces);
    }

    /// <summary>Has every look's shader laid over the assets read through <paramref name="content"/> made (<see cref="Of"/>), so that one that does not compile fails now.</summary>
    /// <param name="content">The library, the mods just laid over it.</param>
    /// <param name="pieces">The parts a look's shader may take in, each by its name: the engine's and the game's.</param>
    /// <exception cref="ContentException">One does not compile, or takes in what is not a part of a look's.</exception>
    public static void Check(ContentLibrary content, IReadOnlyDictionary<string, string> pieces)
    {
        ArgumentNullException.ThrowIfNull(content);
        foreach (string file in content.FilesWithin(LookFile.Folder).Where(file => file.EndsWith(Ending, StringComparison.Ordinal)))
            content.LookShaders[$"{LookFile.Folder}/{file}"] = Of(content, $"{LookFile.Folder}/{file}", pieces);
    }

    /// <summary>
    /// The shaders of every look in <paramref name="folders"/>, the folders of the mods switched on, each by where it is
    /// from and its text with its parts put in: what is drawn before play (<see cref="ShaderSetup.ForLooks"/>). A file one
    /// folder holds and an earlier one holds too is the earlier one's, as the folders are laid.
    /// </summary>
    /// <param name="folders">The folders on disk, the first laid over the rest.</param>
    /// <param name="pieces">The parts a look's shader may take in, each by its name: the engine's and the game's.</param>
    /// <returns>The shaders in order of their files' paths.</returns>
    /// <exception cref="ContentException">One takes in what is not a part of a look's.</exception>
    public static IReadOnlyList<(string From, string Text)> In(IEnumerable<string> folders, IReadOnlyDictionary<string, string> pieces)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var found = new SortedDictionary<string, (string From, string Text)>(StringComparer.Ordinal);
        foreach (string folder in folders)
        {
            string looks = Path.Combine(folder, LookFile.Folder);
            if (!Directory.Exists(looks))
                continue;
            foreach (string file in Directory.EnumerateFiles(looks, "*" + Ending, SearchOption.AllDirectories))
            {
                string path = LookFile.Folder + "/" + Path.GetRelativePath(looks, file).Replace('\\', '/');
                if (!found.ContainsKey(path))
                    found[path] = ($"{folder}: {path}", Expand(path, File.ReadAllText(file), pieces).Text);
            }
        }

        return [.. found.Values];
    }

    /// <summary>What Godot said was wrong with a shader as it compiled it.</summary>
    /// <param name="Line">The line of the whole shader, its parts put in, counting from 1.</param>
    /// <param name="Message">What Godot said.</param>
    private sealed record ShaderError(int Line, string Message);

    /// <summary>
    /// The shader of <paramref name="text"/>, made once and kept, and what Godot said was wrong as it read it, if anything.
    /// Godot reads a shader as its code is set, and tells what is wrong to its loggers alone.
    /// </summary>
    /// <param name="text">The whole shader, its parts put in.</param>
    private static (Shader Shader, ShaderError? Error) Compiled(string text)
    {
        // One listener for as long as the program runs, and one shader read at a time: a listener made for each shader
        // was let go after it, and one made as the last was being collected found its class's script gone, which
        // stops the program (#5474).
        lock (Reading)
        {
            HeardShaderErrors heard = Heard;
            heard.Forget();
            OS.AddLogger(heard);
            try
            {
                Shader shader = KeptShaders.Of(text);

                // Godot's renderer may read the code on a thread of its own, later: asking what the shader holds waits until it has.
                _ = shader.GetShaderUniformList();
                lock (Failed)
                {
                    // A shader is read once, as it is first made: what was wrong with it then is wrong with it each time it is asked for.
                    if (heard.First is { } error)
                        Failed[text] = error;
                    return (shader, Failed.GetValueOrDefault(text));
                }
            }
            finally
            {
                OS.RemoveLogger(heard);
            }
        }
    }

    /// <summary>Held while a shader is read: the one listener hears one shader at a time.</summary>
    private static readonly System.Threading.Lock Reading = new();

    /// <summary>The one listener, kept for as long as the program runs (#5474).</summary>
    private static readonly HeardShaderErrors Heard = new();

    /// <summary>What was wrong with each shader that did not compile, by its text.</summary>
    private static readonly Dictionary<string, ShaderError> Failed = new(StringComparer.Ordinal);

    /// <summary>What Godot tells its loggers of shaders while one is read.</summary>
    private sealed partial class HeardShaderErrors : Godot.Logger
    {
        /// <summary>Held while <see cref="_first"/> is read or written: Godot may tell of an error from a thread of its own.</summary>
        private readonly System.Threading.Lock _hearing = new();

        /// <summary>The first error of a shader heard; null while none was.</summary>
        public ShaderError? First
        {
            get
            {
                lock (_hearing)
                    return _first;
            }
        }

        /// <summary>What <see cref="First"/> gives.</summary>
        private ShaderError? _first;

        /// <summary>Forgets what it heard, before the next shader is read.</summary>
        public void Forget()
        {
            lock (_hearing)
                _first = null;
        }

        /// <inheritdoc/>
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            if (errorType != (int)ErrorType.Shader)
                return;
            lock (_hearing)
                _first ??= new ShaderError(line, string.Join(": ", new[] { code, rationale }.Where(part => !string.IsNullOrWhiteSpace(part))));
        }
    }
}
