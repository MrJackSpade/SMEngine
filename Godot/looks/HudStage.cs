using Engine.Content;
using Engine.Core;
using Engine.Ui;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// Where a look of the HUD is shown (#5311): the look, made as its style is chosen and gone as another is, its pens under the HUD
/// on a layer of their own, with the HUD and over it; and, where a pen of its reads it, the picture the HUD is drawn in
/// (<see cref="Drawn"/>), off screen at the display's own size, in place of being drawn on the display. The look is a look of
/// whichever room is in play (<see cref="GoTo"/>), whose looks have it step and draw as they do their own. A look that draws the
/// pages of words the game shows in the style of the HUD (<c>draw_page</c>) is shown with each on a stage of the page's own
/// (<see cref="ForPage"/>), which the session has draw each frame shown (<see cref="GameSession.DrawLooks"/>).
/// </summary>
public sealed partial class HudStage : Node2D
{
    /// <summary>The session the look is shown in.</summary>
    private readonly GameSession _session;

    /// <summary>What is drawn under the HUD is laid in; none for a page's stage.</summary>
    private readonly CanvasLayer? _under;

    /// <summary>What is drawn under the HUD and over the game's covers is laid in; none where no pen of the look draws there.</summary>
    private readonly CanvasLayer? _overCovers;

    /// <summary>The picture the HUD, or a page's words, is drawn in off screen; none where no pen of the look reads it.</summary>
    private readonly SubViewport? _drawn;

    /// <summary>The look shown.</summary>
    private readonly LiveLook _look;

    /// <summary>Whether a pen of the look reads the room beneath the HUD, so that what it draws under the HUD is drawn in the game's picture, over the room.</summary>
    private readonly bool _readsBeneath;

    /// <summary>The room in play whose looks the look is among now; none until it first goes to one, and for a page's stage.</summary>
    private Room? _room;

    /// <summary>The page as it was last said to be; none until it is, and where the stage is the HUD's.</summary>
    private HudPage? _page;

    /// <summary>The look whose data file is at <paramref name="file"/>, shown with <paramref name="hud"/>, as play stands in <paramref name="room"/>.</summary>
    /// <param name="hud">The HUD, whose layer says what lies under it.</param>
    /// <param name="room">The room in play, already set up with its looks.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    public HudStage(GameHud hud, Room room, string file) : this(room.Session, hud, room.Looks!.Seen, room.Scene, file)
    {
    }

    /// <summary>The stage of the HUD, or of a page of words, its look made and in no room's looks yet.</summary>
    /// <param name="session">The session the look is shown in.</param>
    /// <param name="hud">The HUD it is shown with; null for a page's.</param>
    /// <param name="seen">The room in play as looks see it; null for a page's.</param>
    /// <param name="place">What the look's chance is begun from: the room's file, by its path, or the page's name.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    private HudStage(GameSession session, GameHud? hud, SeenRoom? seen, string place, string file)
    {
        LookData data = session.Content.Data<LookData>(file);
        (Name, _session, Hud, _readsBeneath) = ("Stage", session, hud, data.Pens.Values.Any(pen => pen.ReadsBeneath == true));
        if (hud is not null)
        {
            _under = new CanvasLayer { Name = "Under", Layer = hud.Layer - 1 };
            AddChild(_under);
            if (data.Pens.Values.Any(pen => pen.Depth == HudDepths.OverCovers))
            {
                _overCovers = new CanvasLayer { Name = "OverCovers", Layer = hud.Layer - 1 };
                AddChild(_overCovers);
            }
        }

        if (data.Pens.Values.Any(pen => pen.ReadsHud == true))
        {
            _drawn = new SubViewport
            {
                Name = "Drawn", TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
                CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
            };
            AddChild(_drawn);
        }

        try
        {
            _look = LiveLook.OfHud(session, seen, place, file, data, this);
        }
        catch
        {
            Free();
            throw;
        }

        AddChild(_look);
    }

    /// <summary>
    /// The stage of a page of words named <paramref name="page"/>, whose words are laid in its picture (<see cref="Drawn"/>), for the
    /// look whose data file is at <paramref name="file"/> to draw; none where the look draws no pages, or reads no picture.
    /// </summary>
    /// <param name="session">The session the page is shown in.</param>
    /// <param name="page">The page's name, which the look's chance is begun from.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    public static HudStage? ForPage(GameSession session, string page, string file)
    {
        ArgumentNullException.ThrowIfNull(session);
        var stage = new HudStage(session, null, null, page, file);
        if (stage._drawn is not null && stage._look.Gives("draw_page") is not null)
            return stage;
        stage.Free();
        return null;
    }

