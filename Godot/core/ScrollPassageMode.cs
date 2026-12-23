using Engine.Input;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Core;

/// <summary>
/// A passage between rooms by a scroll: the room the way out leads to is set up beside the one left, on the side the
/// way out lay on, and the view slides a screen's length from the one into the other, the blocks of the room left
/// kept in sight until they have slid away. A game has it by making it in
/// <see cref="GameDefinition.CreateRoomTransition"/>.
/// </summary>
/// <remarks>
/// The side is the edge of the view the way out lay nearest as it was entered. Only the blocks of the room left are
/// kept in sight, as it gives them up (<see cref="Room.ReleaseTerrain"/>); what else was in it is gone with it.
/// </remarks>
public partial class ScrollPassageMode : GameMode
{
    private readonly PlayingMode _playing;
    private readonly ExitRef _from;
    private readonly Vector2I _way;
    private readonly int _step;
    private Node2D? _leftScreen;
    private Vector2I _start, _cornerAtStart, _leftScreenAtStart;
    private int _length, _scrolled;

    /// <summary>
    /// The passage that follows the player entering <paramref name="exit"/> during <paramref name="playing"/>, the
    /// view sliding <paramref name="step"/> pixels an update.
    /// </summary>
    public ScrollPassageMode(PlayingMode playing, RoomExit exit, int step = 8)
    {
        ArgumentNullException.ThrowIfNull(playing);
        ArgumentNullException.ThrowIfNull(exit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        (_playing, _from, _step) = (playing, new ExitRef(playing.Room.Scene, exit.Name), step);
        _way = SideOf(exit.Area, playing.Room.Session.Camera.View);
    }

    /// <summary>The way the view slides: one pixel's worth across or down, toward the side the way out lay on.</summary>
    public Vector2I Way => _way;

    /// <summary>Play is kept through the passage: it goes on in the room arrived in.</summary>
    public override GameMode? Keeps => _playing;

    /// <summary>
    /// The edge of <paramref name="view"/> that <paramref name="area"/> lies nearest: which way its middle is furthest
    /// from the view's, counted against the view's width and height.
    /// </summary>
    public static Vector2I SideOf(PixelRect area, PixelRect view)
    {
        long across = (long)(2 * area.Left + area.Width - (2 * view.Left + view.Width)) * view.Height;
        long down = (long)(2 * area.Top + area.Height - (2 * view.Top + view.Height)) * view.Width;
        return Math.Abs(across) >= Math.Abs(down) ? new Vector2I(across < 0 ? -1 : 1, 0) : new Vector2I(0, down < 0 ? -1 : 1);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The exit leads nowhere in this world.</exception>
    public override GameMode Step(GameInput input)
    {
        Camera camera = Session.Camera;
        if (_leftScreen is null)
        {
            ExitRef to = Session.Layout.LeadsTo(_from)
                ?? throw new InvalidOperationException($"The exit {_from} leads nowhere in this world, and was entered all the same.");

            // The blocks of the room left stay where they were on the display, under a node of the passage's own.
            Vector2I cornerLeft = Session.Shown.CornerOf(camera);
            _leftScreen = new Node2D { Name = "LeftScreen", Position = new Vector2(-cornerLeft.X, -cornerLeft.Y) };
            AddChild(_leftScreen);
            _leftScreen.AddChild(_playing.Room.ReleaseTerrain());
            _leftScreenAtStart = -cornerLeft;

            // The room reached is set up with the view at rest in it; the scroll begins a screen short of that.
            _playing.ChangeRoom(to.Room, new RoomEntry(to.Exit, Session.Player.Velocity, Session.Player.Facing));
            _length = _way.X != 0 ? camera.Width : camera.Height;
            _start = new Vector2I(camera.Left, camera.Top) - (_way * _length);
            camera.MoveTo(_start.X, _start.Y);
            _playing.Room.ShowNow();
            _cornerAtStart = Session.Shown.CornerOf(camera);
            return this;
        }

        _scrolled = Math.Min(_length, _scrolled + _step);
        Vector2I view = _start + (_way * _scrolled);
        camera.MoveTo(view.X, view.Y);
        _playing.Room.ShowNow();
        Vector2I moved = Session.Shown.CornerOf(camera) - _cornerAtStart;
        _leftScreen.Position = _leftScreenAtStart - moved;
        if (_scrolled < _length)
            return this;
        RemoveChild(_leftScreen);
        _leftScreen.Free();
        return _playing;
    }
}
