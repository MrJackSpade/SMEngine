using Engine.Shared;

namespace Engine.Shared;

/// <summary>What can be asked of an <see cref="Aim"/>.</summary>
public static class AimExtensions
{
    /// <summary>The word a timeline or a data file names this aim by: "forward", "diagonal_up", "up", "diagonal_down" or "down".</summary>
    /// <param name="aim">The aim.</param>
    public static string Word(this Aim aim) => aim switch
    {
        Aim.Forward => "forward",
        Aim.DiagonalUp => "diagonal_up",
        Aim.Up => "up",
        Aim.DiagonalDown => "diagonal_down",
        Aim.Down => "down",
        _ => throw new ArgumentOutOfRangeException(nameof(aim), aim, "Not an aim."),
    };
}
