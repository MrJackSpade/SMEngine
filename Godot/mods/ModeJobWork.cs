using System.Threading;
using System.Threading.Tasks;
using Engine.Content;
using Engine.Json;
using Engine.Scripting;

namespace Engine.Mods;

/// <summary>
/// The work of a job (<see cref="ModeJob"/>), apart from what its code may read and set: one function of a way to play's code,
/// run off the game's own thread in a state of the code of its own that reaches only what it is given, the worker
/// (<see cref="IJobWorker"/>), and the values it was given. The game goes on while it works, so it is not code that hangs the
/// game, whose notice (<see cref="HungScript"/>) would stand over a game that answers: the player stops it by leaving the way
/// to play that ran it (<see cref="Stop"/>), and it fails there as stopped code does.
/// </summary>
public abstract class ModeJobWork
{
    /// <summary>The work, begun as the job is made: what its function gives, or how it failed.</summary>
    private readonly Task<ModValue> _running;

    /// <summary>Guards the code of its state, which the job's thread makes and lets go of, against <see cref="Stop"/> from the game's.</summary>
    private readonly Lock _gate = new();

    /// <summary>The code of its state while it is open; none before it is made and once it is let go of.</summary>
    private LuauMod? _code;

    /// <summary>Whether it was asked to stop.</summary>
    private bool _stopped;

    /// <summary>Runs <paramref name="function"/> of the code of <paramref name="things"/> with <paramref name="worker"/> and then <paramref name="given"/>.</summary>
    /// <param name="things">The way to play's own code and the source of its files, from which the job's state is made anew.</param>
    /// <param name="function">One its file returns by name, as that is how the job's state finds it again.</param>
    /// <param name="given">What the function is given after the worker, in order: plain values and tables of them.</param>
    /// <param name="worker">What it is given first, by which it reads the content, the world and its own time.</param>
    /// <exception cref="ArgumentException">A value given holds one of the game's things, which the job's state knows nothing of.</exception>
    protected ModeJobWork(ModThings things, ModValue function, IReadOnlyList<ModValue> given, IJobWorker worker)
    {
        ArgumentNullException.ThrowIfNull(things);
        ArgumentNullException.ThrowIfNull(given);
        ArgumentNullException.ThrowIfNull(worker);
        (string file, string name) = function.Function;
        ModValue[] values = [.. given];
        foreach (ModValue value in values)
            Unthinged(value, "given");
        Func<string, string> source = things.Source;
        Func<string, bool> option = things.Option;
        string mod = things.Code.Mod;
        _running = Task.Run(() =>
        {
            worker.Begin();
            var job = new ModThings(mod, source, option, static (_, _) => { });
            lock (_gate)
            {
                _code = job.Code;
                if (_stopped)
                    job.Code.Stop();
            }

            try
            {
                int module = job.Code.Require(file);
                int run = job.Code.Find(module, name) ?? throw new ModCodeException(mod, $"{file}:1: gives no function \"{name}\", which a job runs: a job's function is one its file returns");
                ModValue[] arguments = [ModValue.Of(job.Add(0, "worker", worker)), .. values];
                Span<ModValue> results = new ModValue[1];
                // Stopped as its file was read, which ends that stop with the reading, it is not begun.
                lock (_gate)
                {
                    if (_stopped)
                        throw new ModCodeException(mod, $"{file}:1: stopped by the player before the job began");
                }

                ModValue result = job.Code.Call(run, arguments, results) > 0 ? results[0] : ModValue.Nil;
                Unthinged(result, "gives");
                return result;
            }
            finally
            {
                lock (_gate)
                    _code = null;
                job.Code.Dispose();
            }
        });
    }

    /// <summary>
    /// Stops it where it is, as the player leaves the way to play that ran it: it fails there, as stopped code does. Nothing
    /// is done to one that is over; one not yet begun is stopped as it begins.
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _code?.Stop();
        }
    }

    /// <summary>Whether it is over: its function has given its result, or failed.</summary>
    internal bool IsOver => _running.IsCompleted;

    /// <summary>Why it failed, once it is over; none for one that gave its result.</summary>
    internal Exception? FailedWith => _running.IsFaulted ? _running.Exception!.InnerException : null;

    /// <summary>What its function gave, once it is done; where it failed, it fails here as it did.</summary>
    /// <returns>The first value its function gave; nil for none.</returns>
    /// <exception cref="InvalidOperationException">It is not done.</exception>
    private protected ModValue Outcome()
    {
        if (!_running.IsCompleted)
            throw new InvalidOperationException("The job is not done: ask is_done first.");
        return _running.GetAwaiter().GetResult();
    }

    /// <summary>Fails for a value that holds one of the game's things, which code of another state knows nothing of.</summary>
    /// <param name="value">What is looked through, a table's names and values and those of the tables in it too.</param>
    /// <param name="how">How it passes between the two, "given" or "gives", for the error's words.</param>
    private static void Unthinged(ModValue value, string how)
    {
        if (value.Kind == ModValueKind.Thing)
            throw new ArgumentException($"A job is {how} one of the game's things, which the other state of the code knows nothing of.");
        if (value.Kind != ModValueKind.Table)
            return;
        foreach ((ModValue key, ModValue each) in value.Entries)
        {
            Unthinged(key, how);
            Unthinged(each, how);
        }
    }
}
