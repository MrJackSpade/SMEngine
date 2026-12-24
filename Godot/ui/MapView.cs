using Engine.Content;
using Engine.Core;
using Engine.World;
using Godot;

namespace Engine.Ui;

/// <summary>
/// Draws an area's map from what progress says is explored and revealed. A minimap, a pause map and a file-select map
/// are all this, with different windows onto the map. It decides nothing about what is explored.
/// </summary>
public partial class MapView : Node2D
{
    /// <summary>How many columns and rows of the map are drawn, around <see cref="Centre"/>; zero in either for the whole map.</summary>
    [Export]
    public Vector2I Window { get; set; }

    /// <summary>The cell the window is centred on.</summary>
    [Export]
    public Vector2I Centre { get; set; }

    /// <summary>What the map shows beyond what the player has explored and their progress reveals; nothing more, unless it is told.</summary>
    public MapReveal Reveals
    {
        get => _reveals;
        set
        {
            if (_reveals == value)
                return;
            _reveals = value;
            QueueRedraw();
        }
    }

    /// <summary>What <see cref="Reveals"/> gives.</summary>
    private MapReveal _reveals;

    /// <summary>The tint of a cell that is revealed but not explored, for an area with no pictures of its own for such cells.</summary>
    [Export]
    public Color RevealedTint { get; set; } = new(0.5f, 0.5f, 0.5f);

    /// <summary>The cell the player is in, shown with the area's picture for that where it has one; null to show none so.</summary>
    public Vector2I? Here { get; set; }

    /// <summary>Whether the map's cells are drawn. A view may draw only what lies over them, as where the cells show through an opening and the rest does not.</summary>
    [Export]
    public bool DrawsCells { get; set; } = true;

    /// <summary>Whether the map's labels are drawn: its pictures laid at places of their own, over its cells and under its markers.</summary>
    [Export]
    public bool DrawsLabels { get; set; } = true;

    /// <summary>Whether the map's markers are drawn, which lie over everything else of it.</summary>
    [Export]
    public bool DrawsMarkers { get; set; } = true;

    /// <summary>
    /// Draws on this view over the map's cells and under its labels, for whoever shows the map to add to it, as ways between
    /// the areas of a joined map; null for nothing. It is called as the view draws itself with its cells, and draws with the
    /// view's own drawing calls: a cell of the map lies at <see cref="PlaceOf"/>.
    /// </summary>
    public Action<MapView>? OverCells { get; set; }

    /// <summary>Whether a label of the map is left out just now, for whoever shows the map to say; null leaves none out.</summary>
    public Func<AreaLabel, bool>? HidesLabel { get; set; }

    /// <summary>The map shown; null until it is given one.</summary>
    private Area? _area;

    /// <summary>What says which of its cells are explored and revealed; null until it is given one.</summary>
    private Progress? _progress;

    /// <summary>The pictures of each sheet the map's cells and markers are drawn from.</summary>
    private readonly Dictionary<AreaSheet, SheetPictures> _sheets = [];

    /// <summary>The picture of each of the map's labels that has one.</summary>
    private readonly Dictionary<AreaLabel, Texture2D> _labels = [];

    /// <summary>The words of each of the map's labels that has any, shown and moved as the label is drawn.</summary>
    private readonly Dictionary<AreaLabel, Node2D> _labelWords = [];

    /// <summary>The markers' own pictures, their changed ones among them, by their paths.</summary>
    private readonly Dictionary<string, Texture2D> _markers = new(StringComparer.Ordinal);

    /// <summary>The library the pictures were loaded from.</summary>
    private ContentLibrary? _content;

