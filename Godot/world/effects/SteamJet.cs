using Engine.Core;
using Engine.Looks;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// A vent's steam as puffs drawn on the game's own pixels, in place of the vent's own pictures, which are made
/// clear and go on being read by everything of play as before. While the vent jets (<see cref="Objects.SteamVent.Jetting"/>)
/// puffs stream from across its mouth the way its jet points (<see cref="Objects.SteamVent.Way"/>), fast at first
/// and slowing, filling the jet to about as far as the vent's own reaches, swelling, wavering side to side and rising slowly once
/// slowed, and thinning to nothing; those in the air drift on and fade once it stops. Each is a soft round of whole pixels, thick
/// in its middle and thin at its edge. They lie in the room, in front of what stands in it. Steam gives off no light and takes
/// none: it is seen by the light it scatters, drawn pale and see-through over what lies behind it. Presentation alone: nothing of
/// play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is, as 3D EFFECTS has it: its puffs move once
/// for each update of the look clock, by a chance of its own, and are drawn once for each frame shown. It draws its vent in the vent's place by <c>draw_</c> and the name of the vent's definition
/// (<c>draw_ceres_steam_up</c>), which a mod's look takes over, calling <c>draw_base()</c> to have it drawn too. It joins
/// the room's looks as it comes into the room with its vent, and leaves them as it goes.
/// </remarks>
public partial class SteamJet : Node2D, ISteppedLook, IDrawnLook
{
    /// <summary>
    /// Each puff is drawn as one rectangle in its colour: past two pixels across, a round of whole pixels, each thinner the further
    /// its middle lies from the round's; smaller, the rectangle whole. How many pixels across it is is worked out from how the
    /// room's pixels and the rectangle's own run across it.
    /// </summary>
    private const string PuffCode = """
        shader_type canvas_item;
        render_mode unshaded;
        varying vec2 in_room;
        void vertex() {
            in_room = VERTEX;
        }
        void fragment() {
            float across = round(dFdx(in_room.x) / dFdx(UV.x));
            if (across > 2.0) {
                float middle = across / 2.0;
                float apart = length(floor(UV * across) + 0.5 - middle) / middle;
                COLOR.a *= apart >= 1.0 ? 0.0 : (1.0 - apart) * (1.0 - apart);
            }
        }
        """;

    private static readonly Shader PuffLook = KeptShaders.Of(PuffCode);

    /// <summary>
    /// How fast a puff leaves the vent, in pixels an update, at its slowest and fastest, and what share of its speed it keeps each
    /// update: it stops anywhere from some 12 to 30 pixels out, up to where the vent's own jet reaches.
    /// </summary>
    private const double SlowestOut = 120 / 60.0, FastestOut = 280 / 60.0, Keeps = 0.86;

    /// <summary>How many puffs it throws each update while the vent jets, how many updates each lasts at least and at most, and how far either way of its way one may leave.</summary>
    private const int PuffsAnUpdate = 3, FewestLasts = 30, MostLasts = 44;
    private const double Spread = 18 * Math.PI / 180;

    /// <summary>How far either way across the vent's mouth, and along it, a puff leaves from, and how many pixels across it is as it leaves, at least and at most.</summary>
    private const int MouthReach = 6, MouthDepth = 1, SmallestPuff = 3, LargestPuff = 6;

    /// <summary>How many pixels a puff wavers side to side as it drifts, at most, and how far round its waver it goes each update.</summary>
    private const double MostWaver = 2.5, WaverEachUpdate = 0.12;

    /// <summary>How much faster a puff rises each update, how many pixels wider it grows, how many updates it holds each step of its thinning, and over how many of its last updates it goes out, in quarter steps.</summary>
    private const double Rises = 0.05, Swells = 0.5;
    private const int Holds = 3, GoesOutOver = 8;

    /// <summary>Steam's pale colour, thinning in so many steps from a little under half seen to almost none.</summary>
    private static readonly Color Steam = new(0.92f, 0.95f, 1f, 0.45f);
    private const int Steps = 12;

    /// <summary>How far past the display's edge a puff may go before it is let go, in pixels.</summary>
    private const int Margin = 24;

