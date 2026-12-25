using Engine.Actors.Components;
using Engine.Actors.Movement;
using Engine.Collision;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A harmless animal that moves by its own behaviour. It cannot be hurt and hurts nothing. A particular creature
/// supplies only its behaviour; the base shows the timelines its data names, passes it their cues, and moves it
/// through terrain.
/// </summary>
[ModKind("creature")]
[ModOverridable]
public abstract partial class Creature : RoomObject, IMoves
{
    /// <summary>The speed it is moving at, an update.</summary>
    public virtual PixelVelocity Velocity { get; set; }

    /// <summary>The way it faces.</summary>
    public virtual Facing Facing { get; set; }

    /// <summary>Its body collider, by which it is moved among the room's blocks.</summary>
    public virtual Collider MovingBody =>
        EntityNode.ColliderOf(this, ColliderRole.Body) ?? throw new InvalidOperationException($"The creature \"{Name}\" has no body collider.");

    /// <inheritdoc/>
    /// <remarks>A creature glows faintly as an enemy does, though it is none (the owner's, 2026-12-03, #4395).</remarks>
    protected override bool GlowsFaintly => true;

    /// <summary>The timelines its data names.</summary>
    public virtual TimelineSet Timelines { get; private set; } = TimelineSet.None;

    /// <summary>The name of the timeline it is showing.</summary>
    protected virtual string Playing { get; private set; } = "";

    /// <inheritdoc/>
    protected override void ReadValues(ContentLibrary content)
    {
        base.ReadValues(content);
        Timelines = TimelineSet.From(DataFile, Values.Timelines);
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        Behave();
        StepAnimation();
    }

    /// <summary>This creature's own behaviour for one update.</summary>
    protected abstract void Behave();

    /// <summary>
    /// Called for each cue its timeline reaches that is its own. The base acts on one itself: "sound:" and a sound's
    /// name asks for that sound.
    /// </summary>
    /// <param name="cue">The cue, as the timeline's step writes it.</param>
    protected virtual void OnCue(string cue)
    {
        if (!TakesAnyCue)
            throw Actors.Cue.Unknown(cue, $"The creature \"{Name}\"");
    }

    /// <summary>
    /// Whether a cue it does not act on is no error: so for a kind whose cues are for code the engine cannot read, as
    /// a mod's object's are. For every other kind a cue nothing acts on is a mistake in its data, and stops the game.
    /// </summary>
    protected virtual bool TakesAnyCue => this is IModded;

    /// <summary>Shows the timeline named <paramref name="name"/> from its start. Naming the one showing changes nothing unless <paramref name="restart"/> is asked for.</summary>
    /// <param name="name">The timeline, by its name among the definition's <c>timelines</c>.</param>
    /// <param name="restart">Whether it begins again where it is the one showing already; it goes on when not given.</param>
    protected virtual void Play(string name, bool restart = false)
    {
        if (name == Playing && !restart && ShownLook is not null)
            return;
        Playing = name;
        ShowLook(Timelines.Get(name));
    }

    /// <summary>Whether its timeline is held where it is rather than moving on each update, as an enemy's may be.</summary>
    protected virtual bool HoldsTimeline { get; set; }

    /// <summary>
    /// Ends the step of its timeline it is on, whatever time the step had left (<see cref="TimelinePlayer.EndStep"/>):
    /// what it shows stays, and its timeline's next update is the first of what follows.
    /// </summary>
    protected virtual void EndTimelineStep() => ShownLook?.EndStep();

    /// <summary>
    /// Shows the timeline named <paramref name="name"/> from its start once the step showing has had its time: the
    /// picture showing stays out its updates, none of the cues left of the timeline it leaves come, and the new
    /// timeline's first cues come as its first step begins. It is the timeline playing from now.
    /// </summary>
    /// <param name="name">The timeline's name in its data.</param>
    /// <exception cref="InvalidOperationException">It shows no timeline for another to follow.</exception>
    protected virtual void PlayAfterStep(string name)
    {
        TimelinePlayer playing = ShownLook ?? throw new InvalidOperationException($"The creature \"{Name}\" shows no timeline for \"{name}\" to follow.");
        Playing = name;
        playing.FollowWith(Timelines.Get(name));
    }

    /// <summary>
    /// Shows the timeline named <paramref name="name"/> from its start once the picture showing has been held
    /// <paramref name="updates"/> more updates, whatever time its step had left: none of the cues left of the
    /// timeline it leaves come. It is the timeline playing from now.
    /// </summary>
    /// <param name="name">The timeline's name in its data.</param>
    /// <param name="updates">How many updates the picture showing is held for.</param>
    /// <exception cref="InvalidOperationException">It shows no timeline for another to follow.</exception>
    protected virtual void PlayAfterHolding(string name, int updates)
    {
        TimelinePlayer playing = ShownLook ?? throw new InvalidOperationException($"The creature \"{Name}\" shows no timeline for \"{name}\" to follow.");
        Playing = name;
        playing.FollowAfterHolding(Timelines.Get(name), updates);
    }

    /// <summary>Moves it across by <paramref name="distance"/>, leftward when less than nothing, and says what stopped it.</summary>
    /// <param name="distance">How far, in pixels; less than nothing for leftward.</param>
    /// <param name="slopes">How it meets sloped ground.</param>
    /// <returns>How far it went, and what stopped it.</returns>
    protected virtual MoveResult MoveAcrossBy(Pixels distance, SlopeTreatment slopes = SlopeTreatment.Wall) =>
        Room.Mover.MoveAcross(MovingBody, distance, MoveOptions.AmongBlocks with { Slopes = slopes });

    /// <summary>Moves it down by <paramref name="distance"/>, upward when less than nothing, and says what stopped it.</summary>
    /// <param name="distance">How far, in pixels; less than nothing for upward.</param>
    /// <param name="slopes">How it meets sloped ground.</param>
    /// <returns>How far it went, and what stopped it.</returns>
    protected virtual MoveResult MoveDownBy(Pixels distance, SlopeTreatment slopes = SlopeTreatment.Wall) =>
        Room.Mover.MoveDown(MovingBody, distance, MoveOptions.AmongBlocks with { Slopes = slopes });

    /// <summary>Whether it stands on the room's blocks.</summary>
    protected virtual bool IsOnGround => Room.Mover.IsOnGround(MovingBody, MoveOptions.AmongBlocks);

    /// <summary>Moves its timeline on by one update and acts on the cues it reaches.</summary>
    protected virtual void StepAnimation()
    {
        if (ShownLook is not { } playing || HoldsTimeline)
            return;
        foreach (string cue in playing.Step())
        {
            if (cue.StartsWith("sound:", StringComparison.Ordinal))
                Sound(cue["sound:".Length..]);
            else
                OnCue(cue);

            // A cue that started another timeline ends this one's turn.
            if (ShownLook != playing)
                return;
        }

        ShowLookNow();
    }
}