    /// <summary>Shows <paramref name="area"/>'s map as <paramref name="progress"/> has it, with pictures from <paramref name="content"/>.</summary>
    /// <param name="area">The map, of one area or of areas joined.</param>
    /// <param name="progress">What has happened in the game shown, read again each time the map is drawn.</param>
    /// <param name="content">The library the pictures are loaded from.</param>
    /// <param name="text">The game's words, in the player's language.</param>
    /// <remarks>A label's words are written over it in text nodes (#4829), in <paramref name="text"/>'s language.</remarks>
    public void Present(Area area, Progress progress, ContentLibrary content, Shared.GameText text)
    {
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        QueueRedraw();
        _progress = progress;
        // The pictures are the map's: a view told of the same one again, as the status bar's is on every update, has them.
        // One with words laid over it lays them again, for their language may have changed.
        if (ReferenceEquals(area, _area) && ReferenceEquals(content, _content) && _labelWords.Count == 0)
            return;
        (_area, _content) = (area, content);
        _sheets.Clear();
        foreach (AreaSheet sheet in area.Cells.Select(cell => cell.Sheet).Concat(area.Markers.Select(marker => marker.Sheet)).Distinct())
        {
            _sheets[sheet] = new SheetPictures(
                content.LoadTexture(sheet.Sheet),
                sheet.UnexploredSheet.Length > 0 ? content.LoadTexture(sheet.UnexploredSheet) : null,
                sheet.HereSheet.Length > 0 ? content.LoadTexture(sheet.HereSheet) : null,
                content.LoadTexture(sheet.FillSheet));
        }

        _labels.Clear();
        foreach (Node2D words in _labelWords.Values)
        {
            RemoveChild(words);
            words.QueueFree();
        }

        _labelWords.Clear();
        foreach (AreaLabel label in area.Labels)
        {
            if (label.Picture.Length > 0)
                _labels[label] = content.LoadTexture(label.Picture);
            if (label.Words.Count == 0)
                continue;
            var words = new Node2D { Name = "LabelWords", Visible = false };
            Ui.PlacedWords.Lay(words, label.Words, content, text);
            AddChild(words);
            _labelWords[label] = words;
        }
        _markers.Clear();
        foreach (string picture in area.Markers.SelectMany(marker => new[] { marker.Picture, marker.ChangedPicture }).Where(picture => picture.Length > 0))
            _markers[picture] = content.LoadTexture(picture);
    }

    /// <summary>The columns and rows of the map in the window being drawn; none for a view of the whole map.</summary>
    private Rect2I? Windowed => Window.X <= 0 || Window.Y <= 0 ? null : new Rect2I(Centre - Window / 2, Window);

    /// <summary>Whether a cell of the map is inside the window being drawn.</summary>
    /// <param name="cell">The cell's column and row on the map; every one is in a view of the whole map.</param>
    public bool IsInWindow(Vector2I cell)
    {
        return Windowed is not { } window || window.HasPoint(cell);
    }

    /// <summary>Where the corner of a cell of the map lies on this view, in its pixels.</summary>
    /// <param name="cell">The cell's column and row on the map, in the window or not.</param>
    public Vector2I PlaceOf(Vector2I cell) => (cell - (Windowed?.Position ?? Vector2I.Zero)) * Shown().Area.TileSize;

    /// <summary>Whether the player has been in a cell: in it as its part of the map keeps it (<see cref="Area.PartAt"/>).</summary>
    /// <param name="cell">A cell of the map shown.</param>
    public bool IsExplored(AreaCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return IsExploredAt(cell.Place);
    }

    /// <summary>Whether the player has been in the cell at <paramref name="place"/> of the map, as its part keeps it.</summary>
    /// <param name="place">The cell's column and row on the map shown.</param>
    private bool IsExploredAt(Vector2I place)
    {
        (Area area, Progress progress) = Shown();
        AreaPart part = area.PartAt(place);
        Vector2I own = part.OwnPlace(place);
        return progress.IsExplored(part.Area, own.X, own.Y);
    }

    /// <summary>
    /// Whether a cell shows: it has been explored, or the map has been revealed and the cell is not secret, or the
    /// view is told to show it regardless (<see cref="Reveals"/>).
    /// </summary>
    /// <param name="cell">A cell of the map shown, whether or not it is in the window.</param>
    public bool Shows(AreaCell cell)
    {
        (Area area, Progress progress) = Shown();
        if (IsExplored(cell) || Reveals == MapReveal.Everything)
            return true;
        string revealedBy = area.PartAt(cell.Place).RevealedBy;
        return !cell.Secret && (Reveals == MapReveal.Charted || (revealedBy.Length > 0 && progress.Has(revealedBy)));
    }

    /// <summary>The cells drawn at the moment.</summary>
    public IReadOnlyList<AreaCell> CellsDrawn() => (Windowed is { } window ? Shown().Area.CellsIn(window) : Shown().Area.Cells).Where(Shows).ToList();

