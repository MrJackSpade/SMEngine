using Engine.Shared;

namespace Engine.Core;

/// <summary>How a countdown over play runs (<see cref="PlayCountdown"/>): where its readout waits and settles, how long it waits, and how fast it counts.</summary>
/// <param name="Centre">Where its readout is while it waits in the middle of the screen, in screen pixels.</param>
/// <param name="Settled">Where its readout settles, in screen pixels: right of and above the middle, or where the middle is.</param>
/// <param name="InitialDelay">How many updates it shows before it counts.</param>
/// <param name="CentreCounting">How many updates it then counts in the middle before it moves.</param>
/// <param name="RightwardSpeed">How far right its readout slides each update on its way to where it settles.</param>
/// <param name="UpwardSpeed">How far up its readout slides each update on its way there.</param>
/// <param name="Cadence">How many hundredths of a second each update takes off, taken in turn by the game's count of updates and round again; at least one.</param>
public sealed record CountdownRun(
    (int X, int Y) Centre, (int X, int Y) Settled, int InitialDelay, int CentreCounting, Pixels RightwardSpeed, Pixels UpwardSpeed, IReadOnlyList<int> Cadence);

/// <summary>
/// A countdown over play. Once begun it shows in the middle of the screen, starts to count, slides to where it settles
/// and counts down to nothing; with none left, time is up. It does not know which room the player is in or why it was
/// begun. Only an update the player plays in their own hands is one of the countdown's: in another's hands
/// (<see cref="Engine.Actors.PlayerState.InAnothersHands"/>) it neither waits, moves nor counts, so it cannot run out
/// while they are held. A game's countdown is built on it, and says what time running out does.
/// </summary>
/// <param name="run">How it runs.</param>
public class PlayCountdown(CountdownRun run) : ISessionService
{
    /// <summary>How far the countdown has come.</summary>
    private enum Phase
    {
        /// <summary>None has been begun.</summary>
        Inactive,

        /// <summary>It has been begun, and starts on its next update.</summary>
        Starting,

        /// <summary>It shows in the middle of the screen, and does not count yet.</summary>
        InitialDelay,

        /// <summary>It counts, still in the middle of the screen.</summary>
        CountingAtCentre,

        /// <summary>It counts, and slides to where it settles.</summary>
        MovingIntoPlace,

        /// <summary>It counts, where it settled.</summary>
        InPlace,

        /// <summary>It has run out.</summary>
        Expired,

        /// <summary>It was stopped.</summary>
        Stopped,
    }

    /// <summary>How far the countdown has come.</summary>
    private Phase _phase;

    /// <summary>The updates left of its wait before it counts, or of its counting in the middle of the screen.</summary>
    private int _wait;

    /// <summary>Where its readout is on the screen, parts of a pixel and all.</summary>
    private PixelPosition _place;

    /// <summary>Whether the last update was one of the countdown's: one the player played in their own hands.</summary>
    private bool _played;

    /// <summary>How it runs.</summary>
    public CountdownRun Run => run;

    /// <summary>Whether the countdown is running or has run out. One begun is not running until it starts.</summary>
    public bool IsRunning => _phase is not (Phase.Inactive or Phase.Starting or Phase.Stopped);

    /// <summary>
    /// Whether its readout shows: while it runs, on the updates it plays. It does not play, or show, while the player
    /// is in another's hands, unless whoever has them says it shows as it stands (<see cref="ShowsWhileHeld"/>).
    /// </summary>
    public bool IsShown => IsRunning && (_played || ShowsWhileHeld);

    /// <summary>Whether the readout shows as it stands while the player is in another's hands; whoever takes them so says.</summary>
    public bool ShowsWhileHeld { get; set; }

    /// <summary>Whether time is up.</summary>
    public bool IsExpired => _phase == Phase.Expired;

    /// <summary>How much time is left, in hundredths of a second.</summary>
    public int Remaining { get; private set; }

    /// <summary>The minutes left.</summary>
    public int Minutes => Remaining / 6000;

    /// <summary>The seconds left within the minute.</summary>
    public int Seconds => Remaining / 100 % 60;

    /// <summary>The hundredths left within the second.</summary>
    public int Hundredths => Remaining % 100;

