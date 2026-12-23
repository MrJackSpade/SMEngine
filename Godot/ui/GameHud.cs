using Engine.Core;
using Engine.Input;
using Engine.World;
using Godot;

namespace Engine.Ui;

/// <summary>
/// What is shown over play: the player's energy, what they carry, where they are. The engine keeps a game's own one
/// on screen while its game is played and tells it when to show itself again; it changes nothing it shows.
/// </summary>
public abstract partial class GameHud : ScreenLayer
{
    /// <summary>Called once as play begins, before the first room is set up.</summary>
    /// <param name="session">The session being played.</param>
    public virtual void Present(GameSession session)
    {
    }

    /// <summary>Called as each room is set up and after each update of play, to show things as they now are.</summary>
    /// <param name="session">The session being played.</param>
    /// <param name="room">The room in play.</param>
    public abstract void Refresh(GameSession session, Room room);

    /// <summary>How many pixels at the display's top are the HUD's own, which the controls laid over play from a top corner stand under; none unless the game's says.</summary>
    public virtual int StripHeight => 0;

    /// <summary>What it shows, as a look of the HUD sees it (#5311), as it last showed itself; asked only by such a look.</summary>
    internal abstract Engine.Looks.HudFacts Facts { get; }

    /// <summary>
    /// The controls on the screen over play (#4627): places on the HUD the pointer presses, as it now shows them, each
    /// pressing its intents (<see cref="ScreenControl"/>).
    /// </summary>
    protected abstract IEnumerable<ScreenControl> Controls { get; }

    /// <summary>
    /// <paramref name="input"/> with what the controls laid over play on a touch screen answer, by the fingers on them
    /// (#4814): as it is for a game, or while there are none.
    /// </summary>
    /// <param name="input">What the player wants on this update, with what the pointer pressed added.</param>
    protected abstract GameInput WithTouchControls(GameInput input);

    /// <summary>
    /// Whether the controls on the screen are shown and held: over play the player plays, and not over a demo, which a
    /// recording plays (#4835).
    /// </summary>
    public bool ShowsControls { get; set; } = true;

    /// <summary>
    /// <paramref name="input"/> with what the controls shown on the screen ask for, which play is then played with: held and
    /// pressed by the pointer for the update it is pressed on one, each press of it a press of its own; and what the touch
    /// controls answer (<see cref="WithTouchControls"/>).
    /// </summary>
    /// <param name="input">What the player wants on this update; it is given back as it is while the controls are not shown.</param>
    public GameInput WithControlsHeld(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!ShowsControls)
            return input;
        if (input.Pointer is { Pressed: true, At: { } at })
        {
            List<GameAction> pressed = [.. Controls.Where(control => control.IsVisibleInTree()).SelectMany(control => control.PressedBy(Pointer.OnItem(control, at)))];
            if (pressed.Count > 0)
                input = input.With(pressed, pressed);
        }

        return WithTouchControls(input);
    }

    /// <summary>
    /// The picture the HUD is drawn in where it has one of its own: shown over the game's picture after the player's
    /// filter, which leaves it alone. None where the HUD is drawn in the game's picture and filtered with the room.
    /// </summary>
    private SubViewport? _ownPicture;

    /// <summary>The picture the HUD is drawn in, where it has one of its own (<see cref="DrawOwnPicture"/>); none where it is drawn in the game's.</summary>
    public Texture2D? OwnPicture => _ownPicture?.GetTexture();

    /// <summary>Called as the picture the HUD is drawn in is made, let go or fitted: its own, or none for the game's.</summary>
    /// <param name="own">The HUD's own picture; null once it is drawn in the game's.</param>
    protected virtual void OnOwnPictureChanged(SubViewport? own)
    {
    }

    /// <summary>Has the HUD drawn in a picture of its own, or in the game's picture.</summary>
    /// <param name="own">True to make it a picture and draw it there, false to draw it in the game's and let that picture go.</param>
    protected void DrawOwnPicture(bool own)
    {
        if (own == _ownPicture is not null)
            return;
        if (_ownPicture is { } drawn)
        {
            // Back in the game's picture, the one it is in: Godot refuses no picture at all, and kept the one freed
            // below, which left the HUD unseen.
            CustomViewport = GetViewport();
            OnOwnPictureChanged(null);
            drawn.QueueFree();
            _ownPicture = null;
            FollowAgain();
            return;
        }

        _ownPicture = new SubViewport
        {
            Name = "OwnPicture",
            TransparentBg = true,
            Disable3D = true,
            Size2DOverrideStretch = true,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        AddChild(_ownPicture);
        FitOwnPicture();
        CustomViewport = _ownPicture;
        FollowAgain();
    }

    /// <summary>
    /// Keeps the HUD's own picture the size of the game's and laid out as it is, the standard screen where the display
    /// places it.
    /// </summary>
    /// <remarks>Out of the tree, as its style is first shown, it has no picture yet, and is fitted as it is next processed.</remarks>
    /// <exception cref="InvalidOperationException">The HUD is not in a picture of the game's own.</exception>
    private void FitOwnPicture()
    {
        if (_ownPicture is not { } own || !IsInsideTree())
            return;
        var picture = GetViewport() as SubViewport
            ?? throw new InvalidOperationException("The HUD is drawn in a picture of its own only within the game's picture.");
        if (own.Size != picture.Size)
            own.Size = picture.Size;
        if (own.Size2DOverride != picture.Size2DOverride)
            own.Size2DOverride = picture.Size2DOverride;
        if (own.CanvasTransform != picture.CanvasTransform)
        {
            own.CanvasTransform = picture.CanvasTransform;
            FollowAgain();
        }

        OnOwnPictureChanged(own);
    }

    /// <summary>
    /// Has the HUD's layer take up its picture's layout again: a layer that follows its picture takes that up only as it is
    /// set to follow, not as the picture it is drawn in or that picture's layout changes.
    /// </summary>
    private void FollowAgain()
    {
        FollowViewportEnabled = false;
        FollowViewportEnabled = true;
    }

    /// <inheritdoc/>
    public override void _Process(double delta) => FitOwnPicture();
}
