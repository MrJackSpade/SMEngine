namespace Engine.Actors;

/// <summary>
/// A place in one of an enemy's timelines, to pick it up from again: the timeline's name, the step, and how many of
/// that step's cues are already behind it.
/// </summary>
/// <param name="Name">The timeline, by its name among the enemy's own.</param>
/// <param name="Step">The step to pick it up at, counted from 0.</param>
/// <param name="CuesPassed">How many of that step's cues, from its first, do not come again.</param>
public readonly record struct TimelineMark(string Name, int Step, int CuesPassed);
