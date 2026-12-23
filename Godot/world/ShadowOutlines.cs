using Godot;

namespace Engine.World;

/// <summary>
/// The outlines one thing casts shadows from, kept as numbers for the light's fields (<see cref="LightFields"/>, #4737), which
/// make their lights' shadows themselves from the outlines Godot is given: each occluder's corners in the thing's own pixels,
/// which side of it casts and the occluder mask it casts for, every length of them kept by where it lies (cells of
/// <see cref="Cell"/> pixels) so that a light weighs those within its reach alone, however large the room; with where
/// the thing stands on the canvas and whether it is shown. The thing that makes the occluders tells it what they are as
/// it makes them (<see cref="TerrainShadows"/>, <see cref="Actors.Components.BlocksLight"/>): no occluder is asked
/// anything while the game plays. Where the thing stands is read (<see cref="At"/>), and told to no one: a light's
/// row is kept by where each thing within its reach stood (<see cref="FieldLight"/>). Presentation alone: nothing of play
/// reads it.
/// </summary>
/// <param name="of">The thing whose occluders these are: where it stands and whether it is shown are theirs.</param>
internal sealed class ShadowOutlines(Node2D of)
{
    /// <summary>One occluder's outline, as its polygon holds it, and the occluder mask it casts for.</summary>
    /// <param name="Corners">Its corners in turn, in the thing's own pixels.</param>
    /// <param name="Closed">Whether its last corner is joined to its first.</param>
    /// <param name="Cull">Which side of it casts nothing.</param>
    /// <param name="Mask">The occluder mask: a light whose shadow mask shares a bit of it is stopped by it.</param>
    internal readonly record struct Line(Vector2[] Corners, bool Closed, OccluderPolygon2D.CullModeEnum Cull, int Mask);

    /// <summary>One length of an outline, from a corner to the next: what a shadow is cast from.</summary>
    /// <param name="From">The corner it begins at, in the thing's own pixels.</param>
    /// <param name="To">The next corner round, which with the first says which side of it is which.</param>
    /// <param name="Cull">Which side of it casts nothing.</param>
    /// <param name="Mask">The occluder mask of the outline it is of.</param>
    internal readonly record struct Length(Vector2 From, Vector2 To, OccluderPolygon2D.CullModeEnum Cull, int Mask);

    /// <summary>How wide a cell its lengths are kept by is, in the thing's pixels.</summary>
    private const int Cell = 64;

    /// <summary>The lengths told together under one name (a patch of the terrain), with the cells that hold them.</summary>
    /// <param name="lengths">The lengths told.</param>
    /// <param name="within">The rectangle about them all, in the thing's own pixels.</param>
    private sealed class Part(Length[] lengths, Rect2 within)
    {
        /// <summary>The lengths told, which a cell names by their numbers here.</summary>
        public readonly Length[] Lengths = lengths;

        /// <summary>The rectangle about them all, in the thing's own pixels.</summary>
        public readonly Rect2 Within = within;

        /// <summary>For each length, the look that last came to it (<see cref="_look"/>), so that one lying in several cells is given once.</summary>
        public readonly int[] Looked = new int[lengths.Length];

        /// <summary>The cells that hold any of them, to take them out of as the part is told again.</summary>
        public readonly HashSet<long> Cells = [];
    }

    /// <summary>The parts that cast from anything, each by the number it was told under.</summary>
    private readonly Dictionary<int, Part> _parts = [];

    /// <summary>The lengths with any part in each cell, by the cell's key (<see cref="Key"/>).</summary>
    private readonly Dictionary<long, List<(Part Part, int Index)>> _cells = [];

    /// <summary>The number of the look now going through the cells, one more each time (<see cref="Near"/>).</summary>
    private int _look;

    /// <summary>The rectangle about every length, as last worked out; null for none, and out of date unless <see cref="_withinKnown"/>.</summary>
    private Rect2? _within;

    /// <summary>Whether <see cref="_within"/> still holds: false from a part's being told until it is next asked for.</summary>
    private bool _withinKnown = true;

    /// <summary>Where the thing stands on the canvas, as last followed.</summary>
    internal Transform2D At { get; private set; } = Transform2D.Identity;

    /// <summary>Whether the thing is shown, as last followed: what is hidden casts nothing.</summary>
    internal bool Shown { get; private set; }

    /// <summary>How many lengths it holds.</summary>
    internal int Count { get; private set; }

    /// <summary>
    /// Raised with an area of the canvas when what casts there has changed: a part told again, or the thing shown or
    /// hidden. Not when the thing moves.
    /// </summary>
    internal event Action<Rect2>? Changed;

