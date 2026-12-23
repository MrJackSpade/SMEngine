using Engine.Core;
using Engine.Input;
using Godot;

namespace Engine.Ui;

/// <summary>
/// The screen the player moves and resizes the controls laid over play on (#5084): the
/// controls of the scheme chosen, whichever it is, as they stand over play (<see cref="TouchLayout"/>), the HUD's strip dark
/// above them, and in the middle BACK, with RESET TO DEFAULT beneath it, which puts them all back as their scheme lays them. A
/// finger put on a control chooses it and drags it. The one chosen is outlined, with a handle at its corner nearest the screen's
/// middle, and a finger that drags the handle makes it larger or smaller, the corner across from it staying. What is changed is
/// kept as the finger lets go. The lettering of its two buttons and the sound of a choice are the game's
/// (<see cref="Look"/>, <see cref="ChoiceSound"/>); the buttons' words are those the game's text names
/// <see cref="BackWords"/> and <see cref="ResetWords"/>.
/// </summary>
/// <remarks>The two buttons take a tap alone, so a control that stands under one can still be dragged out.</remarks>
/// <param name="over">The screen it was opened from, kept beneath it and handed back to.</param>
public abstract partial class TouchLayoutScreen(GameMode over) : GameMode
{
    /// <summary>The names of the words on its two buttons.</summary>
    public const string BackWords = "menu_back", ResetWords = "menu_reset_to_default";

    /// <summary>Above every screen it is laid over, and the black about the standard screen (<see cref="ScreenFrame"/>).</summary>
    private const int Depth = 60;

    /// <summary>How far from the handle's middle a finger still takes it, and how far off a control one still takes that.</summary>
    private const int HandleReach = 16, ControlReach = 8;

    /// <summary>The pixels between BACK and RESET TO DEFAULT beneath it.</summary>
    private const int ButtonsGap = 10;

    /// <summary>What the room shows in over play, so that the HUD's strip above it can be told from it.</summary>
    private static readonly Color Ground = new(0.12f, 0.14f, 0.2f);

    /// <summary>What a finger has hold of: the control, by its middle or by its handle, how far from that it was put down, and where the control stood.</summary>
    /// <param name="Finger">The finger, by the number it is told from others by while it is down.</param>
    /// <param name="Control">The control it moves or resizes.</param>
    /// <param name="Off">From the control's middle, or its handle's corner, to where the finger was put down, so that nothing jumps to the finger.</param>
    /// <param name="Anchor">For the handle, the corner that stays, and which way the handle's is from it; none for the control itself.</param>
    /// <param name="Before">Where the control stood and its size, by which it is told whether there is a change to keep.</param>
    private sealed record Grip(int Finger, TouchControl Control, Vector2 Off, (Vector2 Corner, Vector2 Toward)? Anchor, Rect2 Before);

    /// <summary>What everything of the screen is laid on, in the display's own pixels.</summary>
    private readonly CanvasLayer _screen = new() { Name = "Screen", Layer = Depth };

    /// <summary>What holds the controls being laid out.</summary>
    private readonly Node2D _controls = new() { Name = "Controls" };

    /// <summary>The outline about the control chosen, and the handle it is resized by.</summary>
    private readonly ResizeHandle _handle = new() { Name = "Handle" };

    /// <summary>The taps on BACK and on RESET TO DEFAULT, each waiting out its flash.</summary>
    private readonly TapTake _backTake = new(), _resetTake = new();

    /// <summary>The sound of a choice; null until the screen is shown.</summary>
    private string? _sound;

    /// <summary>The lettering the controls' words, and its own buttons', are in. Asked for as the screen is shown, and after.</summary>
    protected abstract TouchLook Look { get; }

    /// <summary>The sound a choice makes. Asked for as the screen is shown.</summary>
    protected abstract string ChoiceSound { get; }

    /// <summary>The controls as the player has them laid out, made anew when that is out of date; null until the screen is shown.</summary>
    private TouchLayout? _layout;

    /// <summary>The buttons BACK and RESET TO DEFAULT; null until the screen is shown.</summary>
    private TouchButton? _back, _reset;

    /// <summary>The control chosen, which the handle is at; null until the screen is shown.</summary>
    private TouchControl? _chosen;

    /// <summary>What a finger has hold of; null while none has.</summary>
    private Grip? _grip;

    /// <summary>The fingers down in the update before, so that one newly put down is told from one that slid there.</summary>
    private HashSet<int> _fingers = [];

    /// <inheritdoc/>
    public override GameMode Keeps => over;

