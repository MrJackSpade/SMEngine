using Engine.Core;
using Godot;

namespace Engine.Ui;

/// <summary>
/// Text shown one character at a time, with a sound for each: narration, captions, warnings, credits. It holds no
/// words of its own; it is given them. Given tags with them (<see cref="TaggedWords"/>), it does each as the typing
/// comes to it: <c>wait</c> holds the typing for as many updates as it is given, <c>pace</c> has each character from
/// there take as many updates as it is given, and any other is whoever has it typed's to do (<see cref="Marked"/>).
/// </summary>
public partial class TypedText : PixelText
{
    /// <summary>How many updates pass between one character and the next.</summary>
    [Export]
    public int UpdatesPerCharacter { get; set; } = 2;

    /// <summary>The sound asked for as each character that is not a space appears, by name; empty for none.</summary>
    [Export]
    public string Sound { get; set; } = "";

    /// <summary>How many letters appear for each sound: 1 sounds every letter, 2 every second one.</summary>
    [Export]
    public int LettersPerSound { get; set; } = 1;

    /// <summary>
    /// How many characters at the start are each followed by the next on the very next update, before the wait
    /// between characters begins to be kept.
    /// </summary>
    [Export]
    public int UndelayedCharacters { get; set; }

    /// <summary>The tag that holds the typing for a number of updates.</summary>
    public const string WaitTag = "wait";

    /// <summary>The tag that sets how many updates each character takes from there on.</summary>
    public const string PaceTag = "pace";

    /// <summary>What is given each tag the typing comes to that is not its own to do; null where there are none.</summary>
    public Action<TypingMark>? Marked { get; set; }

    /// <summary>The text being typed; empty until there is one.</summary>
    private string _text = "";

    /// <summary>The tags among the text, in its order; none for plain text.</summary>
    private IReadOnlyList<TypingMark> _marks = [];

    /// <summary>How many of the tags the typing has come to.</summary>
    private int _marksDone;

    /// <summary>How many characters that are no space have appeared, by which its sounds are counted.</summary>
    private int _letters;

    /// <summary>How many characters have been typed, each on an update of its own: the line feeds passed over are not counted.</summary>
    private int _typed;

    /// <summary>What <see cref="Shown"/> gives, the line feeds passed over counted.</summary>
    private int _shown;

    /// <summary>How many updates are left before the next character.</summary>
    private int _wait;

    /// <summary>How many characters are showing.</summary>
    public int Shown => _shown;

    /// <summary>Whether all of the text is showing.</summary>
    public bool IsDone => _shown >= _text.Length;

    /// <summary>Whether all of the text is showing and the wait after its last character has passed: the next update would have typed another.</summary>
    public bool IsOver => IsDone && _wait == 0 && _marksDone >= _marks.Count;

    /// <summary>Starts typing <paramref name="text"/> from its first character.</summary>
    /// <param name="text">The text, its lines parted by line feeds.</param>
    public void Type(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        _shown = 0;
        _wait = 0;
        _letters = 0;
        _typed = 0;
        _marks = [];
        _marksDone = 0;
        Text = text;
        VisibleCharacters = 0;
    }

    /// <summary>Starts typing <paramref name="text"/> from its first character, with the tags among it.</summary>
    /// <param name="text">The text shown, its lines parted by line feeds.</param>
    /// <param name="marks">The tags, each where it stands in the text, in order (<see cref="TaggedWords.Parse"/>).</param>
    public void Type(string text, IReadOnlyList<TypingMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        Type(text);
        _marks = marks;
    }

    /// <summary>Shows all of the text at once, with every tag left done but the waits, which there is nothing left to hold.</summary>
    public void ShowAll()
    {
        while (_marksDone < _marks.Count)
            Do(_marks[_marksDone++], waits: false);
        _shown = _text.Length;
        VisibleCharacters = _shown;
        _wait = 0;
    }

    /// <summary>Does one tag the typing has come to.</summary>
    /// <param name="mark">The tag.</param>
    /// <param name="waits">Whether a wait is kept.</param>
    /// <returns>Whether the typing is held by it.</returns>
    private bool Do(TypingMark mark, bool waits)
    {
        switch (mark.Tag)
        {
            case WaitTag:
                if (!waits)
                    return false;
                _wait = Math.Max(0, NumberOf(mark) - 1);
                return true;
            case PaceTag:
                UpdatesPerCharacter = NumberOf(mark);
                return false;
            default:
                (Marked ?? throw new FormatException($"The tag \"{mark.Tag}\" is none that typing does, and nothing else is given it."))(mark);
                return false;
        }
    }

    /// <summary>The whole number a tag is given.</summary>
    /// <param name="mark">The tag.</param>
    /// <exception cref="FormatException">It is given none, or one below nought.</exception>
    private static int NumberOf(TypingMark mark) =>
        int.TryParse(mark.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number)
            ? number
            : throw new FormatException($"The tag \"{mark.Tag}\" is given \"{mark.Value}\", which is no whole number of updates.");

    /// <summary>Plays one update: the next character appears when its wait is over, asking <paramref name="sounds"/> for its sound.</summary>
    /// <param name="sounds">What the session's sounds are asked of; null to type in silence.</param>
    public void Step(SoundRequests? sounds)
    {
        if (_wait > 0)
        {
            _wait--;
            return;
        }

        // The tags that stand before the next character are done first; a wait among them takes this update.
        while (_marksDone < _marks.Count && _marks[_marksDone].At <= _shown)
        {
            if (Do(_marks[_marksDone++], waits: true))
                return;
        }

        if (IsDone)
            return;
        char appeared = _text[_shown];
        _shown++;
        VisibleCharacters = _shown;
        _wait = _typed < UndelayedCharacters ? 0 : Math.Max(0, UpdatesPerCharacter - 1);
        _typed++;
        // Going on to the next line takes no time of its own.
        while (_shown < _text.Length && char.IsControl(_text[_shown]))
            _shown++;
        VisibleCharacters = _shown;
        if (char.IsWhiteSpace(appeared))
            return;
        _letters++;
        if (Sound.Length > 0 && _letters % Math.Max(1, LettersPerSound) == 0)
            sounds?.Request(Sound, channel: "text");
    }
}
