using Engine.Content;

namespace Engine.Shared;

/// <summary>
/// The game's words: every message, menu label, narration line and credit, each under a name, in one language.
/// Nothing in the game writes its own words; it asks for them by name.
/// </summary>
/// <remarks><code>{ "rocket_tank": "ROCKET TANK", "save_prompt": "Would you like to save?" }</code></remarks>
public sealed class GameText
{
    /// <summary>Where the words are from, which an error names: their data file's path, or what whoever made them calls it.</summary>
    private readonly string _file;

    /// <summary>The words, by name.</summary>
    private readonly Dictionary<string, string> _texts;

    /// <summary>The words <paramref name="texts"/> gives, from <paramref name="file"/>.</summary>
    /// <param name="file">Where they are from, for what is said of a name that is not there.</param>
    /// <param name="texts">The words, by name.</param>
    /// <param name="layout">The words whose layouts these use; null for these themselves.</param>
    private GameText(string file, Dictionary<string, string> texts, GameText? layout)
    {
        _file = file;
        _texts = texts;
        Layout = layout ?? this;
    }

    /// <summary>
    /// The words the places of these words on the game's screens were laid out for (#4834): these words themselves, or
    /// those of another language whose layouts this one uses. Words laid in the middle of something stay in its middle,
    /// moved by half the difference of their widths and these words' (<see cref="Ui.PlacedWords"/>).
    /// </summary>
    public GameText Layout { get; }

    /// <summary>The names of the words.</summary>
    public IReadOnlyCollection<string> Names => _texts.Keys;

    /// <summary>These words, laid out on the game's screens as <paramref name="layout"/>'s are.</summary>
    /// <param name="layout">The words, of another language, the screens were laid out for.</param>
    public GameText LaidOutAs(GameText layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new GameText(_file, _texts, layout);
    }