    /// <summary>One puff: where it is and how fast it moves, in the room's pixels; its age and how long it lasts, in updates; how wide it left; and how far it wavers and where in its waver it began.</summary>
    private struct Puff
    {
        public double X, Y, SpeedX, SpeedY;
        public int Age, Lasts, Size;
        public double Sway, Phase;
    }

    private readonly List<Puff> _puffs = [];
    private readonly Node2D _jet = new()
    {
        Name = "Puffs", ZAsRelative = false, ZIndex = RoomDepth.InFrontOfThings + 1, LightMask = 0, Material = new ShaderMaterial { Shader = PuffLook },
    };

    /// <summary>Its own chance, begun as its vent first jets.</summary>
    private LookChance? _chance;

    /// <summary>The steam, with no puff of it thrown yet.</summary>
    public SteamJet()
    {
        _jet.Draw += DrawPuffs;
        AddChild(_jet);
    }

    /// <summary>The vent it is the steam of, which it draws in place of; and the room it is in.</summary>
    private Objects.SteamVent? _vent;

    /// <summary>The room whose looks it has joined, as it came into it with its vent; null while it is in none.</summary>
    private Room? _room;

    /// <summary>What it gives in the vent's place, made once.</summary>
    private LookFunction? _drawsVent;

    /// <summary>Whether it has drawn its vent in the frame being settled, and whether it did in the last frame settled.</summary>
    private bool _drewVent, _draws;

    /// <inheritdoc/>
    public override void _Ready()
    {
        _vent = GetParent() as Objects.SteamVent ?? throw new InvalidOperationException($"The steam \"{Name}\" is not part of a steam vent.");
    }

    /// <summary>It joins the looks of the room it comes into, once.</summary>
    public override void _EnterTree()
    {
        _room = Room.Of(this);
        _room?.JoinLook(this);
    }

    /// <summary>It leaves the room's looks as it goes out of the room.</summary>
    public override void _ExitTree()
    {
        _room?.LeaveLook(this);
        _room = null;
    }

    /// <inheritdoc/>
    public int Rank => ILook.GamesOwn;

    /// <summary>It is shown while the effects are drawn in depth (3D EFFECTS); with them off, the vent's own pictures show, and no puffs.</summary>
    public bool IsShown => _room?.Session.Light.Shows(Look.InDepth) == true;

    /// <summary>It gives <c>draw_</c> and its vent's name, drawing its steam in the place of the vent's pictures.</summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public LookFunction? Gives(string name) =>
        _vent is { } vent && name == "draw_" + vent.LookName ? _drawsVent ??= LookFunction.Of(DrawVent, DrawsVent) : null;

    /// <summary>A frame is about to be shown: it draws only where it is asked to draw its vent, which is settled after.</summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in LookFrame frame) => _drewVent = false;

    /// <summary>Whether it draws <paramref name="thing"/>: its own vent, once it is set up.</summary>
    /// <param name="thing">What is being drawn; null for nothing in particular.</param>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_vent))]
    private bool DrawsVent(IDrawnByLook? thing) => _vent is not null && ReferenceEquals(thing, _vent);

    /// <summary>Draws its steam in place of its vent's pictures, which play goes on reading. Any other vent is drawn by the next one down.</summary>
    /// <param name="call">What is to be drawn, and the next one down to hand it to.</param>
    private void DrawVent(in LookCall call)
    {
        if (DrawsVent(call.Thing))
            _drewVent = true;
        else
            call.Base();
    }

    /// <summary>Its puffs show where it drew its vent this frame, and not otherwise: shown or hidden only as that changes.</summary>
    /// <param name="shown">Whether it is shown, no other look having its place.</param>
    public void SettleLook(bool shown)
    {
        _draws = shown && _drewVent;
        _drewVent = false;
        if (_jet.Visible != _draws)
            _jet.Visible = _draws;
        if (_draws)
            _jet.QueueRedraw();
    }

