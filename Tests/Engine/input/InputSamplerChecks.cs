using Engine.Input;
using Engine.Tests.Core;
using Godot;

namespace Engine.Tests.Input;

/// <summary>Checks that each update's sample says what is down and what is newly pressed.</summary>
public sealed class InputSamplerChecks
{
    /// <summary>The names of the stand-in scheme's inputs the checks press, which are those of its actions.</summary>
    private static readonly string Jump = GameAction.Jump.Name, Left = GameAction.Left.Name, Attack = GameAction.Attack.Name;

    /// <summary>An input held for two updates, let go for one and pressed again is newly pressed on the first and the fourth alone.</summary>
    [Check]
    public void AnInputIsNewlyPressedOnlyOnTheUpdateItGoesDown()
    {
        using var game = new StandInGame();
        ControlSchemes schemes = game.Session.Schemes;
        var sampler = new InputSampler(new ScriptedInputSource([GameAction.Jump], [GameAction.Jump], [], [GameAction.Jump]));

        InputSample first = sampler.Sample(schemes);
        Expect.True(first.Down.Contains(Jump));
        Expect.True(first.Pressed.Contains(Jump));

        InputSample second = sampler.Sample(schemes);
        Expect.True(second.Down.Contains(Jump));
        Expect.False(second.Pressed.Contains(Jump));

        InputSample third = sampler.Sample(schemes);
        Expect.False(third.Down.Contains(Jump));
        Expect.False(third.Pressed.Contains(Jump));
        Expect.True(sampler.Sample(schemes).Pressed.Contains(Jump));
    }

    /// <summary>
    /// A button let go and pressed again between two updates is newly pressed, whether it is still held or was only tapped, and
    /// once alone; an input that another of its buttons holds all the while is not (#5740).
    /// </summary>
    [Check]
    public void AButtonLetGoAndPressedAgainBetweenTwoUpdatesIsPressed()
    {
        using var game = new StandInGame();
        ControlSchemes schemes = game.Session.Schemes;
        game.Session.Options.Bindings[Jump] = [Engine.Core.Options.KeyBinding(Key.X), Engine.Core.Options.KeyBinding(Key.C)];
        var devices = new DeviceInputSource();
        try
        {
            devices.Watch(game.Session.Options);
            var sampler = new InputSampler(new MappedDevices(devices));
            void Press(Key key, bool pressed)
            {
                var @event = new InputEventKey { Keycode = key, Pressed = pressed };
                Godot.Input.ParseInputEvent(@event);
                Godot.Input.FlushBufferedEvents();
                devices._Input(@event);
            }

            Press(Key.X, pressed: true);
            Expect.True(sampler.Sample(schemes).Pressed.Contains(Jump), "the button goes down");
            Expect.False(sampler.Sample(schemes).Pressed.Contains(Jump), "held, it is not pressed again");

            Press(Key.X, pressed: false);
            Press(Key.X, pressed: true);
            InputSample again = sampler.Sample(schemes);
            Expect.True(again.Down.Contains(Jump) && again.Pressed.Contains(Jump), "let go and pressed again, it is pressed");
            Expect.False(sampler.Sample(schemes).Pressed.Contains(Jump), "and once alone");

            Press(Key.X, pressed: false);
            Press(Key.X, pressed: true);
            Press(Key.X, pressed: false);
            Expect.True(sampler.Sample(schemes).Pressed.Contains(Jump), "let go and tapped, it is pressed");
            Press(Key.X, pressed: true);
            Press(Key.X, pressed: false);
            Expect.True(sampler.Sample(schemes).Pressed.Contains(Jump), "a tap in the update after a tap is a press too");
            Expect.False(sampler.Sample(schemes).Down.Contains(Jump), "and then it is up");

            Press(Key.C, pressed: true);
            Press(Key.X, pressed: true);
            sampler.Sample(schemes);
            Press(Key.X, pressed: false);
            Press(Key.X, pressed: true);
            Expect.False(sampler.Sample(schemes).Pressed.Contains(Jump), "held by its other button all the while, the input was never let go");
            Press(Key.X, pressed: false);
            Press(Key.C, pressed: false);
        }
        finally
        {
            devices.Free();
        }
    }

    /// <summary>One input pressed while another is held is newly pressed and the other not, as inputs and as the intents the scheme makes of them.</summary>
    [Check]
    public void InputsAreReadIndependently()
    {
        using var game = new StandInGame();
        var sampler = new InputSampler(new ScriptedInputSource([GameAction.Left], [GameAction.Left, GameAction.Attack]));
        sampler.Sample(game.Session.Schemes);
        InputSample second = sampler.Sample(game.Session.Schemes);
        Expect.True(second.Down.Contains(Left));
        Expect.False(second.Pressed.Contains(Left));
        Expect.True(second.Pressed.Contains(Attack));

        GameInput wanted = game.Session.Schemes.IntentsOf(second);
        Expect.True(wanted.IsHeld(GameAction.Left) && !wanted.WasPressed(GameAction.Left), "an input held is its intent held");
        Expect.True(wanted.WasPressed(GameAction.Attack), "and one pressed, pressed");
        Expect.False(wanted.IsHeld(GameAction.Jump), "and one let go is not");
    }
}
