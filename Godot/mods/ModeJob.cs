using Engine.Scripting;

namespace Engine.Mods;

/// <summary>
/// Work a way to play's code has done off the game's own thread (#5242, <c>mode:run_job</c>), as its code is given it: it says
/// when it is done and what it gave (<see cref="ModeJobWork"/>).
/// </summary>
[ModKind("job")]
[ModOverridable]
public partial class ModeJob : ModeJobWork
{
    /// <summary>Runs <paramref name="function"/> of the code of <paramref name="things"/> with <paramref name="worker"/> and then <paramref name="given"/>.</summary>
    /// <param name="things">The way to play's own code and the source of its files, from which the job's state is made anew.</param>
    /// <param name="function">One its file returns by name, as that is how the job's state finds it again.</param>
    /// <param name="given">What the function is given after the worker, in order: plain values and tables of them.</param>
    /// <param name="worker">What it is given first, by which it reads the content, the world and its own time.</param>
    /// <exception cref="ArgumentException">A value given holds one of the game's things, which the job's state knows nothing of.</exception>
    public ModeJob(ModThings things, ModValue function, IReadOnlyList<ModValue> given, IJobWorker worker)
        : base(things, function, given, worker)
    {
    }

    /// <summary>Whether it is done: its function has given its result, or failed.</summary>
    /// <returns>Whether it is done.</returns>
    protected virtual bool IsDone() => IsOver;

    /// <summary>What its function gave, once it is done; where it failed, it fails here as it did.</summary>
    /// <returns>The first value its function gave; nil for none.</returns>
    protected virtual ModValue Result() => Outcome();
}
