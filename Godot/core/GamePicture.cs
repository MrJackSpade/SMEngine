using Godot;

namespace Engine.Core;

/// <summary>
/// The picture the game is drawn into: everything of a session is drawn here, at the window's resolution, and the window
/// shows the picture (<see cref="Shown"/>) as it is or drawn through a filter (<see cref="Filter"/>). A game shown in a
/// window has its picture fitted to it (<see cref="Fit"/>); one that is not, as in the engine's checks, has a picture laid
/// out as the window's own canvas is, and nothing shows it.
/// </summary>
public partial class GamePicture : SubViewport
{
    /// <summary>What the window shows of the picture, made with it.</summary>
    private readonly PictureShown _shown;

    /// <summary>Whether it has been fitted to a window (<see cref="Fit"/>), and so is not laid out as the window's canvas is.</summary>
    private bool _fitted;

    /// <summary>A picture not yet fitted to a window.</summary>
    public GamePicture()
    {
        Name = "Picture";
        CanvasItemDefaultTextureFilter = DefaultCanvasItemTextureFilter.Nearest;
        Size2DOverrideStretch = true;
        _shown = new PictureShown(this) { Name = "Shown" };
    }

    /// <summary>What the window shows of the picture, put in the window's own canvas by whatever shows the game.</summary>
    public Node2D Shown => _shown;

    /// <summary>
    /// The filter the window shows the picture through, or none to show it as it is. A filter is only shown here, and
    /// set aside when another takes its place: whatever made it keeps it, to show again, and frees it.
    /// </summary>
    public PictureFilter? Filter
    {
        get => _shown.Filter;
        set => _shown.Filter = value;
    }

    /// <summary>
    /// A picture shown over this one as it is, after its filter, which does not touch it: of this one's size, drawn as
    /// this one is, and showing this one wherever it leaves clear; none for none. A HUD that a player's filter is to
    /// leave alone is drawn there (#5174).
    /// </summary>
    public Texture2D? Over
    {
        get => _shown.Over;
        set => _shown.Over = value;
    }

    /// <summary>
    /// Fits the picture to a window that shows <paramref name="size"/> of the game's pixels, each
    /// <paramref name="scale"/> of the window's across, the standard screen <paramref name="margin"/> from its top left.
    /// </summary>
    /// <param name="size">How much of the game is shown, in the game's pixels.</param>
    /// <param name="scale">How many of the window's pixels show each of the game's, across and down.</param>
    /// <param name="margin">Where the standard screen's top left lies in the picture, in the game's pixels.</param>
    public void Fit(Vector2I size, int scale, Vector2 margin)
    {
        _fitted = true;
        Size = size * scale;
        Size2DOverride = size;
        CanvasTransform = new Transform2D(0, margin);
        RenderTargetUpdateMode = UpdateMode.Always;
        _shown.Fit(size, scale);
    }

    /// <summary>
    /// What shows the picture goes with it. It was made with the picture and is not beneath it, so the engine does not
    /// free it with the picture: the picture does, as it is deleted. A filter it showed the picture through is its
    /// maker's and is let go first, not freed. In a window's canvas it is freed as the frame ends, as anything in the
    /// tree is; in none, here and now.
    /// </summary>
    /// <param name="what">What the engine tells the picture of.</param>
    public override void _Notification(int what)
    {
        if (what != NotificationPredelete || !IsInstanceValid(_shown))
            return;
        _shown.Filter = null;
        if (_shown.IsInsideTree())
            _shown.QueueFree();
        else
            _shown.Free();
    }

    /// <summary>Unfitted, the picture is laid out as the window's own canvas is.</summary>
    public override void _EnterTree()
    {
        if (_fitted)
            return;
        Window window = GetWindow();
        Size = window.Size;
        Size2DOverride = (Vector2I)window.GetVisibleRect().Size;
    }

    /// <summary>How many pixels across and down the picture <paramref name="item"/> is drawn in has: the game's picture, or a window.</summary>
    /// <param name="item">Something drawn, which must be in the tree.</param>
    public static Vector2I PixelsAround(CanvasItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.GetViewport() switch
        {
            SubViewport picture => picture.Size,
            Window window => window.Size,
            { } other => throw new InvalidOperationException($"{item.Name} is drawn in a {other.GetType().Name}, which is no picture of a known size."),
        };
    }

