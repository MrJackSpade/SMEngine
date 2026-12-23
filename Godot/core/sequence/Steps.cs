using Engine.Actors.Components;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Engine.Core;

/// <summary>The steps a <see cref="Sequence"/> is commonly made of.</summary>
public static class Steps
{
    /// <summary>Waits <paramref name="updates"/> updates; none passes at once.</summary>
    public static SequenceStep Wait(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        int left = 0;
        return new Step(() => left = updates, () => left <= 0 ? StepState.Passed : --left == 0 ? StepState.Over : StepState.Going);
    }

    /// <summary>
    /// Waits until <paramref name="holds"/> says so, asked as each update of it begins: the step after begins on the
    /// update it first holds.
    /// </summary>
    public static SequenceStep Until(Func<bool> holds)
    {
        ArgumentNullException.ThrowIfNull(holds);
        return new Step(null, () => holds() ? StepState.Passed : StepState.Going);
    }

    /// <summary>Does <paramref name="what"/> and passes at once.</summary>
    public static SequenceStep Do(Action what)
    {
        ArgumentNullException.ThrowIfNull(what);
        return new Step(null, () =>
        {
            what();
            return StepState.Passed;
        });
    }

    /// <summary>
    /// Goes on for <paramref name="updates"/> updates, calling <paramref name="each"/> on each with how many of them
    /// have been played, that one counted, and how many there are: the shape of anything that changes steadily.
    /// </summary>
    public static SequenceStep Over(int updates, Action<int, int> each)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(updates);
        ArgumentNullException.ThrowIfNull(each);
        int played = 0;
        return new Step(() => played = 0, () =>
        {
            each(++played, updates);
            return played >= updates ? StepState.Over : StepState.Going;
        });
    }

    /// <summary>
    /// Fades a level from <paramref name="from"/> to <paramref name="to"/> in <paramref name="updates"/> even steps,
    /// giving each to <paramref name="show"/>: the last update gives <paramref name="to"/> itself.
    /// </summary>
    public static SequenceStep Fade(Action<float> show, float from, float to, int updates)
    {
        ArgumentNullException.ThrowIfNull(show);
        return Over(updates, (played, of) => show(played == of ? to : from + ((to - from) * played / of)));
    }

    /// <summary>
    /// Moves something in a straight line to <paramref name="to"/> at <paramref name="speed"/> an update, read through
    /// <paramref name="where"/> and put through <paramref name="put"/>; the update that would carry it past puts it there.
    /// </summary>
    public static SequenceStep MoveTo(Func<PixelPosition> where, Action<PixelPosition> put, PixelPosition to, Pixels speed)
    {
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(put);
        return new Step(null, () =>
        {
            PixelPosition at = where();
            if (at == to)
                return StepState.Passed;
            PixelOffset left = to - at;
            PixelOffset by = Heading.Of(left).Velocity(speed).OverOneUpdate;
            if (left.X.Abs() <= by.X.Abs() && left.Y.Abs() <= by.Y.Abs())
            {
                put(to);
                return StepState.Over;
            }

            put(at + by);
            return StepState.Going;
        });
    }

    /// <summary>
    /// Plays <paramref name="timeline"/> on <paramref name="player"/> from its start until it reaches
    /// <paramref name="cue"/>, or to its end where the cue is empty or never comes; each cue reached is given to
    /// <paramref name="onCue"/>.
    /// </summary>
    public static SequenceStep PlayToCue(TimelinePlayer player, FrameTimeline timeline, string cue = "", Action<string>? onCue = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(timeline);
        return new Step(() => player.Play(timeline), () =>
        {
            bool reached = false;
            foreach (string given in player.Step())
            {
                onCue?.Invoke(given);
                reached |= cue.Length > 0 && given == cue;
            }

            return reached || player.IsOver ? StepState.Over : StepState.Going;
        });
    }

    /// <summary>Tells the thing at <paramref name="target"/>, from <paramref name="teller"/>, the word <paramref name="word"/>, and passes at once.</summary>
    public static SequenceStep Tell(Node teller, NodePath target, string word) => Do(() => teller.Tell(target, word));

    /// <summary>Asks for a sound and passes at once.</summary>
    public static SequenceStep Sound(SoundRequests sounds, string sound, string channel = "") => Do(() => sounds.Request(sound, channel));

    /// <summary>Asks for music, to play after <paramref name="wait"/> turns of the music's queue, and passes at once.</summary>
    public static SequenceStep Music(SoundRequests sounds, string music, int wait = 0) => Do(() => sounds.RequestMusic(music, wait));

    /// <summary>Plays a change to <paramref name="room"/>'s blocks from its start to its end, a step of it each update.</summary>
    public static SequenceStep Patches(Room room, PatchSequence patches)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(patches);
        PatchSequence playing = patches;
        return new Step(() => playing = patches.FromStart(), () =>
        {
            if (playing.IsOver)
                return StepState.Passed;
            playing.Step(room);
            return playing.IsOver ? StepState.Over : StepState.Going;
        });
    }

    /// <summary>
    /// Plays colour steps that do not go round from their first to the end of their last, asking
    /// <paramref name="sounds"/> for each step's sound where it is given.
    /// </summary>
    public static SequenceStep Colours(ColourSteps colours, SoundRequests? sounds = null)
    {
        ArgumentNullException.ThrowIfNull(colours);
        return new Step(() => colours.Stop(), () =>
        {
            string sound = colours.Step();
            if (sound.Length > 0)
                sounds?.Request(sound);
            return colours.HasPlayedThrough ? StepState.Over : StepState.Going;
        });
    }

    /// <summary>
    /// Plays steps side by side, each once an update in the order given, until every one is over. A step that is over
    /// is played no more while the others go on.
    /// </summary>
    public static SequenceStep Together(params SequenceStep[] steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        bool[] over = new bool[steps.Length];
        return new Step(
            () =>
            {
                Array.Clear(over);
                foreach (SequenceStep step in steps)
                    step.Begin();
            },
            () =>
            {
                bool tookUpdate = false;
                for (int index = 0; index < steps.Length; index++)
                {
                    if (over[index])
                        continue;
                    StepState state = steps[index].Play();
                    tookUpdate |= state != StepState.Passed;
                    over[index] = state != StepState.Going;
                }

                if (Array.IndexOf(over, false) >= 0)
                    return StepState.Going;
                return tookUpdate ? StepState.Over : StepState.Passed;
            });
    }

    /// <summary>A step made of what it does as it begins and what it does each update.</summary>
    private sealed class Step(Action? begin, Func<StepState> play) : SequenceStep
    {
        public override void Begin() => begin?.Invoke();

        public override StepState Play() => play();
    }
}
