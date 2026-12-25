using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Core;

/// <summary>
/// The screen a start after one that ended drawing a shader begins with (#4970): what is known of it
/// (<see cref="ShaderCrash"/>), for the player to picture and send, over CONTINUE, which tries the shaders again. The
/// facts are written to the log as well, with the whole of what the system says of the end. Continuing always goes on,
/// whatever the facts are, and takes them away first: only another crash brings the screen back (the owner's,
/// 2026-12-15). After a mod's shader a second button beside CONTINUE goes on with that mod switched off (#5733), as the
/// game's page of mods cannot be reached while the mod ends every start.
/// </summary>
public partial class ShaderCrashScreen : Control
{
    /// <summary>The names of the screen's words: what happened and what is asked, the facts, what stands for one not known, CONTINUE, and going on with the mod off.</summary>
    public const string AskWords = "shader_crash", FactsWords = "shader_crash_facts", UnknownWords = "shader_crash_unknown", ContinueWords = "shader_crash_continue",
        ModOffWords = "shader_crash_mod_off";

    /// <summary>The place in <see cref="ModOffWords"/> of the mod's name.</summary>
    private const string ModName = "mod";

    /// <summary>The place in the facts' words of why the system says the program ended.</summary>
    private const string Reason = "reason";

    /// <summary>How large the words are written: small enough that everything needed is in one picture of the screen.</summary>
    private const int FontSize = 8;

    /// <summary>The game's words, in the player's language; null for a screen not made by <see cref="Of"/>.</summary>
    private GameText? _words;

    /// <summary>What holds the facts shown; null for a screen not made by <see cref="Of"/>.</summary>
    private ShaderCrash? _crash;

    /// <summary>What the start goes on with once the player continues; null for a screen not made by <see cref="Of"/>.</summary>
    private Action? _continued;

    /// <summary>The mods installed, one of which may be switched off; null where the shader was no mod's.</summary>
    private InstalledMods? _mods;

    /// <summary>How strongly a button's ground is drawn: one the buttons would take, where there are two, more than the other.</summary>
    private const float Ground = 0.18f, MarkedGround = 0.45f;

    /// <summary>How far a stick is pushed to mark the button that way.</summary>
    private const float StickPush = 0.5f;

    /// <summary>The buttons, from the left, each by its words, whose place on the screen is also where a click or a touch takes it, its ground and what it does.</summary>
    private readonly List<(Label Words, ColorRect Ground, Action Take)> _buttons = [];

    /// <summary>Which of them Enter or a controller takes.</summary>
    private int _marked;