    /// <summary>An update of the look clock: while the vent it draws jets, its puffs are thrown; and every puff ages, slows and rises, gone once its life is out or it has drifted past the display.</summary>
    public void Step(Terrain terrain)
    {
        if (_room is not { } room || _vent is not { } vent)
            return;
        if (_draws && vent.Jetting && vent.Way is { } way)
            Throw(vent.Position, way, _chance ??= new LookChance(room.Scene, vent.Name));
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        for (int at = _puffs.Count - 1; at >= 0; at--)
        {
            Puff puff = _puffs[at];
            puff.Age++;
            (puff.SpeedX, puff.SpeedY) = (puff.SpeedX * Keeps, puff.SpeedY * Keeps - Rises);
            (puff.X, puff.Y) = (puff.X + puff.SpeedX, puff.Y + puff.SpeedY);
            Vector2 place = ShownAt(room, vent, puff.X, puff.Y);
            if (puff.Age < puff.Lasts && place.X >= shown.Left - Margin && place.X < shown.Right + Margin && place.Y >= shown.Top - Margin && place.Y < shown.Bottom + Margin)
                _puffs[at] = puff;
            else
                _puffs.RemoveAt(at);
        }
    }

    /// <summary>Throws an update's puffs from across the mouth of a vent at <paramref name="mouth"/>, each leaving the way it points, <paramref name="way"/>, within its spread.</summary>
    private void Throw(PixelPosition mouth, Vector2 way, LookChance chance)
    {
        for (int thrown = 0; thrown < PuffsAnUpdate; thrown++)
        {
            double side = Between(-MouthReach, MouthReach), along = Between(-MouthDepth, MouthDepth);
            (double sin, double cos) = Math.SinCos(Between(-Spread, Spread));
            double speed = Between(SlowestOut, FastestOut);
            _puffs.Add(new Puff
            {
                X = mouth.X.ToNumber() - way.Y * side + way.X * along, Y = mouth.Y.ToNumber() + way.X * side + way.Y * along,
                SpeedX = (way.X * cos - way.Y * sin) * speed, SpeedY = (way.X * sin + way.Y * cos) * speed,
                Lasts = FewestLasts + chance.Below(MostLasts - FewestLasts + 1), Size = SmallestPuff + chance.Below(LargestPuff - SmallestPuff + 1),
                Sway = Between(0, MostWaver), Phase = Between(0, 2 * Math.PI),
            });
        }

        double Between(double least, double most) => least + chance.Next() * (most - least);
    }

    /// <summary>Where in the room a puff at <paramref name="x"/>, <paramref name="y"/> is shown, to the whole pixel: where it is, or where the room's turn puts it while its vent is shown turned (<see cref="Room.ShownTurn"/>).</summary>
    internal static Vector2 ShownAt(Room room, Objects.SteamVent vent, double x, double y)
    {
        PixelPosition place = PixelPosition.FromWhole((int)Math.Floor(x), (int)Math.Floor(y));
        if (room.ShownTurn is { } turn && turn.Turns(vent))
            place = turn.Turned(place);
        return new Vector2(place.X.Whole, place.Y.Whole);
    }

    /// <summary>Draws each puff on whole pixels where its waver has it, as wide as it has swollen, as thin as it has come to.</summary>
    private void DrawPuffs()
    {
        if (_vent is not { } vent || _room is not { } room)
            return;
        // The puffs are kept in the room's pixels, as the vent is, and drawn from where the vent is shown in it.
        Vector2 stands = ((Node2D)vent).Position + Position;
        foreach (Puff puff in _puffs)
        {
            int step = Math.Min(puff.Age / Holds, Steps - 1), left = puff.Lasts - puff.Age;
            float alpha = Steam.A * (Steps - step) / Steps;
            if (left < GoesOutOver)
                alpha *= MathF.Ceiling(left / (float)GoesOutOver * 4) / 4;
            int size = puff.Size + (int)(Swells * puff.Age);
            Vector2 middle = ShownAt(room, vent, puff.X + Math.Sin(puff.Age * WaverEachUpdate + puff.Phase) * puff.Sway, puff.Y);
            _jet.DrawRect(new Rect2(middle - new Vector2(size / 2, size / 2) - stands, size, size), Steam with { A = alpha });
        }
    }
}