    /// <summary>
    /// The markers drawn at the moment: each by its own rule, on a cell that shows, on a cell that has been explored,
    /// or always; none whose hiding fact is held.
    /// </summary>
    public IReadOnlyList<AreaMarker> MarkersDrawn()
    {
        (Area area, Progress progress) = Shown();
        return (Windowed is { } window ? area.MarkersIn(window) : area.Markers).Where(marker => (marker.Unless.Length == 0 || !progress.Has(marker.Unless)) && marker.When switch
        {
            AreaMarkerShows.Always => true,
            AreaMarkerShows.Explored => IsExploredAt(marker.Place),
            AreaMarkerShows.WithCell => area.CellAt(marker.Place.X, marker.Place.Y) is { } cell && Shows(cell),
            _ => throw new InvalidOperationException($"A marker shows {marker.When}, which is no rule a marker has."),
        }).ToList();
    }

    /// <summary>
    /// The picture of its own <paramref name="marker"/> shows: its changed picture once every fact that changes it is
    /// held, else its picture; empty for one that shows a small picture of the sheet.
    /// </summary>
    /// <param name="marker">A marker of the map shown.</param>
    /// <returns>The picture's path within the assets tree.</returns>
    public string PictureOf(AreaMarker marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        Progress progress = Shown().Progress;
        return marker.Facts.Count > 0 && marker.Facts.All(progress.Has) ? marker.ChangedPicture : marker.Picture;
    }

    /// <summary>The labels drawn at the moment: those whose fact is held, whose hiding fact is not, whose corner is in the window, and which are not left out (<see cref="HidesLabel"/>).</summary>
    public IReadOnlyList<AreaLabel> LabelsDrawn()
    {
        (Area area, Progress progress) = Shown();
        return area.Labels
            .Where(label => HidesLabel?.Invoke(label) != true && (label.When.Length == 0 || progress.Has(label.When)) && (label.Unless.Length == 0 || !progress.Has(label.Unless))
                && IsInWindow(new Vector2I(Mathf.FloorToInt((float)label.Place.X / area.TileSize), Mathf.FloorToInt((float)label.Place.Y / area.TileSize))))
            .ToList();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_area is null)
            return;
        if (DrawsCells)
        {
            foreach (AreaCell cell in CellsDrawn())
            {
                SheetPictures pictures = _sheets[cell.Sheet];
                if (Here == cell.Place && pictures.Here is not null)
                    DrawCell(cell, pictures.Here, Colors.White);
                else if (IsExplored(cell))
                {
                    DrawCell(cell, pictures.Explored, Colors.White);
                    // A cell whose fill shows in a colour of its own has it laid over the sheet's (#4524, #4525).
                    if (cell.Fill is { } fill)
                        DrawCell(cell, pictures.Fill, fill);
                }
                else if (pictures.Unexplored is not null)
                    DrawCell(cell, pictures.Unexplored, Colors.White);
                else
                    DrawCell(cell, pictures.Explored, RevealedTint);
            }

            OverCells?.Invoke(this);
        }

        // By kind: the labels lie over the cells, and the markers over the labels.
        Vector2I first = Window.X <= 0 || Window.Y <= 0 ? Vector2I.Zero : Centre - Window / 2;
        IReadOnlyList<AreaLabel> drawn = DrawsLabels ? LabelsDrawn() : [];
        foreach ((AreaLabel label, Node2D words) in _labelWords)
        {
            words.Visible = drawn.Contains(label);
            words.Position = label.Place - first * _area.TileSize;
        }

        foreach (AreaLabel label in drawn)
        {
            if (_labels.TryGetValue(label, out Texture2D? picture))
                DrawTexture(picture, label.Place - first * _area.TileSize);
        }

