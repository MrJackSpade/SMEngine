namespace Engine.Actors.Components;

/// <summary>
/// A fade of something shown from one level of solidity to another over the steps of a count its owner keeps: at
/// <see cref="FirstStep"/> it has moved the first part of the way and at <see cref="LastStep"/> it is there. The owner
/// counts, on whatever updates it fades on, and shows the level (<see cref="ActorVisual.ShowSolid"/>,
/// <see cref="VisualGroup.ShowSolid"/>); nothing of play reads it.
/// </summary>
/// <param name="From">How solid it is as the fade begins, from nothing (0) to wholly (1).</param>
/// <param name="To">How solid it is when the fade is over.</param>
/// <param name="FirstStep">The step of the count on which it first moves.</param>
/// <param name="LastStep">The step on which it reaches its end. A fade whose last step is before its first has no way to go: it is at its end once the count is past that step, and at its start until then.</param>
public readonly record struct VisualFade(float From, float To, int FirstStep, int LastStep)
{
    /// <summary>How solid it is at <paramref name="step"/> of the count.</summary>
    public float LevelAt(int step)
    {
        int parts = LastStep - FirstStep + 1;
        float share = parts < 1 ? (step > LastStep ? 1 : 0) : (float)Math.Clamp(step - FirstStep + 1, 0, parts) / parts;
        return From + (To - From) * share;
    }
}
