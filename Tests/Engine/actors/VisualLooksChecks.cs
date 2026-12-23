using Engine.Actors.Components;
using Engine.Shared;

namespace Engine.Tests.Actors;

/// <summary>Checks of the looks an owner times: a fade over the steps of its count, a flicker into being, and afterimages.</summary>
public sealed class VisualLooksChecks
{
    [Check]
    public void AFadeReachesItsEndOverTheStepsOfItsOwnersCount()
    {
        var fade = new VisualFade(0, 1, 1, 4);

        Expect.Equal(0f, fade.LevelAt(0));
        Expect.Equal(0.25f, fade.LevelAt(1));
        Expect.Equal(0.5f, fade.LevelAt(2));
        Expect.Equal(1f, fade.LevelAt(4));
        Expect.Equal(1f, fade.LevelAt(9));

        // One taken up part way goes from how solid it was over the steps left.
        var goesOn = new VisualFade(0.5f, 0, 3, 4);
        Expect.Equal(0.25f, goesOn.LevelAt(3));
        Expect.Equal(0f, goesOn.LevelAt(4));

        // One with no steps left is at its start until the count is past its end.
        var none = new VisualFade(0.5f, 1, 6, 4);
        Expect.Equal(0.5f, none.LevelAt(4));
        Expect.Equal(1f, none.LevelAt(5));
    }

    [Check]
    public void AFlickerShowsAsEachStepThatShowsItBeginsAndOnceItHasRunOut()
    {
        var flicker = new Flicker([(2, false), (1, true), (2, false)]);
        flicker.Begin();
        var shown = new List<bool>();
        var running = new List<bool>();
        for (int update = 0; update < 8; update++)
        {
            shown.Add(flicker.Step());
            running.Add(flicker.IsRunning);
        }

        Expect.Equal("False, False, True, False, False, False, True, True", string.Join(", ", shown));
        Expect.Equal("True, True, True, True, True, False, False, False", string.Join(", ", running));
    }

    [Check]
    public void AfterimagesAreLeftAtAnIntervalAndLastTheirTime()
    {
        ActorVisual[] images = [new(), new()];
        try
        {
            var trail = new Afterimages(images) { LastsUpdates = 3, Spacing = 2, TakeTurns = true };

            // One is left at once, and the next two updates of leaving later.
            trail.LeaveAt(PixelPosition.FromWhole(100, 50));
            trail.Step(PixelPosition.FromWhole(100, 40), 1, null);
            Expect.Equal(1, trail.Count);
            Expect.True(images[0].Visible);
            Expect.Equal(new Godot.Vector2(0, 10), images[0].Position);
            Expect.False(images[1].Visible);

            trail.LeaveAt(PixelPosition.FromWhole(100, 40));
            trail.Step(PixelPosition.FromWhole(100, 30), 2, null);
            Expect.Equal(1, trail.Count);
            Expect.False(images[0].Visible);

            trail.LeaveAt(PixelPosition.FromWhole(100, 30));
            trail.Step(PixelPosition.FromWhole(100, 20), 3, null);
            // The first shows its last update, on its turn; the second, just left, waits for its own.
            Expect.Equal(1, trail.Count);
            Expect.True(images[0].Visible);
            Expect.False(images[1].Visible);
            Expect.Equal(new Godot.Vector2(0, 10), images[1].Position);

            trail.Clear();
            trail.Step(PixelPosition.FromWhole(100, 20), 4, null);
            Expect.Equal(0, trail.Count);
            Expect.False(images[0].Visible);
            Expect.False(images[1].Visible);
        }
        finally
        {
            foreach (ActorVisual image in images)
                image.Free();
        }
    }
}