    /// <summary>The screen over what <paramref name="crash"/> holds, in <paramref name="words"/>, going on to <paramref name="continued"/> once it has taken itself away.</summary>
    /// <param name="words">The game's words, in the player's language, which hold the screen's own.</param>
    /// <param name="crash">What holds the facts the start that ended left, which continuing takes away.</param>
    /// <param name="continued">What the start goes on with.</param>
    /// <param name="mods">The mods installed, of which the shader's is offered to be switched off; null for a shader of the game's.</param>
    public static ShaderCrashScreen Of(GameText words, ShaderCrash crash, Action continued, InstalledMods? mods = null)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(crash);
        ArgumentNullException.ThrowIfNull(continued);
        return new ShaderCrashScreen { Name = "ShaderCrashScreen", _words = words, _crash = crash, _continued = continued, _mods = mods };
    }

    /// <summary>The words given; an error where the screen was given none.</summary>
    private GameText Words => _words ?? throw new InvalidOperationException("The screen was given no words.");

    /// <summary>What holds the facts; an error where the screen was given none.</summary>
    private ShaderCrash Crash => _crash ?? throw new InvalidOperationException("The screen was given no crash.");

    /// <inheritdoc/>
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        IReadOnlyDictionary<string, string> facts = Crash.Left() ?? ShaderCrash.Facts.ToDictionary(fact => fact, _ => "");
        string? ended = LastExit.ToldOrWhyNot();
        GD.PrintErr("The last start ended while it was drawing a shader before play:");
        foreach (string fact in ShaderCrash.Facts)
            GD.PrintErr($"  {fact}: {facts[fact]}");
        GD.PrintErr($"  ended: {ended ?? "the system does not say"}");

        string unknown = Words.Get(UnknownWords);
        string Known(string? fact) => string.IsNullOrWhiteSpace(fact) ? unknown : fact;
        (string, string)[] shown = [.. ShaderCrash.Facts.Select(fact => (fact, Known(facts[fact]))), (Reason, Known(ended?.Split('\n')[0]))];
        var lines = new Label
        {
            Name = "Words", Text = $"{Words.Get(AskWords)}\n\n{Words.Get(FactsWords, shown)}", AutowrapMode = TextServer.AutowrapMode.WordSmart, ClipText = true,
            VerticalAlignment = VerticalAlignment.Center, AnchorLeft = 0.04f, AnchorRight = 0.96f, AnchorTop = 0.02f, AnchorBottom = 0.87f,
        };
        lines.AddThemeFontSizeOverride("font_size", FontSize);
        lines.AddThemeConstantOverride("line_spacing", 0);
        AddChild(lines);

        if (_mods is { } mods && CrashedMod(mods) is { } mod)
        {
            AddButton("Continue", Words.Get(ContinueWords), 0.04f, 0.49f, Continue);
            AddButton("ModOff", Words.Get(ModOffWords, (ModName, mod.Manifest.Name)), 0.51f, 0.96f, () =>
            {
                mods.Switch(mod.Id, on: false);
                Continue();
            });
            Mark(0);
        }
        else
            AddButton("Continue", Words.Get(ContinueWords), 0.3f, 0.7f, Continue);
    }

    /// <summary>The mod whose shader was being drawn, where it can be switched off: installed, and on. Null where there is none.</summary>
    /// <param name="mods">The mods installed.</param>
    private InstalledMod? CrashedMod(InstalledMods mods) =>
        Crash.LeftFolder() is { } folder && mods.HolderOf(folder)?.Mod is { On: true, IsTemporary: false } mod ? mod : null;

    /// <summary>Adds a button at the foot of the screen.</summary>
    /// <param name="name">Its node's name.</param>
    /// <param name="words">What is written on it.</param>
    /// <param name="left">Its left edge, as a share of the screen's width.</param>
    /// <param name="right">Its right edge, as a share of the screen's width.</param>
    /// <param name="take">What it does.</param>
    private void AddButton(string name, string words, float left, float right, Action take)
    {
        const float top = 0.89f, bottom = 0.98f;
        var ground = new ColorRect { Name = name + "Ground", Color = new Color(1, 1, 1, Ground), AnchorLeft = left, AnchorRight = right, AnchorTop = top, AnchorBottom = bottom };
        var label = new Label
        {
            Name = name, Text = words, ClipText = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            AnchorLeft = left, AnchorRight = right, AnchorTop = top, AnchorBottom = bottom,
        };
        label.AddThemeFontSizeOverride("font_size", FontSize);
        AddChild(ground);
        AddChild(label);
        _buttons.Add((label, ground, take));
    }

    /// <summary>Marks the button Enter or a controller takes; with only one there is nothing to mark.</summary>
    /// <param name="button">Which, from the left.</param>
    private void Mark(int button)
    {
        if (_buttons.Count < 2)
            return;
        _marked = button;
        for (int at = 0; at < _buttons.Count; at++)
            _buttons[at].Ground.Color = new Color(1, 1, 1, at == _marked ? MarkedGround : Ground);
    }

    /// <summary>
    /// The marked button is taken by Enter or Space, or a controller's face buttons or Start, and any by a click or a touch on
    /// it: no other key, as one of them pictures the screen. Left and right mark one, by the arrows, the D-pad or the left stick.
    /// </summary>
    /// <param name="event">What the player did.</param>
    public override void _Input(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventKey { Pressed: true, Keycode: Key.Left } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadLeft }
                or InputEventJoypadMotion { Axis: JoyAxis.LeftX, AxisValue: <= -StickPush }:
                Mark(0);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Right } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadRight }
                or InputEventJoypadMotion { Axis: JoyAxis.LeftX, AxisValue: >= StickPush }:
                Mark(_buttons.Count - 1);
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter or Key.Space }
                or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A or JoyButton.B or JoyButton.X or JoyButton.Y or JoyButton.Start }:
                _buttons[_marked].Take();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click:
                TakeAt(click.Position);
                break;
            case InputEventScreenTouch { Pressed: true } touch:
                TakeAt(touch.Position);
                break;
        }
    }

    /// <summary>Takes the button at a place on the screen, if one is there.</summary>
    /// <param name="place">Where the player clicked or touched.</param>
    private void TakeAt(Vector2 place)
    {
        foreach ((Label words, _, Action take) in _buttons)
        {
            if (words.GetGlobalRect().HasPoint(place))
            {
                take();
                return;
            }
        }
    }

    /// <summary>Takes the facts and the screen away, and goes on.</summary>
    internal void Continue()
    {
        Action continued = _continued ?? throw new InvalidOperationException("The screen was given nothing to go on to.");
        Crash.Clear();
        GetParent().RemoveChild(this);
        QueueFree();
        continued();
    }
}
