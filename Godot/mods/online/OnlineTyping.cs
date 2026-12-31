using Engine.Core;
using Engine.Input;
using Godot;

namespace Engine.Mods;

/// <summary>
/// Words a mod's online code asks the player to type over whatever is shown (#5931), as a line of chat: the keys go to them, or
/// a touch screen's keyboard, which shows as it opens, and play and the menus are given no input while it is open. The words
/// are not drawn here: the code is told them as they change, and its looks draw them. Enter gives them to the code; Escape, a
/// controller's cancel or the pointer's back puts the typing away. What ended it is told as the next update is stepped.
/// </summary>
internal sealed class OnlineTyping
{
    /// <summary>Where the words are typed, unseen.</summary>
    private readonly LineEdit _entry;

    /// <summary>The words as they changed since the code was last told them; null where they did not.</summary>
    private string? _changed;

    /// <summary>The words entered; null while none were.</summary>
    private string? _entered;

    /// <summary>Whether a key put the typing away.</summary>
    private bool _cancelled;

    /// <summary>Typing, in <paramref name="holder"/>, beginning with <paramref name="typed"/>.</summary>
    /// <param name="holder">What the entry is laid in: the game's picture.</param>
    /// <param name="typed">The words there to begin with.</param>
    public OnlineTyping(Node holder, string typed)
    {
        _entry = new LineEdit
        {
            Name = "OnlineTyping", Text = typed, Modulate = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore,
            VirtualKeyboardEnabled = true, CaretColumn = typed.Length,
        };
        _entry.TextChanged += words => _changed = words;
        _entry.TextSubmitted += words => _entered ??= words;
        _entry.GuiInput += pressed =>
        {
            if (pressed is InputEventKey && pressed.IsActionPressed("ui_cancel"))
                _cancelled = true;
        };
        holder.AddChild(_entry);
        _entry.GrabFocus();
        _entry.Edit();
    }

    /// <summary>
    /// Takes the update <paramref name="input"/> is of: what changed of the typing since the last, for the code to be told; a
    /// controller's cancel or the pointer's back puts it away.
    /// </summary>
    /// <param name="input">The update's input, as the schemes read it.</param>
    /// <returns>The words as they changed, none where they did not; the words entered, none where they were not; and whether the typing was put away.</returns>
    public (string? Changed, string? Entered, bool Cancelled) Step(GameInput input)
    {
        if (input.Pointer.Back || (input.WasPressed(GameAction.Cancel) && !input.ButtonsPressed.Any(Options.IsKey)))
            _cancelled = true;
        (string? changed, string? entered, bool cancelled) = (_changed, _entered, _cancelled && _entered is null);
        _changed = null;
        return (changed, entered, cancelled);
    }

    /// <summary>Takes the entry away.</summary>
    public void Close() => _entry.QueueFree();
}