    /// <inheritdoc/>
    protected override void Enter()
    {
        _sound = ChoiceSound;
        TouchLook look = Look;
        _back = Button("Back", BackWords);
        _reset = Button("Reset", ResetWords);
        AddChild(_screen);
        _screen.AddChild(new ScreenCover { Name = "Ground", Color = Ground });
        _screen.AddChild(new ScreenCover { Name = "StripBand", Color = Colors.Black, RowsOnly = true, Size = new Vector2(0, Strip) });
        _screen.AddChild(_controls);
        _screen.AddChild(_handle);
        _screen.AddChild(_back);
        _screen.AddChild(_reset);
        Lay();

        TouchButton Button(string name, string words) =>
            new(name, Session.Text.Get(words), TouchButton.LongSize(look, Session.Text.Get(words), 0), round: false, look) { Name = name };
    }

    /// <summary>How tall the HUD's strip is, of the play this is laid over.</summary>
    private int Strip
    {
        get
        {
            GameMode? under = over;
            while (under is not null and not PlayingMode)
                under = under.Keeps;
            return (under as PlayingMode)?.Hud is { } hud ? hud.StripHeight : throw new InvalidOperationException("The touch controls are moved over play, and there is none beneath.");
        }
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        // What is held is noted for the player, who plays none of these updates.
        if (Session.Player is { } player)
            player.NoteHeld(input);
        if (!(_layout ?? throw NotShown()).IsCurrent)
            Lay();
        if (Takes(_reset, _resetTake, input.Pointer))
        {
            LetGo();
            (_layout ?? throw NotShown()).Reset();
            Session.Sounds.Request(_sound ?? throw NotShown(), channel: "menu");
        }

        if (Takes(_back, _backTake, input.Pointer) || input.AsksBack || input.WasPressed(GameAction.Confirm))
        {
            LetGo();
            Session.Sounds.Request(_sound ?? throw NotShown(), channel: "menu");
            return over;
        }

        Drag([.. input.Touches.Select(touch => (touch.Finger, Pointer.OnItem(_controls, touch.At)))]);
        return this;
    }

    /// <summary>Whether <paramref name="button"/> is taken in this update: clicked, or tapped and its flash played out.</summary>
    /// <param name="button">BACK or RESET TO DEFAULT; null before the screen is shown, which is an error.</param>
    /// <param name="take">That button's own, which waits out the flash of a tap on it.</param>
    /// <param name="pointer">The update's pointer.</param>
    private bool Takes(TouchButton? button, TapTake take, Pointer pointer)
    {
        TouchButton shown = button ?? throw NotShown();
        return take.Taken(pointer.Pressed && pointer.IsOver(shown, new Rect2(Vector2.Zero, shown.Size)), pointer.Tapped, () => TapFlash.Over(_screen, shown.GetRect()));
    }

    /// <summary>Lays the controls out as they now stand, the one chosen before still chosen, or the first, BACK in the display's middle and RESET TO DEFAULT beneath it.</summary>
    private void Lay()
    {
        _grip = null;
        foreach (Node control in _controls.GetChildren())
        {
            _controls.RemoveChild(control);
            control.QueueFree();
        }

        StringName? chosen = _chosen?.Name;
        _layout = new TouchLayout(Session, Strip, Look);
        foreach (TouchControl control in _layout.Controls)
            _controls.AddChild(control);
        _chosen = _layout.Controls.FirstOrDefault(control => control.Name == chosen) ?? _layout.Controls.First();
        TouchButton back = _back ?? throw NotShown();
        back.Position = ((Session.Shown.Size - back.Size) / 2).Round();
        TouchButton reset = _reset ?? throw NotShown();
        reset.Position = new Vector2(Mathf.Round((Session.Shown.Size.X - reset.Size.X) / 2), back.Position.Y + back.Size.Y + ButtonsGap);
        ShowHandle();
    }

    /// <summary>Goes on with what a finger has hold of, or takes hold of what one newly put down is on.</summary>
    /// <param name="fingers">Every finger down now, by its number, and where it is in the controls' own pixels.</param>
    private void Drag(IReadOnlyList<(int Finger, Vector2 At)> fingers)
    {
        TouchLayout layout = _layout ?? throw NotShown();
        if (_grip is { } grip)
        {
            if (fingers.Where(finger => finger.Finger == grip.Finger).Select(finger => (Vector2?)finger.At).FirstOrDefault() is not { } at)
                LetGo();
            else if (grip.Anchor is { } anchor)
                layout.Resize(grip.Control, anchor.Corner, anchor.Toward, at - grip.Off);
            else
                layout.Move(grip.Control, at - grip.Off);
        }

        foreach ((int finger, Vector2 at) in fingers)
        {
            if (_grip is null && !_fingers.Contains(finger))
                _grip = Taken(finger, at);
        }

        _fingers = [.. fingers.Select(finger => finger.Finger)];
        ShowHandle();
    }

