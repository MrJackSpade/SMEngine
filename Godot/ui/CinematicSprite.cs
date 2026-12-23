using Engine.Actors.Components;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// One thing shown in a cinematic: a picture at a place on the screen that plays a timeline, drifts if it is given a
/// speed, and is over when a timeline that does not loop has played out. Its cinematic steps it once an update and
/// acts on the cues it reports. Its picture can be shown with some of its colours changed, as any visual's can.
/// </summary>
/// <remarks>
/// It shows nothing until its first step. Each step of its timeline begins on one call and lasts that step's
/// updates; the cues of a step are reported by the call that begins it. A step with no picture hides it.
/// </remarks>
public partial class CinematicSprite : Node2D, IRecoloured
{
    /// <inheritdoc/>
    public void Recolour(string source, IReadOnlyList<ColourSwap> swaps) => _visual?.Recolour(source, swaps);

    /// <inheritdoc/>
    public bool ShowsPicturesIn(string place) => _visual?.ShowsPicturesIn(place) ?? false;

    /// <summary>The timeline it plays; null for one not made by <see cref="Of"/>.</summary>
    private FrameTimeline? _timeline;

    /// <summary>What shows its picture; null for one not made by <see cref="Of"/>.</summary>
    private ActorVisual? _visual;

    /// <summary>The place in its timeline of the step it is on, the first being 0; -1 before its first.</summary>
    private int _step = -1;

    /// <summary>The updates left of the step it is on, this one among them.</summary>
    private int _left;

    /// <summary>How many more updates it does nothing but drift (<see cref="Delay"/>).</summary>
    private int _wait;

    /// <summary>A sprite that will play <paramref name="timeline"/> at <paramref name="at"/>.</summary>
    /// <param name="content">The library its pictures are read from.</param>
    /// <param name="timeline">Its pictures, one to a step, and how many updates each step lasts.</param>
    /// <param name="at">Its place on the screen, in the game's pixels.</param>
    public static CinematicSprite Of(ContentLibrary content, FrameTimeline timeline, PixelPosition at)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(timeline);
        var sprite = new CinematicSprite { Name = "Sprite", Place = at, _timeline = timeline };
        sprite._visual = new ActorVisual { Name = "Visual" };
        sprite.AddChild(sprite._visual);
        sprite._visual.Bind(content);
        sprite.ShowPlace();
        return sprite;
    }

    /// <summary>
    /// Has it drawn from now on added to what lies beneath it, as a glow, its colours changed or not: asked before any
    /// change of its colours.
    /// </summary>
    public void DrawAdding() =>
        (_visual ?? throw new InvalidOperationException("The sprite has no picture to draw adding.")).Material =
            new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

    /// <summary>Has it drawn from now on with <paramref name="material"/>, in place of what it was drawn with.</summary>
    /// <param name="material">The way it is drawn.</param>
    public void DrawWith(Material material) =>
        (_visual ?? throw new InvalidOperationException("The sprite has no picture to draw.")).Material = material;

    /// <summary>The sides of the screen its picture is shown again beyond, repeated unless <see cref="TurnsOverBeyond"/>; none until it is told.</summary>
    public SidesBeyond ShownBeyond
    {
        get => _visual?.ShownBeyond ?? SidesBeyond.None;
        set => (_visual ?? throw new InvalidOperationException("The sprite has no picture to show beyond the screen.")).ShownBeyond = value;
    }

    /// <summary>Whether what it shows beyond the screen is turned over against its edge rather than repeated.</summary>
    public bool TurnsOverBeyond
    {
        get => _visual?.TurnsOverBeyond ?? false;
        set => (_visual ?? throw new InvalidOperationException("The sprite has no picture to show beyond the screen.")).TurnsOverBeyond = value;
    }

    /// <summary>Where it is on the screen.</summary>
    public PixelPosition Place { get; set; }

    /// <summary>How far it drifts each update.</summary>
    public PixelVelocity Velocity { get; set; }

    /// <summary>
    /// The width of the loop it drifts round, in pixels: it is shown as many pixels across as it is along the loop,
    /// the far half of the loop lying to the left of the screen. Zero for one that drifts in a line.
    /// </summary>
    public int LoopWidth { get; set; }

    /// <summary>Whether its timeline, one that does not loop, has played out.</summary>
    public bool IsOver { get; private set; }

    /// <summary>Makes it do nothing for its next <paramref name="updates"/> steps.</summary>
    /// <param name="updates">How many updates its timeline is held for; it drifts all the same.</param>
    public void Delay(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        _wait = updates;
    }

    /// <summary>Starts it on another timeline, from that timeline's first step.</summary>
    /// <param name="timeline">The timeline, whose first step begins on the next step it plays.</param>
    public void Play(FrameTimeline timeline)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        (_timeline, _step, _left, IsOver) = (timeline, -1, 0, false);
    }

    /// <summary>Tints its picture; white leaves it as it is.</summary>
    /// <param name="colour">How much of each of its picture's colours is drawn, and how much of it over what lies beneath.</param>
    public void Tint(Color colour) => Modulate = colour;

    /// <summary>Plays one update and returns the cues of the step it began, if it began one.</summary>
    public IReadOnlyList<string> Step()
    {
        FrameTimeline timeline = _timeline ?? throw new InvalidOperationException("The sprite has no timeline.");
        if (IsOver)
            return [];
        Place += Velocity.OverOneUpdate;
        ShowPlace();
        if (_wait > 0)
        {
            _wait--;
            return [];
        }

        if (_step >= 0 && --_left > 0)
            return [];
        int next = _step + 1;
        if (next >= timeline.Steps.Count)
        {
            if (timeline.LoopsTo is not int loop)
            {
                IsOver = true;
                _visual?.Show("");
                return [];
            }

            next = loop;
        }

        _step = next;
        TimelineStep step = timeline.Steps[next];
        _left = step.Updates;
        _visual?.Show(step);
        return step.Cues;
    }

    /// <summary>Puts the node where its place says, round its loop if it has one.</summary>
    public void ShowPlace()
    {
        int across = Place.X.Whole;
        if (LoopWidth > 0)
        {
            int along = ((across % LoopWidth) + LoopWidth) % LoopWidth;
            across = along < LoopWidth / 2 ? along : along - LoopWidth;
        }

        Position = new Vector2(across, Place.Y.Whole);
    }
}
