namespace Engine.Looks;

/// <summary>A look that is told signals and cues (#5311), after the update they happened in.</summary>
public interface IToldLook : ILook
{
    /// <summary>Whether it answers any signal or any cue: one that answers none is told nothing, and nothing is worked out for it.</summary>
    bool Listens { get; }

    /// <summary>It is told <paramref name="signal"/>.</summary>
    /// <param name="signal">What happened, where in the room, and what is said of it.</param>
    void Tell(LookSignal signal);
}