    /// <summary>
    /// The stage of a look of the pause screen's map page (<see cref="LookOf.PauseMap"/>, #5932): in no room, drawn each frame the
    /// map is said to be shown (<see cref="ShowMap"/>), its code asked to <c>draw_map</c>.
    /// </summary>
    /// <param name="session">The game the pause screen is of.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    public static HudStage ForPauseMap(GameSession session, string file)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new HudStage(session, null, null, "pause_map", file);
    }

    /// <summary>The pause screen's map as it is shown now, for a look of it to draw over; none while it is not shown.</summary>
    internal SeenPauseMap? Map { get; private set; }

    /// <summary>The pause screen's map is shown as <paramref name="map"/> says from the next frame, or not at all.</summary>
    /// <param name="map">The map as it lies now; null while it is not shown.</param>
    public void ShowMap(SeenPauseMap? map) => Map = map;

    /// <summary>
    /// Whether the look whose data file is at <paramref name="file"/> draws the pages of words the game shows in the style of the
    /// HUD, which <see cref="ForPage"/> then gives a stage for: a pen of its reads the picture the words are laid in, and its
    /// code gives <c>draw_page</c>. Answered from its data and its file of code, with no stage or look made.
    /// </summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <exception cref="ContentException">Its data or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    public static bool DrawsPages(ContentLibrary content, string file)
    {
        ArgumentNullException.ThrowIfNull(content);
        LookData data = content.Data<LookData>(file);

        // The code is run whether or not a pen reads the picture, as making the look ran it.
        bool gives = LiveLook.CodeGives(content, file, data, "draw_page");
        return gives && data.Pens.Values.Any(pen => pen.ReadsHud == true);
    }

    /// <summary>The page is as <paramref name="page"/> says now, for the look to draw from the next frame.</summary>
    /// <param name="page">The page; until one is given, the look draws none.</param>
    public void Show(HudPage page) => _page = page;

    /// <summary>What the page shown is now; none where the stage is the HUD's.</summary>
    internal HudPage? Page => _page;

    /// <summary>A frame is about to be shown: the look draws the page, once it has been said what it shows, where it is seen.</summary>
    internal void DrawPage()
    {
        if ((_page is null && Map is null) || !IsVisibleInTree())
            return;
        _look.DrawLook(new LookFrame(new LookHost.Given(new LookPen.Inputs(default, default, default, default, -1, 1, Colors.White), default, default)));
        _look.SettleLook(shown: true);
    }

    /// <summary>The HUD it is shown with; none for a page's.</summary>
    internal GameHud? Hud { get; }

    /// <summary>What the HUD is laid in, where a pen of the look reads it; none where the HUD is drawn on the display.</summary>
    public Node? Drawn => _drawn;

    /// <summary>The picture the HUD is drawn in, for a pen that reads it.</summary>
    internal Texture2D Picture => (_drawn ?? throw new InvalidOperationException("No pen of the look reads the HUD's picture.")).GetTexture();

    /// <summary>What a pen of the depth named <paramref name="depth"/> is laid in; none for the look itself.</summary>
    /// <param name="depth">The depth's name, one of <see cref="HudDepths"/>.</param>
    internal Node? LaidIn(string depth) => depth switch { HudDepths.UnderHud => _under, HudDepths.OverCovers => _overCovers, HudDepths.OnHud => _drawn, _ => null };

    /// <summary>Shows what lies under the HUD with it or hides it with it: a hidden layer hides no layer within it.</summary>
    /// <param name="shown">Whether the HUD is shown.</param>
    public void ShowUnder(bool shown)
    {
        _under!.Visible = shown;
        if (_overCovers is not null)
            _overCovers.Visible = shown;
    }

    /// <summary>
    /// Has what lies under the HUD drawn in <paramref name="picture"/>, the HUD's own, or with none in the picture the HUD lies in:
    /// the game's, which the room is drawn in, and where what is at <see cref="HudDepths.UnderHud"/> is drawn in any case where a pen
    /// of the look reads the room beneath it.
    /// </summary>
    /// <param name="picture">The HUD's own picture; null where it has none.</param>
    public void DrawUnderIn(Viewport? picture)
    {
        // The engine refuses no picture at all, and would keep the one it had, which the HUD frees.
        Viewport inHud = picture ?? GetViewport(), drawnIn = _readsBeneath ? GetViewport() : inHud;
        if (_under!.CustomViewport != drawnIn)
            _under.CustomViewport = drawnIn;
        if (_overCovers is not null && _overCovers.CustomViewport != inHud)
            _overCovers.CustomViewport = inHud;
    }

    /// <summary>The look is a look of <paramref name="room"/>, the room in play, from now, and of the one before no more. Gives whether it was not already.</summary>
    /// <param name="room">The room, already set up with its looks.</param>
    public bool GoTo(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (_room == room)
            return false;
        _room?.LeaveLook(_look);
        _room = room;
        _look.GoTo(room);
        room.JoinLook(_look);
        return true;
    }

    /// <summary>A frame is about to be shown: the HUD's picture is drawn anew for it, and what is under the HUD laid as the HUD is. Gives all of the display, in the HUD's pixels.</summary>
    internal Rect2 Begin()
    {
        Viewport display = GetViewport();
        Transform2D toDisplay = GetGlobalTransformWithCanvas();
        if (_drawn is not null)
        {
            _drawn.Size = (Vector2I)display.GetTexture().GetSize();
            (_drawn.CanvasTransform, _drawn.GlobalCanvasTransform) = (toDisplay, display.GetFinalTransform());
            _drawn.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }

        if (_under is not null && _under.Transform != toDisplay)
            _under.Transform = toDisplay;
        if (_overCovers is not null && _overCovers.Transform != toDisplay)
            _overCovers.Transform = toDisplay;
        return toDisplay.AffineInverse() * new Rect2(Vector2.Zero, display.GetVisibleRect().Size);
    }

    /// <inheritdoc/>
    public override void _EnterTree()
    {
        if (Hud is null)
            _session.PagesShown.Add(this);
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        if (Hud is null)
            _session.PagesShown.Remove(this);
        _room?.LeaveLook(_look);
        _room = null;
    }
}