    /// <summary>
    /// Takes <paramref name="lines"/> as all that the part <paramref name="part"/> casts from, in place of what it held:
    /// Godot's own lengths of each (each corner to the next, and the last to the first where it is closed).
    /// </summary>
    /// <param name="part">The number the thing knows the part by, its own to choose.</param>
    /// <param name="lines">Its outlines; none for a part that casts nothing now.</param>
    internal void Tell(int part, IReadOnlyList<Line> lines)
    {
        Rect2? changed = null;
        _withinKnown = false;
        if (_parts.Remove(part, out Part? old))
        {
            foreach (long cell in old.Cells)
                _cells[cell].RemoveAll(held => held.Part == old);
            Count -= old.Lengths.Length;
            if (old.Lengths.Length > 0)
                changed = old.Within;
        }

        var lengths = new List<Length>();
        foreach (Line line in lines)
        {
            Vector2[] corners = line.Corners;
            int count = line.Closed ? corners.Length : corners.Length - 1;
            for (int i = 0; i < count; i++)
                lengths.Add(new Length(corners[i], corners[(i + 1) % corners.Length], line.Cull, line.Mask));
        }

        if (lengths.Count > 0)
        {
            var within = new Rect2(lengths[0].From, Vector2.Zero);
            foreach (Length length in lengths)
                within = within.Expand(length.From).Expand(length.To);
            var told = new Part([.. lengths], within);
            _parts[part] = told;
            Count += told.Lengths.Length;
            for (int index = 0; index < told.Lengths.Length; index++)
            {
                Length length = told.Lengths[index];
                (int x0, int x1) = (CellOf(Math.Min(length.From.X, length.To.X)), CellOf(Math.Max(length.From.X, length.To.X)));
                (int y0, int y1) = (CellOf(Math.Min(length.From.Y, length.To.Y)), CellOf(Math.Max(length.From.Y, length.To.Y)));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        long key = Key(x, y);
                        if (!_cells.TryGetValue(key, out List<(Part, int)>? cell))
                            _cells[key] = cell = [];
                        told.Cells.Add(key);
                        cell.Add((told, index));
                    }
                }
            }

            changed = changed is { } before ? before.Merge(within) : within;
        }

        if (Shown && changed is { } area)
            Changed?.Invoke(At * area);
    }

    /// <summary>Lets go of every part: the thing casts from nothing until it is told again.</summary>
    internal void Forget()
    {
        Rect2? held = Within();
        _parts.Clear();
        _cells.Clear();
        Count = 0;
        (_within, _withinKnown) = (null, true);
        if (Shown && held is { } area)
            Changed?.Invoke(At * area);
    }

    /// <summary>
    /// Follows the thing as it is now: where it stands and whether it is shown. The light's fields ask once a frame, as
    /// they look at their lights: Godot tells a node it has moved only after every node's frame, a frame late for it.
    /// </summary>
    internal void Follow()
    {
        bool shown = of.IsVisibleInTree();
        if (shown)
            At = of.GlobalTransform;
        if (shown == Shown)
            return;
        Shown = shown;
        if (Within() is { } area)
            Changed?.Invoke(At * area);
    }

    /// <summary>The area of the canvas it casts from, as last followed; none while it is hidden or holds nothing.</summary>
    internal Rect2? Casts => Shown && Within() is { } area ? At * area : null;

    /// <summary>The rectangle about every length it holds, in the thing's own pixels; none while it holds none.</summary>
    private Rect2? Within()
    {
        if (_withinKnown)
            return _within;
        Rect2? all = null;
        foreach (Part part in _parts.Values)
            all = all is { } so ? so.Merge(part.Within) : part.Within;
        (_within, _withinKnown) = (all, true);
        return all;
    }

    /// <summary>
    /// Adds to <paramref name="into"/> each length that casts for the shadow mask <paramref name="mask"/> and has any
    /// part in a cell <paramref name="area"/>, a rectangle of the canvas, touches: each once, in the thing's own pixels.
    /// </summary>
    /// <param name="area">What of the canvas a light reaches.</param>
    /// <param name="mask">The light's shadow mask.</param>
    /// <param name="into">The list added to; what it held stays.</param>
    internal void Near(Rect2 area, int mask, List<Length> into)
    {
        Rect2 own = At.AffineInverse() * area;
        _look++;
        (int x0, int x1) = (CellOf(own.Position.X), CellOf(own.End.X));
        (int y0, int y1) = (CellOf(own.Position.Y), CellOf(own.End.Y));
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!_cells.TryGetValue(Key(x, y), out List<(Part Part, int Index)>? cell))
                    continue;
                foreach ((Part part, int index) in cell)
                {
                    if (part.Looked[index] == _look)
                        continue;
                    part.Looked[index] = _look;
                    Length length = part.Lengths[index];
                    if ((length.Mask & mask) != 0)
                        into.Add(length);
                }
            }
        }
    }

    /// <summary>Which cell a place lies in, one way.</summary>
    /// <param name="at">The place across or down, in the thing's own pixels; it may be left of or above the thing.</param>
    private static int CellOf(float at) => (int)MathF.Floor(at / Cell);

    /// <summary>A cell's row and column as the one number it is kept by: the row in the upper 32 bits, the column in the lower.</summary>
    /// <param name="x">The cell's column, below zero left of the thing.</param>
    /// <param name="y">The cell's row, below zero above it.</param>
    private static long Key(int x, int y) => ((long)y << 32) ^ (uint)x;
}
