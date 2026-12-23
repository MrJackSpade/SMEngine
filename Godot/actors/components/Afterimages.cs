using Engine.Shared;
using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// The afterimages something fast leaves behind it: a set of visuals of its own pictures, each left where its owner
/// stood and lasting a time. The owner says where it stands each update it leaves them (<see cref="LeaveAt"/>) and
/// steps them once an update (<see cref="Step"/>). They are only looked at.
/// </summary>
public sealed class Afterimages
{
    private readonly ActorVisual[] _images;
    private readonly PixelPosition[] _places;
    private readonly int[] _lives;
    private int _wait;

    /// <summary>Afterimages shown by <paramref name="images"/>, one for each place in the trail; they are children of their owner.</summary>
    public Afterimages(IEnumerable<ActorVisual> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        _images = [.. images];
        _places = new PixelPosition[_images.Length];
        _lives = new int[_images.Length];
    }

    /// <summary>The visuals that show them.</summary>
    public IReadOnlyList<ActorVisual> Images => _images;

    /// <summary>How many updates one lasts.</summary>
    public required int LastsUpdates { get; init; }

    /// <summary>One is left on every so many of the updates its owner leaves them on.</summary>
    public required int Spacing { get; init; }

    /// <summary>
    /// Whether they show by turns, as a flicker of them: the first of the trail on odd turns, the next on even ones,
    /// and so on. All show on every update when not.
    /// </summary>
    public bool TakeTurns { get; init; }

    /// <summary>Whether each grows fainter over the time it lasts.</summary>
    public bool Fade { get; init; }

    /// <summary>How many are there now.</summary>
    public int Count => _lives.Count(life => life > 0);

    /// <summary>Takes every one of them away, and has the next left at once. They are hidden on their next step.</summary>
    public void Clear()
    {
        Array.Clear(_lives);
        _wait = 0;
    }

    /// <summary>
    /// One update of leaving them at <paramref name="at"/>: once every <see cref="Spacing"/> such updates one is left
    /// there, in the first place of the trail whose own is gone. With none gone, none is left.
    /// </summary>
    public void LeaveAt(PixelPosition at)
    {
        if (_wait > 0)
        {
            _wait--;
            return;
        }

        _wait = Spacing - 1;
        int place = Array.IndexOf(_lives, 0);
        if (place < 0)
            return;
        (_places[place], _lives[place]) = (at, LastsUpdates);
    }

    /// <summary>
    /// One update of them: each counts down its time, and while it lasts lies where it was left, as its owner now
    /// stands at <paramref name="owner"/>, and shows <paramref name="shown"/> where that is given.
    /// </summary>
    /// <param name="owner">Where their owner stands.</param>
    /// <param name="turn">The count they take turns by (<see cref="TakeTurns"/>).</param>
    /// <param name="shown">The step of a timeline they all show; null to leave their pictures as they are.</param>
    public void Step(PixelPosition owner, long turn, TimelineStep? shown)
    {
        bool odd = turn % 2 == 1;
        for (int place = 0; place < _images.Length; place++)
        {
            ActorVisual image = _images[place];
            if (_lives[place] == 0)
            {
                image.SetShown(false);
                continue;
            }

            _lives[place]--;
            image.SetShown(!TakeTurns || odd == (place % 2 == 0));
            image.Position = new Vector2(_places[place].X.Whole - owner.X.Whole, _places[place].Y.Whole - owner.Y.Whole);
            if (Fade)
                image.ShowSolid((float)(_lives[place] + 1) / LastsUpdates);
            if (shown is not null)
                image.Show(shown);
        }
    }
}
