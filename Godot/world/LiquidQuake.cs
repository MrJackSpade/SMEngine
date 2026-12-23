using Godot;

namespace Engine.World;

/// <summary>
/// The quake of a liquid astir: on every update the room's liquid, where it is one of those named, waited to move or
/// moved, the room's shake is kept going and, unless the room's quakes are silent, the quake's rumble is heard in its
/// own rhythm, which a game gives (<see cref="NewRumble"/>).
/// </summary>
/// <remarks>
/// The rumble counts with the liquid's moves as each update opens: through a door's passage too, though nothing is
/// heard there, and not while the room is held still.
/// </remarks>
public abstract partial class LiquidQuake : RoomSequence, IOpeningStep
{
    /// <summary>The liquids that quake, by their types' names.</summary>
    [Export]
    public string[] Liquids { get; set; } = [];

    /// <summary>The rumble, by name.</summary>
    [Export]
    public string Sound { get; set; } = "";

    /// <summary>Whether the room's quakes are silent: it shakes, and no rumble is heard.</summary>
    [Export]
    public bool Silent { get; set; }

    /// <summary>How hard the room shakes, across.</summary>
    [Export]
    public int ShakeStrength { get; set; } = 2;

    /// <summary>The updates of shaking each such update keeps to come at the least: a power of two.</summary>
    [Export]
    public int ShakeAtLeast { get; set; } = 32;

    /// <summary>The rumble's rhythm, begun again each time the room is set up; made as the room first is.</summary>
    private QuakeRumble? _rumble;

    /// <summary>The rhythm the rumble is heard in.</summary>
    protected abstract QuakeRumble NewRumble();

    /// <summary>Where, in the number chance last gave, the digits lie that lengthen a wait of the rumble's (<see cref="QuakeRumble.Step"/>).</summary>
    protected virtual int ChanceAt => 0;

    /// <inheritdoc/>
    protected override void OnStarted() => (_rumble ??= NewRumble()).StartOver();

    /// <inheritdoc/>
    public void StepOpening(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (!Silent && Sound.Length > 0 && Quakes(room))
            (_rumble ??= NewRumble()).Step(room, Sound, ChanceAt);
    }

    /// <inheritdoc/>
    protected override bool Play(Room room, int elapsed)
    {
        if (Quakes(room))
            room.SustainShake(ShakeStrength, ShakeAtLeast, ShakeWay.Across, ShakeReach.Everything);
        return false;
    }

    /// <summary>Whether the room's liquid is one that quakes and waited to move or moved on its last move.</summary>
    /// <param name="room">The room; one with no liquid does not quake.</param>
    private bool Quakes(Room room) => room.Liquid is { IsAstir: true } liquid && Liquids.Contains(liquid.Type.Name);
}