    /// <summary>Where its readout is on the screen, in pixels.</summary>
    public (int X, int Y) ScreenPlace => (_place.X.Whole, _place.Y.Whole);

    /// <summary>
    /// Begins the countdown from <paramref name="hundredths"/> of a second. It starts on the next update of its own,
    /// which may be this one, and its first wait is counted from the update after.
    /// </summary>
    /// <param name="hundredths">The time given, in hundredths of a second, at least 1.</param>
    public void Begin(int hundredths)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hundredths);
        Remaining = hundredths;
        (_played, ShowsWhileHeld) = (false, false);
        _place = PixelPosition.FromWhole(run.Centre.X, run.Centre.Y);
        _phase = Phase.Starting;
        OnBegun();
    }

    /// <summary>Called as the countdown is begun, for what a game's begins with it.</summary>
    protected virtual void OnBegun()
    {
    }

    /// <summary>Stops the countdown where it stands.</summary>
    public void Stop()
    {
        _phase = Phase.Stopped;
        OnStopped();
    }

    /// <summary>Called as the countdown is stopped.</summary>
    protected virtual void OnStopped()
    {
    }

    /// <summary>Called as time runs out, on the update that takes the last of it.</summary>
    protected virtual void OnExpired()
    {
    }

    /// <summary>What the countdown is held at on this update, where something of the game's keeps it from running out: no less is left than this. Null for nothing.</summary>
    /// <param name="session">The game being played.</param>
    protected virtual int? HeldAt(GameSession session) => null;

    /// <inheritdoc/>
    public virtual void BeginAgain()
    {
        _phase = Phase.Inactive;
        (_played, ShowsWhileHeld) = (false, false);
        Remaining = 0;
    }

    /// <inheritdoc/>
    public virtual void Step(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _played = !session.Player.State.InAnothersHands;
        if (!_played)
            return;
        long updates = session.Clock.Updates;
        int? held = HeldAt(session);
        switch (_phase)
        {
            case Phase.Inactive:
            case Phase.Expired:
            case Phase.Stopped:
                break;

            case Phase.Starting:
                // Starting takes no step of the first wait.
                (_phase, _wait) = (Phase.InitialDelay, run.InitialDelay);
                break;

            case Phase.InitialDelay:
                // The first wait never counts, even on the update that ends it.
                if (--_wait <= 0)
                    (_phase, _wait) = (Phase.CountingAtCentre, run.CentreCounting);
                break;

            case Phase.CountingAtCentre:
                if (--_wait <= 0)
                    _phase = Phase.MovingIntoPlace;
                Count(updates, held);
                break;

            case Phase.MovingIntoPlace:
                Pixels across = _place.X + run.RightwardSpeed, down = _place.Y - run.UpwardSpeed;
                bool thereAcross = across.Whole >= run.Settled.X, thereDown = down.Whole < run.Settled.Y;
                _place = new PixelPosition(thereAcross ? Pixels.FromWhole(run.Settled.X) : across, thereDown ? Pixels.FromWhole(run.Settled.Y) : down);
                if (thereAcross && thereDown)
                    _phase = Phase.InPlace;
                Count(updates, held);
                break;

            case Phase.InPlace:
                Count(updates, held);
                break;

            default:
                throw new InvalidOperationException($"The countdown has no phase {_phase}.");
        }
    }

    /// <inheritdoc/>
    public virtual bool WantsToTakeOver => false;

    /// <inheritdoc/>
    public virtual GameMode? TakesOver(PlayingMode playing) => null;

    /// <summary>Takes one update's time off what is left, and has time be up when none is; while it is held, no less is left than it is held at.</summary>
    /// <param name="updates">The game's count of updates, by which the run's cadence says how much this one takes.</param>
    /// <param name="held">What it is held at; null for not held.</param>
    private void Count(long updates, int? held)
    {
        Remaining = Math.Max(0, Remaining - run.Cadence[(int)(updates % run.Cadence.Count)]);
        if (held is { } least && Remaining < least)
            Remaining = least;
        if (Remaining != 0)
            return;
        _phase = Phase.Expired;
        OnExpired();
    }
}
