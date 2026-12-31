using Engine.Core;
using Engine.Input;
using Engine.Tests.Content;
using Engine.Ui;
using Engine.Values;
using Engine.World;
using Godot;

namespace Engine.Tests.Ui;

/// <summary>Checks of the map the directions move, and of how whoever shows it moves it, looks at it closer and draws over it.</summary>
public sealed class ScrollingMapChecks
{
    /// <summary>How the map checked is laid out: a screen of 256 by 224 pixels, its opening and its edges 16 pixels in from every side.</summary>
    private static ScrollingMapData Layout => new()
    {
        Cell = 8, ScreenWidth = 256, ScreenHeight = 224, Opening = new OpeningData { X = 16, Y = 16, Width = 224, Height = 192 },
        LeftEdge = 16, RightEdge = 240, TopEdge = 16, BottomEdge = 208, CentreColumn = 128, CentreLine = 112,
        HereLeftmost = 16, HereRightmost = 240, HereTop = 16, LowestMapTop = 200, ScrollTopSpeed = 3, ScrollSpeedEvery = 1,
    };

    /// <summary>A map sixty cells across and two down, all of it revealed, with a label at its start.</summary>
    /// <param name="assets">The tree its area is written in, and read from.</param>
    private static ScrollingMap Long(TempAssets assets)
    {
        string cells = string.Join(",", Enumerable.Range(0, 60).SelectMany(column => new[] { 0, 1 }.Select(row => $$"""{ "column": {{column}}, "row": {{row}}, "shows": "corridor" }""")));
        assets.With("languages/english.json", "{}");
        assets.With("areas/long.json", $$"""
            { "name": "long", "revealed_by": "seen", "sheet": "maps/tiles.png", "fill_sheet": "maps/tiles.png", "tile_size": 8,
              "tiles": { "corridor": { "column": 0, "row": 0 } }, "cells": [ {{cells}} ],
              "labels": [ { "x": 0, "y": 0, "words": [], "picture": "maps/tiles.png" } ] }
            """);
        assets.WithBytes("maps/tiles.png", Image.CreateEmpty(16, 8, false, Image.Format.Rgba8).SavePngToBuffer());
        var progress = new Progress();
        progress.Record("seen");
        return ScrollingMap.Of(Layout, Area.Read(assets.Library, "areas/long.json"), progress, assets.Library, GameText.Read(assets.Library, "languages/english.json"), Vector2I.Zero, Vector2I.Zero, new Vector2I(240, 0));
    }

    /// <summary>
    /// Laid by whoever shows it at another zoom, a map lies about the middle of its opening, every cell that shows there is
    /// drawn, and its ends come in as far as the page then reaches over it; back at a zoom of one it lies as it did.
    /// </summary>
    [Check]
    public void AMapLookedAtFromFartherShowsMoreAndStopsSooner()
    {
        using var assets = new TempAssets();
        ScrollingMap map = Long(assets);
        try
        {
            (Vector2 at, MapView cells) = (map.At, map.CellView);
            (Vector2 lay, Vector2I window, Vector2I centre) = (cells.Position, cells.Window, cells.Centre);
            Expect.Equal((Vector2)map.Scroll, at);
            Expect.Equal(new Vector2(128, 112), map.Pivot);
            (Vector2I least, Vector2I most) = map.EndsAt(1);
            Expect.Equal((-16, 59 * 8 - 240 + 1), (least.X, most.X));

            map.Look(at, 0.5f);
            // The page is twice as far across over the map: half of it more, 112 pixels, shows at either side.
            (Vector2I farLeast, Vector2I farMost) = map.EndsAt(0.5f);
            Expect.Equal((least.X + 112, most.X - 112), (farLeast.X, farMost.X));
            Expect.Equal(new Vector2(0.5f, 0.5f), cells.Scale);
            Rect2 opening = map.Opening;
            Vector2 first = opening.Position + cells.Position, past = first + (Vector2)cells.Window * 8 * cells.Scale;
            Expect.True(first.X <= opening.Position.X && first.Y <= opening.Position.Y && past.X >= opening.End.X && past.Y >= opening.End.Y, $"cells are drawn all over the opening, not from {first} to {past}");
            // The place of the map under the middle of the opening stays there.
            Vector2 middle = at + map.Pivot;
            Vector2 shown = opening.Position + cells.Position + (middle - (Vector2)(cells.Centre - cells.Window / 2) * 8) * cells.Scale;
            Expect.True(shown.DistanceTo(map.Pivot) < 0.01f, $"it is looked at about the middle of its opening, not {shown}");

            map.Look(at, 1);
            Expect.Equal((lay, window, centre), (cells.Position, cells.Window, cells.Centre));
            Expect.Throws<ArgumentOutOfRangeException>(() => map.Look(at, 0));
        }
        finally
        {
            map.Free();
        }
    }

