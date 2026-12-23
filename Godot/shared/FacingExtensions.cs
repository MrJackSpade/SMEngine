namespace Engine.Shared;

/// <summary>What can be asked of a <see cref="Facing"/>.</summary>
public static class FacingExtensions
{
    /// <summary>The other way.</summary>
    /// <param name="facing">The way turned from.</param>
    public static Facing Opposite(this Facing facing) => facing switch
    {
        Facing.Left => Facing.Right,
        Facing.Right => Facing.Left,
        _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "Not a facing."),
    };

    /// <summary>A distance taken this way: unchanged rightward, reversed leftward.</summary>
    /// <param name="facing">The way it is taken.</param>
    /// <param name="distance">The distance forward; less than nothing for backward.</param>
    /// <returns>The distance across the room, rightward more than nothing.</returns>
    public static Pixels Toward(this Facing facing, Pixels distance) => facing switch
    {
        Facing.Left => -distance,
        Facing.Right => distance,
        _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "Not a facing."),
    };

    /// <summary>The word a timeline or a data file names this way by: "left" or "right".</summary>
    public static string Word(this Facing facing) => facing switch
    {
        Facing.Left => "left",
        Facing.Right => "right",
        _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "Not a facing."),
    };

    /// <summary>The name of the one of <paramref name="timeline"/>'s two that is for this way: it with "_left" or "_right" after.</summary>
    public static string Sided(this Facing facing, string timeline) => $"{timeline}_{facing.Word()}";
}
