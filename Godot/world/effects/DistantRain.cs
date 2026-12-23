using Engine.Looks;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// Rain falling far off behind the room, part of <see cref="ParticleRain"/>: a sheet of fine, faint, slow streaks
/// (<see cref="RainSheet"/>) drawn just in front of the backdrop and behind the room's tiles and all that stands in the
/// room, so it falls behind the rock and the ship. It falls straight down, untouched by the wind and the ground, and
/// moves with the view only part of the way, as distant things do. Like the backdrop it is out of reach of the room's
/// lights. The rain moves it and has it drawn, and shows it while it is shown and falls. Presentation alone: nothing of
/// play reads it.
/// </summary>
public partial class DistantRain : RainSheet
{
    /// <summary>How many drops fall at once; how fast, in pixels a second; and how long their streaks are.</summary>
    private const int Drops = 700, Length = 5;

    /// <summary>How fast a drop falls, in pixels a second, before each is made a little slower or faster by chance.</summary>
    private const float Speed = 230;

    /// <summary>How much of the view's scrolling the sheet follows, as a backdrop's share of it.</summary>
    private const float ScrollShare = 0.3f;

    /// <summary>The drops' tips, on the display (0 to its size), and each one's speed.</summary>
    private readonly Vector2[] _at = new Vector2[Drops];

    /// <summary>How fast each drop falls, in pixels a second.</summary>
    private readonly float[] _speed = new float[Drops];

    /// <summary>Where the display was as the sheet was last moved on, and its size, once the sheet has started.</summary>
    private PixelRect? _was;

    /// <summary>The sheet, to be drawn just in front of the backdrop and out of reach of the room's lights.</summary>
    public DistantRain()
        : base(Drops, new Color(0.7f, 0.76f, 0.92f, 0.65f), Length)
    {
        ZIndex = RoomDepth.Backdrop + 1;
        LightMask = Backdrop.FarLightMask;
    }

    /// <summary>
    /// Moves the drops on by <paramref name="seconds"/> with the display at <paramref name="shown"/>, where they start chosen by
    /// <paramref name="chance"/>, the rain's own: by none, they lie over the display as it is, still.
    /// </summary>
    /// <param name="shown">What the display shows of the room, in the room's pixels.</param>
    /// <param name="seconds">How long the drops fall for, in seconds.</param>
    /// <param name="chance">The rain's own chance, which says where a drop starts and how fast it falls.</param>
    public void Step(PixelRect shown, float seconds, LookChance chance)
    {
        if (_was is not { } was)
        {
            // The first drops are spread down the whole display, as though it had been raining all along.
            for (int i = 0; i < Drops; i++)
                (_at[i], _speed[i]) = (new Vector2(Across(), (float)chance.Next() * shown.Height), Fall());
        }
        else
        {
            // The view moving carries the sheet a share of the way, so on the display it slides the rest of it back.
            var moved = new Vector2(shown.Left - was.Left, shown.Top - was.Top) * (1 - ScrollShare);
            for (int i = 0; i < Drops; i++)
            {
                Vector2 at = _at[i] - moved + new Vector2(0, _speed[i] * seconds);
                // A drop that leaves the display comes round to its other side, so the sheet never thins.
                at.X = Mathf.PosMod(at.X, shown.Width);
                if (at.Y > shown.Height + Length || at.Y < -Length)
                {
                    at = new Vector2(Across(), at.Y > 0 ? -(float)chance.Next() * Length * 4 : shown.Height);
                    _speed[i] = Fall();
                }

                _at[i] = at;
            }
        }

        _was = shown;

        float Across() => (float)chance.Next() * shown.Width;
        float Fall() => Speed * (0.85f + (float)chance.Next() * 0.3f);
    }

    /// <summary>Has it drawn where its drops have fallen to, as white as the lightning's <paramref name="flash"/>, under a sky that lifts <paramref name="farLit"/> of the dark, which <paramref name="shining"/> undoes.</summary>
    public void DrawAs(float flash, float farLit, Color shining)
    {
        if (_was is not { } shown)
            return;
        Begin(wind: 0, flash, farLit, shining);
        var corner = new Vector2(shown.Left, shown.Top);
        for (int i = 0; i < Drops; i++)
            Lay(i, corner + _at[i]);
    }
}
