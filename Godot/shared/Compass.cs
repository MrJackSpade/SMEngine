namespace Engine.Shared;

/// <summary>
/// The eight ways something may point or move in the room, in their order clockwise from rightward as the screen
/// shows them (<see cref="Heading.NearestOfEight"/>, <see cref="Heading.Of(Compass)"/>).
/// </summary>
public enum Compass
{
    /// <summary>Rightward.</summary>
    Right,

    /// <summary>Down and right.</summary>
    DownRight,

    /// <summary>Downward.</summary>
    Down,

    /// <summary>Down and left.</summary>
    DownLeft,

    /// <summary>Leftward.</summary>
    Left,

    /// <summary>Up and left.</summary>
    UpLeft,

    /// <summary>Upward.</summary>
    Up,

    /// <summary>Up and right.</summary>
    UpRight,
}
