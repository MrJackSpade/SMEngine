namespace Engine.Looks;

/// <summary>A look that moves with the look clock (#5311): stepped once for each update of it, after the update has been played.</summary>
public interface ISteppedLook : ILook
{
    /// <summary>One update of the look clock has been played, in the room whose terrain is <paramref name="terrain"/>.</summary>
    /// <param name="terrain">The terrain, as the update left it.</param>
    void Step(World.Terrain terrain);
}