        if (!DrawsMarkers)
            return;
        foreach (AreaMarker marker in MarkersDrawn())
        {
            if (marker.Picture.Length > 0)
                DrawTexture(_markers[PictureOf(marker)], marker.At - first * _area.TileSize);
            else
                DrawSmallPicture(marker.Place, marker.Sheet, marker.Shows, _sheets[marker.Sheet].Explored, Colors.White);
        }
    }

    /// <summary>
    /// Draws <paramref name="cell"/>'s small picture from <paramref name="picture"/>, one of its sheets', with each of its
    /// walled-up edges' gap closed (#4933): the wall's pixel just before the gap, in the same picture, drawn over it.
    /// </summary>
    /// <param name="cell">The map's cell drawn: its place, its sheet, which small picture it shows and which edges are walled up.</param>
    /// <param name="picture">The picture it is drawn from: explored, unexplored, here or the fill.</param>
    /// <param name="tint">The tint it is drawn in; white for as it is.</param>
    /// <exception cref="InvalidOperationException">The cell is walled up on an edge and its sheet gives no doorway.</exception>
    private void DrawCell(AreaCell cell, Texture2D picture, Color tint)
    {
        DrawSmallPicture(cell.Place, cell.Sheet, cell.Shows, picture, tint);
        if (cell.Walled.Count == 0)
            return;
        (int from, int length) = cell.Sheet.Doorway
            ?? throw new InvalidOperationException($"The cell at column {cell.Place.X}, row {cell.Place.Y} is walled up, and its sheet {cell.Sheet.Sheet} gives no doorway to close.");
        Area area = Shown().Area;
        int size = area.TileSize, last = size - 1;
        Vector2I first = Window.X <= 0 || Window.Y <= 0 ? Vector2I.Zero : Centre - Window / 2;
        Vector2 at = (cell.Place - first) * size;
        Vector2I corner = cell.Sheet.PictureOf(cell.Shows).Position;
        Content.PictureTurn turn = cell.Sheet.TurnOf(cell.Shows);
        var whole = new Vector2I(size, size);
        foreach (Engine.Shared.AreaCellEdge edge in cell.Walled)
        {
            (Vector2I wall, Rect2 gap) = edge switch
            {
                Engine.Shared.AreaCellEdge.Left => (new Vector2I(0, from - 1), new Rect2(0, from, 1, length)),
                Engine.Shared.AreaCellEdge.Right => (new Vector2I(last, from - 1), new Rect2(last, from, 1, length)),
                Engine.Shared.AreaCellEdge.Top => (new Vector2I(from - 1, 0), new Rect2(from, 0, length, 1)),
                Engine.Shared.AreaCellEdge.Bottom => (new Vector2I(from - 1, last), new Rect2(from, last, length, 1)),
                _ => throw new InvalidOperationException($"A cell is walled up on {edge}, which is no edge of a cell."),
            };
            // The wall's pixel is the one drawn there: of a small picture turned in itself, the pixel the turn brings there.
            DrawTextureRectRegion(picture, new Rect2(at + gap.Position, gap.Size), new Rect2(corner + Content.PictureTurns.SourceOf(turn, wall, whole), Vector2.One), tint);
        }
    }

    /// <summary>Draws one of the map's small pictures, from one of <paramref name="sheet"/>'s pictures, over a cell's place in the window.</summary>
    /// <param name="place">The cell's column and row on the map.</param>
    /// <param name="sheet">The sheet, which says where in its pictures each small picture lies.</param>
    /// <param name="shows">The small picture's name on the sheet.</param>
    /// <param name="picture">The sheet's picture it is drawn from.</param>
    /// <param name="tint">The tint it is drawn in; white for as it is.</param>
    private void DrawSmallPicture(Vector2I place, AreaSheet sheet, string shows, Texture2D picture, Color tint)
    {
        Area area = Shown().Area;
        Vector2I first = Window.X <= 0 || Window.Y <= 0 ? Vector2I.Zero : Centre - Window / 2;
        Vector2I at = (place - first) * area.TileSize;
        var size = new Vector2I(area.TileSize, area.TileSize);
        Content.PictureTurn turn = sheet.TurnOf(shows);
        if (turn == Content.PictureTurn.None)
        {
            DrawTextureRectRegion(picture, new Rect2(at, size), sheet.PictureOf(shows), tint);
            return;
        }

        // One turned in itself is drawn as the sheet has it under the turn, its corner staying at the cell's.
        DrawSetTransformMatrix(new Transform2D(0, at) * Content.PictureTurns.Within(turn, size));
        DrawTextureRectRegion(picture, new Rect2(Vector2.Zero, size), sheet.PictureOf(shows), tint);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    /// <summary>The pictures of one area's sheets, loaded: explored, unexplored and here where given, and the fill.</summary>
    /// <param name="Explored">The small pictures as an explored cell shows them, and as markers are drawn.</param>
    /// <param name="Unexplored">As a cell revealed but not explored shows them; null to show it the explored one tinted.</param>
    /// <param name="Here">As the cell the player is in shows them; null for no picture of its own.</param>
    /// <param name="Fill">The fill of each alone, laid over an explored cell in a colour of the cell's own.</param>
    private sealed record SheetPictures(Texture2D Explored, Texture2D? Unexplored, Texture2D? Here, Texture2D Fill);

    /// <summary>The area and progress being shown.</summary>
    private (Area Area, Progress Progress) Shown() =>
        _area is not null && _progress is not null ? (_area, _progress) : throw new InvalidOperationException("The map view has been given no map to show.");
}