    /// <summary>
    /// What the window shows of the picture: drawn over the window's canvas from its top left to the size of the game's
    /// picture in its pixels, as it is, or through the filter set, which then draws it. The filter is its maker's: one
    /// freed by its maker leaves the picture, which lets it go at once and is drawn as it is until it is given another
    /// (#4724).
    /// </summary>
    private sealed partial class PictureShown : Node2D
    {
        /// <summary>The picture shown.</summary>
        private readonly GamePicture _picture;

        /// <summary>What is told as the filter leaves the tree (<see cref="LetFilterGo"/>): the one delegate, so that it can be taken off again.</summary>
        private readonly Action _filterLeaving;

        /// <summary>
        /// What draws the picture shown over, over the filter's. That picture is drawn on a clear background, so what it
        /// holds is premultiplied, light added with no cover among it, and it is laid on as such.
        /// </summary>
        private readonly Node2D _overShown = new()
        {
            Name = "Over",
            ZIndex = 1,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha },
        };

        /// <summary>The filter that draws the picture; null while it is drawn as it is.</summary>
        private PictureFilter? _filter;

        /// <summary>The picture shown over, past the filter; null for none.</summary>
        private Texture2D? _over;

        /// <summary>The picture's size, in the game's pixels, as it was last fitted.</summary>
        private Vector2I _size;

        /// <summary>How many of the window's pixels show each of the game's; 0 until it is fitted, and nothing is shown till then.</summary>
        private int _scale;

        /// <summary>What shows <paramref name="picture"/>, with nothing over it and through no filter.</summary>
        /// <param name="picture">The picture shown.</param>
        public PictureShown(GamePicture picture)
        {
            _picture = picture;
            _filterLeaving = LetFilterGo;
            _overShown.Draw += DrawOver;
            AddChild(_overShown);
        }

        /// <summary>The picture shown over this one as it is, past the filter; null for none.</summary>
        public Texture2D? Over
        {
            get => _over;
            set
            {
                if (ReferenceEquals(_over, value))
                    return;
                _over = value;
                _overShown.QueueRedraw();
            }
        }

        /// <summary>Draws the picture shown over, as large as the game's is.</summary>
        private void DrawOver()
        {
            if (_over is not null && _scale > 0)
                _overShown.DrawTextureRect(_over, new Rect2(Vector2.Zero, _size), tile: false);
        }

        /// <summary>
        /// Gives what the picture holds the keys and the controllers' buttons pressed in the window, which the window gives
        /// its own canvas alone: a line typed into in the game, as the page of mods asks for a search or a repository
        /// (#4859), takes them from here, and is put away by a controller's cancel as by Escape. The game's own controls
        /// read the window's input themselves (<see cref="Input.DeviceInputSource"/>).
        /// </summary>
        /// <param name="event">What the player did; only keys and controllers' buttons are passed on.</param>
        public override void _Input(InputEvent @event)
        {
            if (@event is InputEventKey or InputEventJoypadButton)
                _picture.PushInput(@event);
        }

        /// <summary>
        /// The filter the picture is drawn through, null for none: set, it is put beneath this and shown the picture at
        /// once, and the one before is taken out of the tree and not freed.
        /// </summary>
        public PictureFilter? Filter
        {
            get => _filter;
            set
            {
                if (ReferenceEquals(_filter, value))
                    return;
                if (_filter is { } old)
                {
                    old.TreeExiting -= _filterLeaving;
                    RemoveChild(old);
                }

                _filter = value;
                if (value is not null)
                {
                    AddChild(value);
                    value.TreeExiting += _filterLeaving;
                    if (_scale > 0)
                        value.Show(_picture.GetTexture(), _size, _scale);
                }

                QueueRedraw();
            }
        }

        /// <summary>Lets go of the filter as it leaves the picture by any way but its being replaced here: its maker freeing it.</summary>
        private void LetFilterGo()
        {
            _filter = null;
            QueueRedraw();
        }

        /// <summary>Shows the picture at a new size, through the filter where there is one.</summary>
        /// <param name="size">The picture's size, in the game's pixels.</param>
        /// <param name="scale">How many of the window's pixels show each of the game's.</param>
        public void Fit(Vector2I size, int scale)
        {
            (_size, _scale) = (size, scale);
            _filter?.Show(_picture.GetTexture(), size, scale);
            QueueRedraw();
            _overShown.QueueRedraw();
        }

        /// <summary>Draws the picture as it is; with a filter, which draws it itself, nothing.</summary>
        public override void _Draw()
        {
            if (_filter is null && _scale > 0)
                DrawTextureRect(_picture.GetTexture(), new Rect2(Vector2.Zero, _size), tile: false);
        }
    }
}
