using Engine.Input;
using Engine.World;

namespace Engine.Core;

/// <summary>
/// A demo: play in a room, with the buttons pressed by a recording. The screen is black for a number of updates while
/// its room is made ready; play is shown for one update and then for as many as the demo lasts, whatever the
/// recording's length; its last picture is held, nothing moving; and the screen is black again, on the last update of
/// which what follows does: the next demo of its set (<see cref="DemoSchedule"/>), or what the game has follow the
/// last. Anything pressed after its first update of play, or while its last picture is held, ends it there. It ends at
/// once when play leads anywhere a demo does not follow (<see cref="StaysTheDemo"/>).
/// </summary>
public abstract partial class DemoMode : PlayingMode
{
    /// <summary>The buttons the demo presses, one update's at a time; once they run out it presses nothing.</summary>
    private readonly RecordedInputSource _recording;

    /// <summary>The updates of play it lasts after its first, its last picture is held, and the screen is black before and after it.</summary>
    private readonly int _lasts, _holds, _loads, _leaves;

    /// <summary>The parts a demo goes through, in order.</summary>
    private enum Part
    {
        /// <summary>The screen is black while its room is made ready.</summary>
        Loading,

        /// <summary>Play is shown, pressed by the recording.</summary>
        Playing,

        /// <summary>Its last picture is held, nothing moving.</summary>
        Holding,

        /// <summary>The screen is black again, until what follows it does.</summary>
        Leaving,
    }

    /// <summary>The part it is in now.</summary>
    private Part _part;

    /// <summary>The updates left of the part it is in, but of its play.</summary>
    private int _left;

    /// <summary>The updates of play it has shown.</summary>
    private int _played;

    /// <summary>Whether a press ended it.</summary>
    private bool _cancelled;

    /// <summary>The demo that follows it in its set, chosen on the first black update after it; null after the last of a set.</summary>
    private string? _next;

    /// <summary>A demo that plays <paramref name="recording"/> in its room.</summary>
    /// <param name="entry">Where in the room the player starts.</param>
    /// <param name="recording">The room and the buttons pressed.</param>
    /// <param name="lastsUpdates">The updates of play shown after the first.</param>
    /// <param name="loadingUpdates">The updates the screen is black before play: the one its room is made ready on, and the rest after.</param>
    /// <param name="holdUpdates">The updates its last picture is held.</param>
    /// <param name="leavingUpdates">The updates the screen is black after it: those on which what follows is chosen, and the one it follows on.</param>
    protected DemoMode(RoomEntry entry, DemoRecording recording, int lastsUpdates, int loadingUpdates, int holdUpdates, int leavingUpdates)
        : base((recording ?? throw new ArgumentNullException(nameof(recording))).Room, entry)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(loadingUpdates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(holdUpdates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(leavingUpdates);
        _recording = new RecordedInputSource(recording);
        (_lasts, _loads, _holds, _leaves) = (lastsUpdates, loadingUpdates, holdUpdates, leavingUpdates);
        _left = loadingUpdates;
    }

    /// <inheritdoc/>
    /// <remarks>A demo is played by its recording: no controls are shown over it.</remarks>
    protected override bool PlayerPlays => false;

    /// <summary>On the first of its black updates: the player is given what the demo gives them and its room is set up.</summary>
    protected abstract void SetUp();

    /// <summary>Whether the demo goes on where its play hands over to <paramref name="next"/>, as through a door to the next room; anywhere else ends it.</summary>
    /// <param name="next">What an update of its play handed over to, other than itself.</param>
    protected virtual bool StaysTheDemo(GameMode next) => false;

    /// <summary>What follows the demo.</summary>
    /// <param name="cutShort">Whether a press, or play that led elsewhere, ended it, and not its own end.</param>
    /// <param name="next">Played out, the demo that follows it in its set; null after the last of a set, and when it was cut short.</param>
    protected abstract GameMode Over(bool cutShort, string? next);

    /// <inheritdoc/>
    protected override void Enter()
    {
        base.Enter();

        // The screen is black until its first update of play.
        Session.Darkness.Show(Session.Darkness.Levels);
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        switch (_part)
        {
            case Part.Loading:
                if (_left == _loads)
                    SetUp();
                if (--_left == 0)
                    _part = Part.Playing;
                return this;

            case Part.Playing:
                if (_played == 0)
                    Session.Darkness.Show(0);
                _played++;
                GameMode next = base.Step(Session.Schemes.IntentsOfRecorded(_recording.Next()));

                // Nothing a demo leads to is followed but what the game says is still the demo.
                if (!ReferenceEquals(next, this) && !StaysTheDemo(next))
                    return Over(cutShort: true, next: null);

                // Its first update of play listens for nothing; on the others anything pressed ends it, the pointer too.
                if (_played > 1 && (input.AnyPressed || input.Pointer.Pressed))
                {
                    Leave(cancelled: true);
                    return this;
                }

                // It plays one update and then for as long as it lasts; a recording that ends sooner presses nothing more.
                if (_played > _lasts)
                    (_part, _left) = (Part.Holding, _holds);
                return next;

            case Part.Holding:
                // Its last picture is held, nothing of the room taking a turn.
                if (input.AnyPressed || input.Pointer.Pressed)
                    Leave(cancelled: true);
                else if (--_left == 0)
                    Leave(cancelled: false);
                return this;

            default:
                // Until the last black update what follows is chosen; on the last it follows.
                if (--_left > 0)
                {
                    if (!_cancelled)
                        _next = Session.Service<DemoSchedule>().AfterDemo();
                    return this;
                }

                return _cancelled ? Over(cutShort: true, next: null) : Over(cutShort: false, _next);
        }
    }

    /// <summary>Ends what the demo shows: the screen is black from this update, for the updates the demo takes to leave.</summary>
    /// <param name="cancelled">Whether a press ended it, after which the next demo of its set does not follow.</param>
    private void Leave(bool cancelled)
    {
        (_part, _left, _cancelled) = (Part.Leaving, _leaves, cancelled);
        Session.Darkness.Show(Session.Darkness.Levels);
    }
}
