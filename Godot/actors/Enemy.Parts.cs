using Engine.Actors.Components;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// An enemy's named parts: each a timeline of its own beside the body's, shown on the visual of the part's name. A
/// head, an arm and a tail that each move by themselves are three parts of one enemy.
/// </summary>
/// <remarks>
/// A part is begun on a timeline (<see cref="PlayPart"/>) and moved on by the enemy on its own turn, where in its
/// behaviour it means to (<see cref="StepParts"/>, <see cref="StepPart"/>): the parts' cues come then, in the order the
/// parts were first begun. A cue of "sound:" and a sound's name asks for that sound, as the body's does; any other is the
/// enemy's own (<see cref="OnPartCue"/>). A cue that begins a part on another timeline leaves the rest of the step's
/// cues to come, unless it drops them (<see cref="DropPartCuesLeft"/>), and the timeline it began first moves on at the
/// part's next step.
/// <para>Stepped from its behaviour, a part stands still on a turn a hurt or a freeze holds the behaviour off, as the
/// behaviour does; an enemy whose parts go on through one steps them where it answers that turn
/// (<see cref="WhileHurt"/>, <see cref="WhileFrozen"/>). A step with no picture shows none, as the body's does.</para>
/// </remarks>
public abstract partial class Enemy
{
    /// <summary>Each part's player, by the part's name, in the order the parts were first begun.</summary>
    private readonly Dictionary<string, TimelinePlayer> _parts = new(StringComparer.Ordinal);

    /// <summary>The name of the timeline each part plays.</summary>
    private readonly Dictionary<string, string> _partPlaying = new(StringComparer.Ordinal);

    /// <summary>The names of the parts playing, in the order they were first begun.</summary>
    protected virtual IReadOnlyCollection<string> PartsPlaying => _parts.Keys;

    /// <summary>The name of the timeline the part <paramref name="part"/> plays; empty for a part that plays none.</summary>
    /// <param name="part">The part's name.</param>
    /// <returns>The timeline's name; empty for a part that plays none.</returns>
    protected virtual string PartPlaying(string part) => _partPlaying.GetValueOrDefault(part, "");

    /// <summary>Whether the part <paramref name="part"/> has played its timeline to its end; a part that plays none has.</summary>
    /// <param name="part">The part's name.</param>
    /// <returns>True once its timeline has ended, and for a part that plays none.</returns>
    protected virtual bool PartIsOver(string part) => !_parts.TryGetValue(part, out TimelinePlayer? player) || player.IsOver;

    /// <summary>Whether the part <paramref name="part"/> has just begun a step, no update having fallen in it yet (<see cref="TimelinePlayer.IsAtStepStart"/>).</summary>
    /// <param name="part">The part's name.</param>
    /// <returns>True where it has; false for a part not played.</returns>
    protected virtual bool PartBeganStep(string part) => _parts.TryGetValue(part, out TimelinePlayer? player) && player.IsAtStepStart;

    /// <summary>The step the part <paramref name="part"/> shows now; null for a part that plays nothing.</summary>
    /// <param name="part">The part's name.</param>
    /// <returns>The step it shows; none for a part that plays nothing.</returns>
    protected virtual TimelineStep? PartShown(string part) => _parts.TryGetValue(part, out TimelinePlayer? player) ? player.Shown : null;

    /// <summary>
    /// Begins the part <paramref name="part"/> on the timeline named <paramref name="timeline"/>, from its start. Naming
    /// the one it plays changes nothing unless <paramref name="restart"/> is asked for. Nothing is shown until the part
    /// is next stepped or shown.
    /// </summary>
    /// <param name="part">The part's name, which its visual has too.</param>
    /// <param name="timeline">The timeline, by its name in the enemy's data.</param>
    /// <param name="restart">Whether to begin it again where the part is on it already.</param>
    protected virtual void PlayPart(string part, string timeline, bool restart = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(part);
        FrameTimeline wanted = Timelines.Get(timeline);
        if (!restart && _parts.TryGetValue(part, out TimelinePlayer? player) && player.Timeline == wanted)
            return;
        _parts[part] = new TimelinePlayer(wanted);
        _partPlaying[part] = timeline;
        OnPartPlayed(part, timeline);
    }

    /// <summary>
    /// Has the part <paramref name="part"/> go on from step <paramref name="fromStep"/> of the timeline named
    /// <paramref name="timeline"/> once what it shows has been held <paramref name="updates"/> more updates
    /// (<see cref="TimelinePlayer.FollowAfterHolding(FrameTimeline, int, int)"/>).
    /// </summary>
    /// <param name="part">The part's name, which must be playing.</param>
    /// <param name="timeline">The timeline, by its name in the enemy's data.</param>
    /// <param name="updates">How many updates what it shows is held, at least 1.</param>
    /// <param name="fromStep">The step it goes on from; the number of the timeline's steps for none.</param>
    /// <exception cref="InvalidOperationException">The part plays nothing.</exception>
    protected virtual void FollowPartAfterHolding(string part, string timeline, int updates, int fromStep)
    {
        TimelinePlayer player = _parts.TryGetValue(part, out TimelinePlayer? playing) ? playing
            : throw new InvalidOperationException($"The enemy \"{Name}\" has no part \"{part}\" playing to hold.");
        player.FollowAfterHolding(Timelines.Get(timeline), updates, fromStep);
        _partPlaying[part] = timeline;
    }

