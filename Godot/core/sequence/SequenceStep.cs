namespace Engine.Core;

/// <summary>
/// One step of a <see cref="Sequence"/>: something that goes on for some updates and says when it is over. It is
/// played once an update while it is the sequence's step.
/// </summary>
public abstract class SequenceStep
{
    /// <summary>Called once, on the update the step becomes the sequence's, before it is first played.</summary>
    public virtual void Begin()
    {
    }

    /// <summary>Plays one update of the step and says how it stands after it.</summary>
    public abstract StepState Play();
}

/// <summary>How a <see cref="SequenceStep"/> stands after an update of it is played.</summary>
public enum StepState
{
    /// <summary>It took the update and goes on.</summary>
    Going,

    /// <summary>It took the update and is over: the step after it begins on the next update.</summary>
    Over,

    /// <summary>It is over and took none of the update: the step after it begins on this same update.</summary>
    Passed,
}
