using System.Collections.Immutable;

namespace Engine.Input;

/// <summary>
/// What the player is asking for in one update: the intents held, the intents newly pressed since the update before,
/// the devices' buttons that went down since then, the pointer (<see cref="Pointer"/>), the fingers on a touch screen
/// (<see cref="Touches"/>), and how far each intent asked for by a stick is pushed (<see cref="PushOf"/>). Made once per update by the control schemes (<see cref="ControlSchemes"/>), and the same for
/// everything that reads it.
/// </summary>
public sealed class GameInput
{
    /// <summary>The actions held during this update.</summary>
    private readonly ImmutableHashSet<GameAction> _held;

    /// <summary>The actions pressed since the update before.</summary>
    private readonly ImmutableHashSet<GameAction> _pressed;

    /// <summary>How far each action is pushed that a stick asks for: none but those held.</summary>
    private readonly ImmutableDictionary<GameAction, Push> _pushes;

    /// <summary>Whether anything at all is held, where a scheme said so outright (<see cref="HoldingAnything"/>); null for whether any action is held.</summary>
    private readonly bool? _anyHeld;

    /// <summary>Input with the given actions held and newly pressed, the devices' buttons that went down, and the pointer.</summary>
    /// <param name="held">The actions held.</param>
    /// <param name="pressed">The actions newly pressed.</param>
    /// <param name="buttonsPressed">The devices' buttons that went down, in the order they went down (<see cref="ButtonsPressed"/>); none when not given.</param>
    /// <param name="pointer">The pointer (<see cref="Pointer"/>); one never seen when not given.</param>
    /// <param name="touches">The fingers on a touch screen (<see cref="Touches"/>); none when not given.</param>
    /// <param name="pushes">How far each intent is pushed that a stick asks for (<see cref="PushOf"/>); none when not given.</param>
    /// <param name="devices">The controllers the player has (<see cref="Devices"/>); none when not given.</param>
    public GameInput(
        IEnumerable<GameAction> held, IEnumerable<GameAction> pressed, IEnumerable<string>? buttonsPressed = null, Pointer? pointer = null,
        IEnumerable<Touch>? touches = null, IEnumerable<KeyValuePair<GameAction, Push>>? pushes = null, DevicesUsed devices = default)
    {
        Devices = devices;
        _held = [.. held];
        _pressed = [.. pressed];
        ButtonsPressed = [.. buttonsPressed ?? []];
        Pointer = pointer ?? Pointer.None;
        Touches = [.. touches ?? []];
        _pushes = (pushes ?? []).ToImmutableDictionary();
    }

    /// <summary>
    /// Input with what the control schemes answered, the devices' buttons that went down, the pointer and the fingers.
    /// </summary>
    /// <param name="intents">What the schemes answered: the intents held and those newly pressed.</param>
    /// <param name="buttonsPressed">The devices' buttons that went down, in the order they went down (<see cref="ButtonsPressed"/>).</param>
    /// <param name="pointer">The pointer (<see cref="Pointer"/>).</param>
    /// <param name="touches">The fingers on a touch screen (<see cref="Touches"/>).</param>
    /// <param name="devices">The controllers the player has (<see cref="Devices"/>).</param>
    internal GameInput(SchemeIntents intents, IReadOnlyList<string> buttonsPressed, Pointer pointer, IReadOnlyList<Touch> touches, DevicesUsed devices)
        : this([.. intents.Held], [.. intents.Pressed], buttonsPressed, pointer, touches, intents.Pushes.ToImmutableDictionary(), devices)
    {
    }

    /// <summary>Input of exactly these parts, as the other ways to make one come to.</summary>
    /// <param name="held">The actions held.</param>
    /// <param name="pressed">The actions newly pressed.</param>
    /// <param name="buttonsPressed">The devices' buttons that went down, in the order they went down (<see cref="ButtonsPressed"/>).</param>
    /// <param name="pointer">The pointer (<see cref="Pointer"/>).</param>
    /// <param name="touches">The fingers on a touch screen (<see cref="Touches"/>).</param>
    /// <param name="pushes">How far each intent is pushed that a stick asks for (<see cref="PushOf"/>).</param>
    /// <param name="devices">The controllers the player has (<see cref="Devices"/>).</param>
    /// <param name="anyHeld">Whether anything at all is held, said outright (<see cref="HoldingAnything"/>); null for whether any action is held.</param>
    private GameInput(
        ImmutableHashSet<GameAction> held, ImmutableHashSet<GameAction> pressed,
        IReadOnlyList<string> buttonsPressed, Pointer pointer, IReadOnlyList<Touch> touches, ImmutableDictionary<GameAction, Push> pushes, DevicesUsed devices,
        bool? anyHeld) =>
        (_held, _pressed, ButtonsPressed, Pointer, Touches, _pushes, Devices, _anyHeld) = (held, pressed, buttonsPressed, pointer, touches, pushes, devices, anyHeld);

    /// <summary>
    /// The fingers on a touch screen in this update (#4814, #4846): each by its number, which it keeps while it stays down,
    /// and the pixel of the display it stands in, with each that touched since the update before and has let go, where it
    /// let go. Controls on the screen are held by them (<see cref="Ui.ScreenControl"/>).
    /// </summary>
    public IReadOnlyList<Touch> Touches { get; }

    /// <summary>
    /// How far and at what angle the player asks for <paramref name="action"/>, where a stick asks for it, as aiming any way round
    /// does; <see cref="Push.None"/> for one asked for by a button alone, or not held.
    /// </summary>
    /// <param name="action">What the player may be asking for: an intent of play or one of the menus' actions.</param>
    public Push PushOf(GameAction action) => _pushes.GetValueOrDefault(action);

