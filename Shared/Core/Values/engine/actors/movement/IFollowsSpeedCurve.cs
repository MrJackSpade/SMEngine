namespace Engine.Values;

/// <summary>
/// The values of a thing that moves by a curve of speeds (<see cref="SpeedCurveData"/>): the curve's data file. Several
/// things may name the same one.
/// </summary>
public interface IFollowsSpeedCurve
{
    /// <summary>The data file of the curve of speeds it moves by.</summary>
    string SpeedCurveFile { get; set; }
}