    /// <summary>An area that lies on a joined map in two parts, one farther on, has each place explored bound the map in the part it is in alone, and a place with no cell once.</summary>
    [Check]
    public void AnAreaInTwoPartsIsBoundedByEachPlaceOnce()
    {
        using var assets = new TempAssets();
        Long(assets).Free();
        Area own = Area.Read(assets.Library, "areas/long.json");
        Area joined = Area.Joined("whole", [(Part(cell => cell.Place.X < 30), Vector2I.Zero), (Part(cell => cell.Place.X >= 30), new Vector2I(7, 0))]);
        Expect.Equal(new Rect2I(16, 0, 24, 0), Bounds((2, 0), (5, 0)));
        Expect.Equal(new Rect2I(16, 0, (40 + 7 - 2) * 8, 0), Bounds((2, 0), (40, 0)));
        Expect.Equal(new Rect2I(16, 0, 24, 24), Bounds((2, 0), (5, 3)));

        Area Part(Func<AreaCell, bool> of) => Area.Composed(own.Name, own.RevealedBy, own.TileSize, own.Cells.Where(of), [], []);

        Rect2I Bounds(params (int Column, int Row)[] explored)
        {
            var progress = new Progress();
            foreach ((int column, int row) in explored)
                progress.MarkExplored(own.Name, column, row);
            ScrollingMap map = ScrollingMap.Of(Layout, joined, progress, assets.Library, GameText.Read(assets.Library, "languages/english.json"), Vector2I.Zero, Vector2I.Zero, Vector2I.Zero);
            Rect2I bounds = map.Bounds;
            map.Free();
            return bounds;
        }
    }

    /// <summary>The directions move a map by the screen's pixels whatever its zoom, up to its ends there, and not once they are told to stop.</summary>
    [Check]
    public void TheDirectionsMoveAMapByTheScreensPixelsAtAnyZoom()
    {
        using var assets = new TempAssets();
        ScrollingMap map = Long(assets);
        try
        {
            var right = new GameInput([GameAction.MenuRight], []);
            map.Look(new Vector2(map.EndsAt(2).Least.X, 0), 2);
            Expect.True(map.CanScroll("right") && !map.CanScroll("left"), "at its left end it can go right alone");
            float from = map.At.X;
            map.StepScroll(right);
            map.StepScroll(right);
            Expect.Equal(from + 0.5f, map.At.X, "a pixel of the screen is half of one of the map's");

            map.StopScrolling();
            from = map.At.X;
            map.StepScroll(new GameInput([], []));
            Expect.Equal(from, map.At.X);
            for (int update = 0; update < 400; update++)
                map.StepScroll(right);
            Expect.True(!map.CanScroll("right") && map.At.X < map.EndsAt(2).Most.X + 2, $"it stops at its right end, not {map.At.X}");
        }
        finally
        {
            map.Free();
        }
    }

    /// <summary>Whoever shows a map draws over its cells as it is drawn, knows where each lies, and leaves out the labels it says to.</summary>
    [Check]
    public void WhoeverShowsAMapDrawsOverItsCellsAndLeavesOutItsLabels()
    {
        using var assets = new TempAssets();
        ScrollingMap map = Long(assets);
        try
        {
            map.Look(Vector2.Zero, 1);
            Expect.Equal(1, map.LabelView.LabelsDrawn().Count);
            map.LabelView.HidesLabel = label => label.Place == Vector2I.Zero;
            Expect.Equal(0, map.LabelView.LabelsDrawn().Count);

            MapView cells = map.CellView;
            Expect.Equal(new Vector2I(5, 1) * 8, map.CellView.PlaceOf(new Vector2I(5, 1)) + (cells.Centre - cells.Window / 2) * 8);
            // Moved to where none of it shows, it has nothing of its own to draw.
            map.Look(new Vector2(-4000, 0), 1);
            MapView? drawn = null;
            cells.OverCells = view => drawn = view;
            cells._Draw();
            Expect.True(ReferenceEquals(cells, drawn), "what is drawn over the cells is drawn as they are");
        }
        finally
        {
            map.Free();
        }
    }
}
