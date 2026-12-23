using Engine.Input;
using Godot;

namespace Engine.Tests.Input;

/// <summary>
/// A finger on a touch screen is the pointer's too (#4836, #4837, #4838, #4844): let go soon and hardly moved, a tap that
/// presses where it let go; as it moves, a swipe a step the way it moved most, an update at a time; held long, neither. A
/// swipe asks for the menus' direction that way.
/// </summary>
public sealed class GestureChecks
{
    /// <summary>A finger let go an update after it touched, three pixels away, is a press and a tap at where it let go, and no swipe.</summary>
    [Check]
    public void AShortTouchHardlyMovedIsATapWhereItLetGo()
    {
        var devices = new DeviceInputSource();
        try
        {
            Touch(devices, 0, new Vector2(100, 100), down: true);
            devices.TakePointer();
            Drag(devices, 0, new Vector2(103, 101));
            Touch(devices, 0, new Vector2(103, 101), down: false);
            Pointer pointer = devices.TakePointer();
            Expect.True(pointer.Pressed, "the tap presses");
            Expect.True(pointer.Tapped, "the press is a tap");
            Expect.Equal(new Vector2I(103, 101), pointer.At, "where it let go");
            Expect.Equal(Swipe.None, pointer.Swiped, "it is no swipe");
        }
        finally
        {
            devices.Free();
        }
    }

    /// <summary>A finger moved a step swipes the way it moved most, before it lets go and with no press then; one moved three steps at once swipes on the next three updates.</summary>
    [Check]
    public void AFingerSwipesAsItMovesAStepAnUpdateTheWayItMovedMost()
    {
        var devices = new DeviceInputSource();
        try
        {
            foreach ((Vector2 to, Swipe way) in new[] { (new Vector2(105, 80), Swipe.Up), (new Vector2(97, 120), Swipe.Down), (new Vector2(80, 104), Swipe.Left), (new Vector2(120, 96), Swipe.Right) })
            {
                Touch(devices, 0, new Vector2(100, 100), down: true);
                devices.TakePointer();
                Drag(devices, 0, to);
                Pointer moving = devices.TakePointer();
                Expect.Equal(way, moving.Swiped, $"dragged to {to}, before letting go");
                Expect.False(moving.Pressed, "a swipe presses nothing");
                Touch(devices, 0, to, down: false);
                Expect.False(devices.TakePointer().Pressed, "let go after a swipe, it is no tap");
            }

            // Moved three steps at once, it swipes on three updates, and on no more.
            Touch(devices, 0, new Vector2(100, 100), down: true);
            devices.TakePointer();
            Drag(devices, 0, new Vector2(100, 150));
            Expect.Equal("Down,Down,Down,None", string.Join(",", Enumerable.Range(0, 4).Select(_ => devices.TakePointer().Swiped)));
            Touch(devices, 0, new Vector2(100, 150), down: false);
        }
        finally
        {
            devices.Free();
        }
    }

    /// <summary>A finger let go where it touched after sixty updates neither presses nor swipes.</summary>
    [Check]
    public void AFingerHeldLongIsNeitherATapNorASwipe()
    {
        var devices = new DeviceInputSource();
        try
        {
            Touch(devices, 0, new Vector2(100, 100), down: true);
            for (int update = 0; update < 60; update++)
                devices.TakePointer();
            Touch(devices, 0, new Vector2(100, 100), down: false);
            Pointer pointer = devices.TakePointer();
            Expect.False(pointer.Pressed, "a long press presses nothing as it lets go");
            Expect.Equal(Swipe.None, pointer.Swiped, "nor swipes");
        }
        finally
        {
            devices.Free();
        }
    }

    /// <summary>A swipe up asks the menus for up and for no other way, as a press of the direction does.</summary>
    [Check]
    public void ASwipeAsksForTheMenusDirectionThatWay()
    {
        var swiped = new GameInput([], [], pointer: Pointer.None with { Swiped = Swipe.Up });
        Expect.True(swiped.WasAsked(GameAction.MenuUp), "swiped up asks for up");
        Expect.False(swiped.WasAsked(GameAction.MenuDown), "and not down");
        Expect.True(new GameInput([GameAction.MenuLeft], [GameAction.MenuLeft]).WasAsked(GameAction.MenuLeft), "a press asks as ever");
    }

    /// <summary>Has a finger touch the screen or let go of it.</summary>
    /// <param name="devices">What is told of it, as Godot would.</param>
    /// <param name="finger">Which finger, from 0.</param>
    /// <param name="at">Where, in the screen's pixels.</param>
    /// <param name="down">Whether it touches; false lets go.</param>
    private static void Touch(DeviceInputSource devices, int finger, Vector2 at, bool down) =>
        devices._Input(new InputEventScreenTouch { Index = finger, Position = at, Pressed = down });

    /// <summary>Has a finger on the screen move.</summary>
    /// <param name="devices">What is told of it, as Godot would.</param>
    /// <param name="finger">Which finger, from 0.</param>
    /// <param name="at">Where it is now, in the screen's pixels.</param>
    private static void Drag(DeviceInputSource devices, int finger, Vector2 at) =>
        devices._Input(new InputEventScreenDrag { Index = finger, Position = at });
}