    /// <summary>
    /// What the finger <paramref name="finger"/> put down at <paramref name="at"/> takes hold of: the handle, where it is nearer
    /// that than the middle of the control it is of; or the nearest control, which is chosen; none where neither is in reach.
    /// </summary>
    /// <param name="finger">The finger's number, kept with what it takes.</param>
    /// <param name="at">In the controls' own pixels.</param>
    private Grip? Taken(int finger, Vector2 at)
    {
        TouchControl chosen = _chosen ?? throw NotShown();
        Vector2 toward = TowardMiddle(chosen);
        float fromHandle = at.DistanceTo(_handle.At);
        if (fromHandle <= HandleReach && fromHandle < at.DistanceTo(MiddleOf(chosen)))
        {
            Vector2 half = toward * chosen.Size / 2;
            return new Grip(finger, chosen, at - (MiddleOf(chosen) + half), (MiddleOf(chosen) - half, toward), chosen.GetRect());
        }

        if ((_layout ?? throw NotShown()).Controls.Where(control => Off(control) <= ControlReach).OrderBy(Off).ThenBy(control => at.DistanceTo(MiddleOf(control))).FirstOrDefault() is not { } taken)
            return null;
        _chosen = taken;
        return new Grip(finger, taken, at - MiddleOf(taken), null, taken.GetRect());

        // How far the finger is off a control: nought on it.
        float Off(TouchControl control) => at.DistanceTo(at.Clamp(control.Position, control.Position + control.Size));
    }

    /// <summary>Lets go of what a finger had hold of, and keeps it as it now stands where it was changed.</summary>
    private void LetGo()
    {
        if (_grip is { } grip && grip.Control.GetRect() != grip.Before)
            (_layout ?? throw NotShown()).Keep(grip.Control);
        _grip = null;
    }

    /// <summary>Where a control's middle is, in the pixels of what it is laid on.</summary>
    /// <param name="control">One of the controls laid out.</param>
    private static Vector2 MiddleOf(Control control) => control.Position + control.Size / 2;

    /// <summary>Which way the display's middle is from that of <paramref name="control"/>, each way -1 or 1: the way its handle is.</summary>
    /// <param name="control">The control; one whose handle is held keeps the way it had as that was taken.</param>
    private Vector2 TowardMiddle(Control control)
    {
        // While its handle is dragged it stays at the corner it was taken by.
        if (_grip is { Anchor: { } anchor } grip && grip.Control == control)
            return anchor.Toward;
        Vector2 way = Session.Shown.Size / 2 - MiddleOf(control);
        return new Vector2(way.X < 0 ? -1 : 1, way.Y < 0 ? -1 : 1);
    }

    /// <summary>Shows the handle at its corner of the control chosen, just off it, and whole on the display.</summary>
    private void ShowHandle()
    {
        TouchControl chosen = _chosen ?? throw NotShown();
        Vector2 corner = MiddleOf(chosen) + TowardMiddle(chosen) * (chosen.Size / 2 + ResizeHandle.Radius * Vector2.One);
        _handle.Show(chosen.GetRect(), corner.Clamp(ResizeHandle.Radius * Vector2.One, Session.Shown.Size - ResizeHandle.Radius * Vector2.One), held: _grip?.Anchor is not null);
    }

    /// <summary>The error of using the screen before it has been entered.</summary>
    private static InvalidOperationException NotShown() => new("The touch controls' layout has not been shown.");
}

/// <summary>The outline about the control chosen on <see cref="TouchLayoutScreen"/>, and the handle it is resized by.</summary>
public partial class ResizeHandle : Node2D
{
    /// <summary>How far the handle reaches from its middle.</summary>
    public const int Radius = 6;

    /// <summary>Where the outline is drawn: the place and size of the control chosen.</summary>
    private Rect2 _around;

    /// <summary>Whether a finger has hold of the handle, which is then drawn white.</summary>
    private bool _held;

    /// <summary>Where the handle's middle is.</summary>
    public Vector2 At { get; private set; }

    /// <summary>Shows the outline about <paramref name="around"/> and the handle at <paramref name="at"/>, brighter while <paramref name="held"/>.</summary>
    /// <param name="around">The place and size of the control chosen, in the display's pixels.</param>
    /// <param name="at">Where the handle's middle is.</param>
    /// <param name="held">Whether a finger has hold of the handle.</param>
    public void Show(Rect2 around, Vector2 at, bool held)
    {
        if ((_around, At, _held) == (around, at, held))
            return;
        (_around, At, _held) = (around, at, held);
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        DrawRect(new Rect2(_around.Position + new Vector2(0.5f, 0.5f), _around.Size - Vector2.One), TouchLook.Outline, filled: false);
        DrawCircle(At, Radius, _held ? Colors.White : TouchLook.Outline);
    }
}