    /// <summary>The picture of the step after the one the part <paramref name="part"/> is on, or its loop's first; null where none follows or it plays nothing.</summary>
    /// <param name="part">The part's name.</param>
    /// <returns>The picture's path.</returns>
    protected virtual string? PartNextPicture(string part)
    {
        if (!_parts.TryGetValue(part, out TimelinePlayer? player) || player.IsOver)
            return null;
        IReadOnlyList<TimelineStep> steps = player.Timeline.Steps;
        int next = player.StepIndex + 1;
        return next < steps.Count ? steps[next].Picture : player.Timeline.LoopsTo is int loop ? steps[loop].Picture : null;
    }

    /// <summary>Called as a part is begun on a timeline (<see cref="PlayPart"/>), for what an enemy settles with it.</summary>
    /// <param name="part">The part's name.</param>
    /// <param name="timeline">The name of the timeline it was begun on.</param>
    protected virtual void OnPartPlayed(string part, string timeline)
    {
    }

    /// <summary>Stops the part <paramref name="part"/>: it plays nothing, and its visual stays as it was last shown.</summary>
    /// <param name="part">The part's name.</param>
    protected virtual void StopPart(string part)
    {
        _parts.Remove(part);
        _partPlaying.Remove(part);
    }

    /// <summary>
    /// Moves every part's timeline on by one update, in the order the parts were first begun, each one's cues acted on
    /// as they come; and then shows every part as it now plays.
    /// </summary>
    protected virtual void StepParts()
    {
        foreach (string part in _parts.Keys.ToList())
            AdvancePart(part);
        ShowParts();
    }

    /// <summary>Moves the timeline of the part <paramref name="part"/> on by one update, its cues acted on, and shows the part as it now plays.</summary>
    /// <param name="part">The part's name.</param>
    protected virtual void StepPart(string part)
    {
        AdvancePart(part);
        ShowPart(part);
    }

    /// <summary>
    /// Moves the timeline of the part <paramref name="part"/> on by one update and acts on its cues, showing nothing:
    /// for an enemy that shows its parts in its own time. Gives the step the timeline it moved on is at, which a cue
    /// may since have replaced with another; null for a part that plays nothing.
    /// </summary>
    /// <param name="part">The part's name.</param>
    /// <returns>The step it has come to; none for a part that plays nothing.</returns>
    protected virtual TimelineStep? AdvancePart(string part)
    {
        if (!_parts.TryGetValue(part, out TimelinePlayer? player))
            return null;
        _partCuesDropped = false;
        foreach (string cue in player.Step())
        {
            if (_partCuesDropped)
                break;
            if (cue.StartsWith("sound:", StringComparison.Ordinal))
                Sound(cue["sound:".Length..]);
            else
                OnPartCue(part, cue);
        }

        return player.Shown;
    }

    /// <summary>
    /// Drops the cues left of the step a part is being moved on through: called from a cue of the part's own
    /// (<see cref="OnPartCue"/>), none of those after it in its step come.
    /// </summary>
    protected virtual void DropPartCuesLeft() => _partCuesDropped = true;

    /// <summary>Whether the cues left of the step a part is being moved on through are dropped.</summary>
    private bool _partCuesDropped;

    /// <summary>
    /// Called for each cue a part's timeline reaches that is the enemy's own. Unless the enemy says otherwise it is
    /// acted on as a cue of the body's (<see cref="OnCue"/>).
    /// </summary>
    /// <param name="part">The part whose timeline reached it.</param>
    /// <param name="cue">The cue, as the timeline's step writes it.</param>
    protected virtual void OnPartCue(string part, string cue) => OnCue(cue);

    /// <summary>Shows every part as it now plays, each on its visual.</summary>
    protected virtual void ShowParts()
    {
        foreach (string part in _parts.Keys)
            ShowPart(part);
    }

    /// <summary>Shows the part <paramref name="part"/> as it now plays, on its visual; nothing for a part that plays nothing.</summary>
    /// <param name="part">The part's name.</param>
    protected virtual void ShowPart(string part)
    {
        if (_parts.TryGetValue(part, out TimelinePlayer? player))
            ShowPart(part, player.Shown);
    }

    /// <summary>Shows <paramref name="step"/> on the visual of the part <paramref name="part"/>, where it has one.</summary>
    /// <param name="part">The part's name.</param>
    /// <param name="step">The step of its timeline to show.</param>
    [ModName("show_part_step")]
    protected virtual void ShowPart(string part, TimelineStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (PartVisual(part) is { } visual)
            ShowPartOn(visual, part, step);
    }

    /// <summary>The visual the part <paramref name="part"/> is shown on: its child of the part's name, unless the enemy keeps its parts elsewhere. Null where it has none.</summary>
    /// <param name="part">The part's name.</param>
    /// <returns>The visual it is shown on; none for a part that has none.</returns>
    protected virtual ActorVisual? PartVisual(string part) => GetNodeOrNull<ActorVisual>(part);

    /// <summary>Shows a part's step on its visual: as the step is, unless the enemy shows its parts another way, in other colours say.</summary>
    /// <param name="visual">The visual the part is shown on.</param>
    /// <param name="part">The part's name.</param>
    /// <param name="step">The step of its timeline to show.</param>
    protected virtual void ShowPartOn(ActorVisual visual, string part, TimelineStep step) => visual.Show(step);
}