    /// <summary>The pointer in this update: where it stands and what was asked of it since the update before.</summary>
    public Pointer Pointer { get; }

    /// <summary>
    /// The controllers the player has in this update (#5866): the one held and the one played on, none for the keys, the mouse
    /// or a touch screen. The session keeps the last update's (<see cref="Core.GameSession.Devices"/>).
    /// </summary>
    public DevicesUsed Devices { get; }

    /// <summary>This input as of a player with <paramref name="devices"/>: for a game played within another, which is told of the player's devices by the one it is shown in.</summary>
    /// <param name="devices">The controllers the player has.</param>
    public GameInput With(DevicesUsed devices) => new(_held, _pressed, ButtonsPressed, Pointer, Touches, _pushes, devices, _anyHeld);

    /// <summary>
    /// The devices' buttons that went down since the update before, in the order they went down, each as a binding
    /// writes it (<see cref="Core.Options.Bindings"/>): what a page that takes buttons as they come reads, whatever
    /// action they are bound to.
    /// </summary>
    public IReadOnlyList<string> ButtonsPressed { get; }

    /// <summary>Nothing held and nothing pressed.</summary>
    public static GameInput None { get; } = new([], []);

    /// <summary>Whether the action is held during this update.</summary>
    /// <param name="action">What the player may be asking for: an intent of play or one of the menus' actions.</param>
    public bool IsHeld(GameAction action) => _held.Contains(action);

    /// <summary>Every action held during this update.</summary>
    public IReadOnlySet<GameAction> Held => _held;

    /// <summary>Every action pressed since the update before.</summary>
    public IReadOnlySet<GameAction> Pressed => _pressed;

    /// <summary>
    /// Whether anything at all is held during this update: any action, or what the scheme that settled it said of the
    /// player's hands (<see cref="HoldingAnything"/>).
    /// </summary>
    public bool AnyHeld => _anyHeld ?? _held.Count > 0;

    /// <summary>
    /// This input with whether anything at all is held said outright (<see cref="AnyHeld"/>), as the player's own hands hold:
    /// for a scheme whose settling holds an action the player does not, or lets go of one they do, as a run turned about
    /// is held while nothing is. What asks whether anything is held, as a turn that goes on while it is, asks of the
    /// player's hands, as the cartridge asks of its controller.
    /// </summary>
    /// <param name="anyHeld">Whether the player holds anything.</param>
    public GameInput HoldingAnything(bool anyHeld) => new(_held, _pressed, ButtonsPressed, Pointer, Touches, _pushes, Devices, anyHeld);

    /// <summary>Whether anything at all was pressed since the update before.</summary>
    public bool AnyPressed => _pressed.Count > 0;

    /// <summary>Whether the action was pressed since the update before, even if it has been let go again.</summary>
    /// <param name="action">What the player may have asked for: an intent of play or one of the menus' actions.</param>
    public bool WasPressed(GameAction action) => _pressed.Contains(action);

    /// <summary>
    /// Whether <paramref name="action"/> was asked for since the update before: pressed, or, for a direction of the menus,
    /// a finger swiped that way on a touch screen (<see cref="Pointer.Swiped"/>).
    /// </summary>
    /// <param name="action">The action; only one of the menus' directions can be swiped for.</param>
    public bool WasAsked(GameAction action) => WasPressed(action) || Pointer.SwipedDirection == action;

    /// <summary>
    /// Whether the player asks to go back, in a menu or a message: cancel was pressed, or the pointer asked to go back
    /// (<see cref="Pointer.Back"/>), wherever it stands.
    /// </summary>
    public bool AsksBack => WasPressed(GameAction.Cancel) || Pointer.Back;

    /// <summary>This input with <paramref name="action"/> neither held nor pressed, as for something that must not see it.</summary>
    /// <param name="action">The action.</param>
    public GameInput Without(GameAction action) => new(_held.Remove(action), _pressed.Remove(action), ButtonsPressed, Pointer, Touches, _pushes.Remove(action), Devices, _anyHeld);

    /// <summary>This input with <paramref name="held"/> held as well, and <paramref name="pressed"/> pressed as well.</summary>
    /// <param name="held">The actions held as well.</param>
    /// <param name="pressed">The actions newly pressed as well.</param>
    public GameInput With(IEnumerable<GameAction> held, IEnumerable<GameAction> pressed) =>
        new(_held.Union(held), _pressed.Union(pressed), ButtonsPressed, Pointer, Touches, _pushes, Devices, _anyHeld);

    /// <summary>This input with <paramref name="held"/> held, pushed as <paramref name="push"/> says in place of any push it had: for a scheme that settles which way it is asked for.</summary>
    /// <param name="held">The action.</param>
    /// <param name="push">How far and at what angle it is asked for.</param>
    public GameInput With(GameAction held, Push push) =>
        new(_held.Add(held), _pressed, ButtonsPressed, Pointer, Touches, push == Push.None ? _pushes.Remove(held) : _pushes.SetItem(held, push), Devices, _anyHeld);

    /// <summary>This input with what another control scheme answered as well, as the touch controls' is beside the player's; an intent pushed in both is as it is pushed here.</summary>
    /// <param name="intents">What the other scheme answered.</param>
    public GameInput With(SchemeIntents intents)
    {
        ArgumentNullException.ThrowIfNull(intents);
        return new(
            _held.Union(intents.Held), _pressed.Union(intents.Pressed), ButtonsPressed, Pointer, Touches, _pushes.AddRange(intents.Pushes.Where(push => !_pushes.ContainsKey(push.Key))), Devices,
            _anyHeld is { } anyHeld ? anyHeld || intents.Held.Count > 0 : null);
    }
}
