using Engine.Content;
using Engine.Core;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// The mods' looks of one message shown on a band of the game's own (#5468), laid in the picture its words are drawn in and gone with
/// it: each may draw the band's words in their place (<c>draw_message_words</c>), the highest first, each having the next one down draw
/// where it asks, and the band's own under them all, as the looks of a room draw what play needs (<see cref="LookChain"/>). The band
/// has them draw as its words are to be drawn, not each frame shown: what was drawn stays. Made only where a mod gives such a look
/// (<see cref="In"/>).
/// </summary>
public sealed partial class MessageLooks : Node2D
{
    private readonly List<LiveLook> _looks = [];
    private readonly LookChain _chain;
    private readonly IDrawnByLook _words;
    private readonly Rect2 _view;
    private readonly Room _room;

    /// <summary>
    /// The looks of a message whose <paramref name="words"/> they may draw, over play in <paramref name="room"/>, in a picture that
    /// shows <paramref name="view"/> of the standard screen.
    /// </summary>
    /// <exception cref="ContentException">A look's data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code cannot be run.</exception>
    public MessageLooks(Room room, IDrawnByLook words, Rect2 view)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(words);
        (Name, _room, _words, _view) = ("Looks", room, words, view);
        try
        {
            foreach ((string file, LookData data) in room.Looks!.OfMessages ?? throw new InvalidOperationException("No mod gives a look of a message."))
            {
                LiveLook look = LiveLook.OfMessage(room, file, data, this);
                AddChild(look);
                _looks.Add(look);
            }
        }
        catch
        {
            Free();
            throw;
        }

        _chain = new LookChain("draw_" + words.LookName, _looks, null);
    }

    /// <summary>The message, as they see it.</summary>
    internal SeenMessage Message => (SeenMessage)_words.Seen;

    /// <summary>The room in play, where a mod gives a look of a message to be shown over it; none where none does, or no room is in play.</summary>
    public static Room? In(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.RoomInPlay is { Looks.OfMessages: not null } room ? room : null;
    }

    /// <summary>Whether a look has asked for the words to be drawn again since they last were (<see cref="AskToDraw"/>).</summary>
    private bool _asked;

    /// <summary>A look asks for the words to be drawn again, once the update of the message being played has had each of them step.</summary>
    internal void AskToDraw() => _asked = true;

    /// <summary>How far across the standard screen the looks said their drawing of a line reaches as the words were last drawn, by the line's place among the message's (<see cref="ReachOf"/>).</summary>
    private readonly Dictionary<int, double> _reached = [];

    /// <summary>A look's drawing of the message's line at <paramref name="line"/> reaches as far as <paramref name="right"/>; the furthest holds where two say.</summary>
    /// <exception cref="ArgumentException">The message has no such line.</exception>
    internal void Reaches(int line, double right)
    {
        int lines = Message.Typed.Count;
        if (line < 0 || line >= lines)
            throw new ArgumentException($"The message has no line {line + 1}: it has {lines}, the first of them 1.");
        _reached[line] = _reached.TryGetValue(line, out double already) ? Math.Max(already, right) : right;
    }

    /// <summary>How far across the standard screen a look said its drawing of the message's line at <paramref name="line"/> reaches, as the words were last drawn; none where none said.</summary>
    public double? ReachOf(int line) => _reached.TryGetValue(line, out double right) ? right : null;

    /// <summary>
    /// One update of the message has passed: each look shown steps, by the message's own updates, the look clock standing while play is
    /// held; and where one asks for it the words are drawn again. Gives whether they were.
    /// </summary>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    public bool Step()
    {
        foreach (LiveLook look in _looks)
        {
            if (look.IsShown)
                look.Step(_room.Terrain);
        }

        if (!_asked)
            return false;
        DrawWords();
        return true;
    }

    /// <summary>
    /// The words are to be drawn: each look shown draws, the words are drawn by the highest that gives their function, down to the
    /// band's own where they ask, and the rest are hidden.
    /// </summary>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    public void DrawWords()
    {
        _asked = false;
        _reached.Clear();
        var frame = new LookFrame(new LookHost.Given(
            new LookPen.Inputs(new Vector4(_view.Position.X, _view.Position.Y, _view.Size.X, _view.Size.Y), default, default, default, -1, 1, Colors.White), _view, _view));
        foreach (LiveLook look in _looks)
        {
            if (look.IsShown)
                look.DrawLook(frame);
        }

        _words.ShowOwn(_chain.Draws(_words));
        foreach (LiveLook look in _looks)
            look.SettleLook(look.IsShown);
    }
}
