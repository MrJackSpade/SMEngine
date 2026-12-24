using Engine.Input;
using Engine.Ui;
using Engine.Values;
using Engine.World;
using Godot;

namespace Engine.Core;

/// <summary>
/// A conversation: what a character says, shown over play, which is kept beneath it and does not run. What is said is
/// the first part of the conversation's file whose condition holds as it opens (<see cref="ConversationPart"/>); where
/// none holds nothing is said, and play goes on. Each line is typed out in a box, with the one speaking pictured
/// beside it, as the game's style for conversations lays them out (<see cref="GameDefinition.ConversationFile"/>).
/// The confirm action shows a line being typed whole, and goes on from a line shown whole to the next. After the last,
/// the part's facts are recorded and control goes back to play.
/// </summary>
/// <remarks>
/// It is asked for of the session (<see cref="GameSession.RequestConversation"/>), as a trigger with one to start does
/// (<see cref="Trigger.Says"/>), and play gives it control once the update that asked for it has been played.
/// </remarks>
public partial class ConversationMode : GameMode
{
    /// <summary>The tag that pictures another speaker from where it stands in a line: <c>[portrait path]</c>, or with no path, none.</summary>
    public const string PortraitTag = "portrait";

    /// <summary>The play beneath, which control goes back to.</summary>
    private readonly PlayingMode _playing;

    /// <summary>The conversation's data file.</summary>
    private readonly string _file;

    /// <summary>What is said; null where no part's condition held.</summary>
    private ConversationPart? _part;

    /// <summary>Which of its lines is being said.</summary>
    private int _line = -1;

    /// <summary>The words, typed.</summary>
    private TypedText? _words;

    /// <summary>The picture of the one speaking.</summary>
    private TextureRect? _pictured;

    /// <summary>A conversation laid over <paramref name="playing"/>.</summary>
    /// <param name="playing">The play it is had in, kept as it is meanwhile.</param>
    /// <param name="file">The conversation's data file, by its path in the assets tree.</param>
    public ConversationMode(PlayingMode playing, string file)
    {
        ArgumentNullException.ThrowIfNull(playing);
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        (_playing, _file) = (playing, file);
    }

    /// <inheritdoc/>
    public override GameMode? Keeps => _playing;

    /// <summary>The name of the words being said; empty where nothing is.</summary>
    public string Line => _part is not null && _line >= 0 && _line < _part.Lines.Length ? _part.Lines[_line] : "";

    /// <summary>The picture of the one speaking, by its path; empty for none.</summary>
    public string Portrait { get; private set; } = "";

    /// <summary>Whether all of the line being said is showing.</summary>
    public bool LineIsShown => _words is { IsDone: true };

    /// <inheritdoc/>
    protected override void Enter()
    {
        string styleFile = Session.Definition.ConversationFile;
        if (styleFile.Length == 0)
            throw new InvalidOperationException($"The conversation \"{_file}\" was asked for, and the game names no style for conversations (GameDefinition.ConversationFile).");
        ConversationStyleData style = Session.Content.Data<ConversationStyleData>(styleFile);
        _part = ConversationPart.ChosenOf(Session.Content, _file, _playing.Room);
        if (_part is null)
            return;
        var layer = new ScreenLayer { Name = "Conversation", Layer = 6 };
        AddChild(layer);
        layer.AddChild(new ColorRect
        {
            Name = "Box", Position = new Vector2(style.BoxX, style.BoxY), Size = new Vector2(style.BoxWidth, style.BoxHeight), Color = Color.FromHtml(style.BoxColour),
        });
        _pictured = new TextureRect { Name = "Portrait", Position = new Vector2(style.PortraitX, style.PortraitY), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        layer.AddChild(_pictured);
        _words = new TypedText
        {
            Name = "Words", Font = style.Font.Length > 0 ? LetterFont.Read(Session.Content, style.Font) : null, Position = new Vector2(style.WordsX, style.WordsY),
            UpdatesPerCharacter = style.UpdatesPerLetter, Sound = style.LetterSound, LettersPerSound = style.LettersPerSound, Marked = Do,
        };
        layer.AddChild(_words);
        Picture(_part.Portrait);
        SayNext();
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        if (_part is null || _words is null)
            return _playing;
        _words.Step(Session.Sounds);
        if (!input.WasPressed(GameAction.Confirm))
            return this;
        if (!_words.IsDone)
        {
            _words.ShowAll();
            return this;
        }

        if (SayNext())
            return this;
        foreach (string fact in _part.Records)
            Session.Progress.Record(fact);
        return _playing;
    }

    /// <summary>Begins typing the next line, where there is one.</summary>
    /// <returns>Whether there was one.</returns>
    private bool SayNext()
    {
        ConversationPart part = _part ?? throw new InvalidOperationException("Nothing is being said.");
        if (_line + 1 >= part.Lines.Length)
            return false;
        _line++;
        (string text, IReadOnlyList<TypingMark> marks) = TaggedWords.Parse(Session.Text.Get(part.Lines[_line]));
        (_words ?? throw new InvalidOperationException("The conversation has no words to type in.")).Type(text, marks);
        return true;
    }

    /// <summary>Does a tag of the words that is the conversation's own.</summary>
    /// <param name="mark">The tag.</param>
    /// <exception cref="FormatException">It is none the conversation knows.</exception>
    private void Do(TypingMark mark)
    {
        if (mark.Tag != PortraitTag)
            throw new FormatException($"The line \"{Line}\" of \"{_file}\" has the tag \"{mark.Tag}\", which is none of {TypedText.WaitTag}, {TypedText.PaceTag}, {PortraitTag}.");
        Picture(mark.Value);
    }

    /// <summary>Pictures the one speaking.</summary>
    /// <param name="portrait">Their picture, by its path in the assets tree; empty for none.</param>
    private void Picture(string portrait)
    {
        Portrait = portrait;
        (_pictured ?? throw new InvalidOperationException("The conversation has nowhere to picture who speaks.")).Texture =
            portrait.Length > 0 ? Session.Content.LoadTexture(portrait) : null;
    }
}
