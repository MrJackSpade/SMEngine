using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// A message in a box across the middle of the screen, seen through a window of so many lines about its middle line: the
/// words the game writes for it (<see cref="WrittenMessage"/>), or the box its assets draw for it, with its words
/// written over it.
/// </summary>
public partial class BoxedMessage : ShownMessage
{
    /// <summary>The message shown, by name.</summary>
    private readonly string _message;

    /// <summary>How the game's messages are shown, which lays out the assets' box.</summary>
    private readonly MessageBoxStyle _style;

    /// <summary>The library the box and the letterings are read from.</summary>
    private readonly ContentLibrary _content;

    /// <summary>The game's words, in the player's language.</summary>
    private readonly GameText _text;

    /// <summary>Whether the game wrote the message, so that no answer of it is marked.</summary>
    private readonly bool _isWritten;

    /// <summary>The box with its words, as it is laid now, moved in the window as that opens.</summary>
    private Control _laid;

    /// <summary>For a question, whether yes is the answer marked.</summary>
    private bool _yes = true;

    /// <summary>The message named <paramref name="message"/> in <paramref name="style"/>: <paramref name="written"/>,
    /// or the assets' box for none or where the style gives the message one, its yes chosen where it <paramref name="asks"/>.</summary>
    /// <param name="message">The message's name.</param>
    /// <param name="asks">Whether it asks yes or no.</param>
    /// <param name="written">What the game writes for it; null for the box the assets draw.</param>
    /// <param name="style">How the game's messages are shown.</param>
    /// <param name="content">The library the box and the letterings are read from.</param>
    /// <param name="text">The game's words, in the player's language.</param>
    public BoxedMessage(string message, bool asks, WrittenMessage? written, MessageBoxStyle style, ContentLibrary content, GameText text)
    {
        ArgumentNullException.ThrowIfNull(style);
        (Name, ClipContents, MouseFilter) = ("Window", true, MouseFilterEnum.Ignore);
        bool isWritten = written is not null && !style.Notices.ContainsKey(asks ? message + "_yes" : message);
        (_message, _style, _content, _text, _isWritten) = (message, style, content, text, isWritten);
        _laid = isWritten ? style.Lettering.Lay(written!, content) : style.Notice(message, asks ? true : null, content, text);
        AddChild(_laid);
    }

    /// <summary>What a picture of a message shows: the picture, its size its own.</summary>
    /// <param name="picture">The picture, a pixel of it drawn as one of the game's.</param>
    public static Control PictureOf(Texture2D picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return new TextureRect
        {
            Name = "Picture", Texture = picture, Size = picture.GetSize(), MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Nearest,
        };
    }

    /// <summary>The box is laid again, with the other answer marked; what the game wrote marks none.</summary>
    /// <param name="yes">Whether yes is marked, not no.</param>
    public override void Choose(bool yes)
    {
        if (_isWritten || yes == _yes)
            return;
        _yes = yes;
        Vector2 at = _laid.Position;
        _laid.QueueFree();
        _laid = _style.Notice(_message, yes, _content, _text);
        _laid.Position = at;
        AddChild(_laid);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The box shows no such question, or its notice has not two answers.</exception>
    public override Rect2? AnswerArea(bool yes) =>
        _style.AnswerArea(_message, _laid, yes) is { } words ? new Rect2(_laid.Position + words.Position, words.Size) : null;

    /// <summary>
    /// Opens the window to <paramref name="radius"/> lines above the line <paramref name="centreY"/> pixels down the
    /// screen and below it, where the middle of what is shown lies: none of it while that is nothing. Opened to
    /// <paramref name="fullRadius"/> it shows all of what is shown, whatever its height: something taller than the
    /// full window is shown in the same steps, each as much bigger as it is taller.
    /// </summary>
    /// <param name="centreY">How far down the standard screen the window's middle line is, in pixels.</param>
    /// <param name="radius">How far open the window is, from nothing to <paramref name="fullRadius"/>.</param>
    /// <param name="fullRadius">How far open it is fully open, more than nothing.</param>
    /// <exception cref="InvalidOperationException">What is shown does not fit on the screen about its line.</exception>
    public override void Open(int centreY, int radius, int fullRadius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fullRadius);
        int width = (int)_laid.Size.X, height = (int)_laid.Size.Y;
        int top = centreY - height / 2;
        if (top < 0 || top + height > Core.GameSession.StandardScreen.Y)
            throw new InvalidOperationException($"A message {height} pixels tall does not fit on the screen about the line {centreY} pixels down it.");
        int half = Math.Max((height + 1) / 2, fullRadius);
        int open = (radius * half + fullRadius - 1) / fullRadius;
        int first = Math.Max(top, centreY - open), end = Math.Min(top + height, centreY + open);
        Visible = end > first;
        if (end <= first)
            return;
        Position = new Vector2(0, first);
        Size = new Vector2(Core.GameSession.StandardScreen.X, end - first);
        _laid.Position = new Vector2((Core.GameSession.StandardScreen.X - width) / 2, top - first);
    }
}