    /// <summary>The words in a language's data file, read once.</summary>
    /// <param name="content">The library the file is read from.</param>
    /// <param name="path">The data file's path within the assets tree.</param>
    public static GameText Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Read(path, json =>
        {
            var reader = new Engine.Json.JsonReader(json);
            GameText words = Read(path, reader);
            reader.End();
            return words;
        });
    }

    /// <summary>The language whose words a mod's fall back on where another language lacks them (#5946).</summary>
    public const string FallbackLanguage = "english";

    /// <summary>
    /// The words of <paramref name="language"/>, read from its file in <paramref name="folder"/> as the mods laid over the
    /// tree have it, with the English of each name it lacks that a mod gives (#5946): a mod need not translate its words
    /// into every language. A language the game's own assets have is not given the English of the game's own words, as
    /// its lacking one is a fault of the game's translation; a language only a mod gives is given the English of every
    /// name it lacks.
    /// </summary>
    /// <param name="content">The library the files are read from, with whatever mods are laid over it.</param>
    /// <param name="folder">The folder of the game's words within the assets tree (<see cref="Core.GameDefinition.LanguagesFolder"/>).</param>
    /// <param name="language">The language, by the name of its file there.</param>
    /// <exception cref="ContentException">The language's file, or the English one, is in neither the tree nor a mod laid over it.</exception>
    public static GameText OfLanguage(ContentLibrary content, string folder, string language)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        string path = $"{folder}/{language}.json";
        GameText words = Read(content, path);
        if (language == FallbackLanguage)
            return words;
        string englishPath = $"{folder}/{FallbackLanguage}.json";
        GameText english = Read(content, englishPath);
        IReadOnlySet<string> gamesOwn = content.OwnNamesOf(path) is null ? new HashSet<string>() : content.OwnNamesOf(englishPath) ?? new HashSet<string>();
        var texts = new Dictionary<string, string>(words._texts, StringComparer.Ordinal);
        foreach ((string name, string text) in english._texts)
        {
            if (!gamesOwn.Contains(name))
                texts.TryAdd(name, text);
        }

        return new(path, texts, null);
    }

    /// <summary>
    /// The words <paramref name="words"/> gives by name: words from somewhere other than the assets, which
    /// <paramref name="source"/> names when a name is not there.
    /// </summary>
    /// <param name="source">What an error calls the place they are from; not blank.</param>
    /// <param name="words">The words, by name, which are copied.</param>
    public static GameText Of(string source, IReadOnlyDictionary<string, string> words)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(words);
        return new(source, new Dictionary<string, string>(words, StringComparer.Ordinal), null);
    }

    /// <summary>Reads the words of the object <paramref name="reader"/> is at, each under its name, from the file <paramref name="source"/>.</summary>
    /// <param name="source">The file's path within the assets tree.</param>
    /// <param name="reader">The reader, left after the object.</param>
    /// <exception cref="Engine.Json.JsonReadException">The object is not one of words by name, or gives a name twice.</exception>
    private static GameText Read(string source, Engine.Json.JsonReader reader)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        reader.BeginObject();
        while (reader.NextProperty(out string name))
        {
            if (!texts.TryAdd(name, reader.ReadString()))
                throw reader.Twice();
        }

        return new(source, texts, null);
    }

    /// <summary>Whether there are words under <paramref name="name"/>.</summary>
    /// <param name="name">The words' name, as their file writes it.</param>
    public bool Has(string name) => _texts.ContainsKey(name);

    /// <summary>The words named <paramref name="name"/>; null where there are none.</summary>
    /// <param name="name">The words' name, as their file writes it.</param>
    public string? Find(string name) => _texts.GetValueOrDefault(name);

    /// <summary>The words under <paramref name="name"/>.</summary>
    /// <param name="name">The words' name, as their file writes it.</param>
    /// <exception cref="ContentException">The file has no words under that name.</exception>
    public string Get(string name) =>
        _texts.TryGetValue(name, out string? text) ? text : throw new ContentException(_file, $"has no words named \"{name}\".");

    /// <summary>
    /// The words under <paramref name="name"/> with each of <paramref name="fills"/> written in place of its placeholder, the
    /// placeholder's name in braces (<c>"PRESS L1 {seconds}"</c>): a language puts each where its words have it.
    /// </summary>
    /// <param name="name">The words' name, as their file writes it.</param>
    /// <param name="fills">Each placeholder's name, without its braces, and what is written there.</param>
    /// <exception cref="ContentException">The file has no words under that name, or they have no place for one of the fills.</exception>
    public string Get(string name, params ReadOnlySpan<(string Placeholder, string Words)> fills)
    {
        string text = Get(name);
        foreach ((string placeholder, string words) in fills)
        {
            string mark = "{" + placeholder + "}";
            if (!text.Contains(mark, StringComparison.Ordinal))
                throw new ContentException(_file, $"has no {mark} in the words named \"{name}\".");
            text = text.Replace(mark, words, StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>
    /// The words under <paramref name="name"/> with every placeholder in them, a name in braces, written as
    /// <paramref name="fills"/> gives it: words laid on a screen that writes what it knows into whichever of its words have a
    /// place for it, as the choice of saved game writes the saved games' letters into its questions.
    /// </summary>
    /// <param name="name">The words' name, as their file writes it.</param>
    /// <param name="fills">What is written in each place, by the placeholder's name; one the words have no place for is passed over.</param>
    /// <exception cref="ContentException">The file has no words under that name, or they have a placeholder the fills do not give.</exception>
    public string Fill(string name, IReadOnlyDictionary<string, string> fills)
    {
        ArgumentNullException.ThrowIfNull(fills);
        string text = Get(name);
        var filled = new System.Text.StringBuilder();
        int at = 0;
        while (text.IndexOf('{', at) is var open and >= 0)
        {
            int close = text.IndexOf('}', open);
            if (close < 0)
                throw new ContentException(_file, $"opens a brace it does not close in the words named \"{name}\".");
            string placeholder = text[(open + 1)..close];
            if (!fills.TryGetValue(placeholder, out string? words))
                throw new ContentException(_file, $"has {{{placeholder}}} in the words named \"{name}\", which nothing is written in there.");
            filled.Append(text, at, open - at).Append(words);
            at = close + 1;
        }

        return filled.Append(text, at, text.Length - at).ToString();
    }
}
