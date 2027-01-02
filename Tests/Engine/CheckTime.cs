using System.Diagnostics;
using System.Threading;

namespace Engine.Tests;

/// <summary>
/// The time each check may take, 10 seconds, past which none runs: the owner's words, 2027-01-01, "every fucking individual
/// test is 10 seconds", and "Cap the individual tests as well. Globally. It should not be possible to execute a test without
/// the 10 second limit". The test runner keeps each check's clock.
/// What a check does case after case or update after update asks it (<see cref="ThrowIfOver"/>), so that one past its time
/// fails there; one that runs on past it without asking has its process ended, failing, as its time runs out.
/// </summary>
public static class CheckTime
{
    /// <summary>The longest a check may take.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>The time the check being run has taken, running while it is played.</summary>
    private static readonly Stopwatch Taken = new();

    /// <summary>Kept while the clock is read or changed, as the watch reads it from a thread of its own.</summary>
    private static readonly Lock Gate = new();

    /// <summary>The check being run, by its class and method, for the failure the watch tells of.</summary>
    private static string _check = "";

    /// <summary>Goes off as the check's time runs out while it is played; made as the first check begins.</summary>
    private static Timer? _watch;

    /// <summary>The time the check being run has taken.</summary>
    public static TimeSpan Elapsed
    {
        get
        {
            lock (Gate)
                return Taken.Elapsed;
        }
    }

    /// <summary>Fails the check being run if it has taken longer than it may.</summary>
    /// <exception cref="CheckFailedException">It has.</exception>
    public static void ThrowIfOver()
    {
        TimeSpan taken = Elapsed;
        if (taken > Limit)
            throw new CheckFailedException($"The check has taken {taken.TotalSeconds:0.0} seconds, past the {Limit.TotalSeconds} a check may take.");
    }

    /// <summary>Starts the clock of <paramref name="check"/> from nought, as it begins.</summary>
    /// <param name="check">The check, by its class and method.</param>
    internal static void Begin(string check)
    {
        lock (Gate)
        {
            _check = check;
            Taken.Restart();
            Arm();
        }
    }

    /// <summary>Stops the clock, as the check ends.</summary>
    internal static void End()
    {
        lock (Gate)
        {
            Taken.Stop();
            _watch?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Sets the watch to go off as the check's time runs out.</summary>
    private static void Arm()
    {
        TimeSpan left = Limit - Taken.Elapsed;
        _watch ??= new Timer(Expired);
        _watch.Change(left > TimeSpan.Zero ? left : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Ends the process of a check still played past its time, saying so: the check cannot be stopped from another thread, and
    /// the checks after it in the process are not run, which the check script reports as the process failing.
    /// </summary>
    /// <param name="state">Nothing.</param>
    private static void Expired(object? state)
    {
        lock (Gate)
        {
            if (!Taken.IsRunning)
                return;
            if (Taken.Elapsed <= Limit)
            {
                Arm();
                return;
            }

            Console.Out.WriteLine($"FAIL  {_check}");
            Console.Error.WriteLine($"{_check}: ran past the {Limit.TotalSeconds} seconds a check may take; its process is ended, and no check after it in the process is run.");
            Console.Out.Flush();
            Console.Error.Flush();
            // Killed, not asked to end: ending it from this thread waits on the engine, which waits on the check.
            using Process process = Process.GetCurrentProcess();
            process.Kill();
        }
    }
}
