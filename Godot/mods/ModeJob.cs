using System.Threading;
using System.Threading.Tasks;
using Engine.Content;
using Engine.Json;
using Engine.Scripting;

namespace Engine.Mods;

/// <summary>
/// Work a way to play's code has done off the game's own thread (#5242, <c>mode:run_job</c>): one of its functions, run in
/// a state of the code of its own that reaches only what it is given, the worker (<see cref="IJobWorker"/>), and the values
/// it was given. The game goes on while it works, so it is not code that hangs the game, whose notice
/// (<see cref="HungScript"/>) would stand over a game that answers: the player stops it by leaving the way to play that
/// ran it (<see cref="Stop"/>), and it fails there as stopped code does.
/// </summary>
[ModKind("job")]
public sealed partial class ModeJob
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
    public ModeJob(ModThings things, ModValue function, IReadOnlyList<ModValue> given, IJobWorker worker)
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

    /// <summary>Whether it is done: its function has given its result, or failed.</summary>
    /// <returns>Whether it is done.</returns>
    [ForMods]
    private bool IsDone() => IsOver;

    /// <summary>What its function gave, once it is done; where it failed, it fails here as it did.</summary>
    /// <returns>The first value its function gave; nil for none.</returns>
    [ForMods]
    private ModValue Result()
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

/// <summary>
/// What a job's function is given first, a game's own: all that its state of the code reaches of the game. A game makes
/// it a kind of its mods' ("worker") with what its jobs may read.
/// </summary>
public interface IJobWorker
{
    /// <summary>Called on the job's own thread as its work begins.</summary>
    void Begin();
}

/// <summary>Chance drawn from a seed (#5242, <c>random</c>): the same seed draws the same numbers, in the same order.</summary>
/// <param name="seed">What its numbers are drawn from.</param>
[ModKind("random")]
public sealed partial class ModeRandom(int seed)
{
    /// <summary>What the numbers are drawn from, moved on by each draw.</summary>
    private readonly Random _random = new(seed);

    /// <summary>A whole number from 0 up to, and not, <paramref name="count"/>.</summary>
    /// <param name="count">How many numbers there are to draw from, 1 or more.</param>
    /// <returns>The number drawn.</returns>
    [ForMods]
    private int Below(int count) => count >= 1 ? _random.Next(count) : throw new ArgumentException($"A number is drawn from 1 or more, and {count} were given.");
}

/// <summary>A data file of the content read as a table, for code (#5242, <c>read_data</c>): its JSON read where it is read, and nowhere else.</summary>
public static class ModeData
{
    /// <summary>The data file <paramref name="path"/> of <paramref name="content"/>, as the mods switched on lay it, as a table: read once, and the same table given every time after.</summary>
    /// <param name="content">The game's content, any mods laid over it, which keeps the table once read.</param>
    /// <param name="path">Where the file lies in the assets tree, as "mode/logic.json".</param>
    /// <exception cref="ContentException">There is no such file, or it cannot be read.</exception>
    public static ModValue Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Read(path, static text => Of(JsonValue.Parse(text)));
    }

    /// <summary>A value of JSON as code holds it: an object as a table by its names, an array as one from 1 on, and null as nil.</summary>
    /// <param name="value">What was parsed, whose own values are made so too.</param>
    private static ModValue Of(JsonValue value) => value switch
    {
        JsonObject named => ModValue.Of([.. named.Members.Select(member => new KeyValuePair<ModValue, ModValue>(ModValue.Of(member.Key), Of(member.Value)))]),
        JsonArray array => ModValue.Of([.. array.Items.Select((item, at) => new KeyValuePair<ModValue, ModValue>(ModValue.Of((double)(at + 1)), Of(item)))]),
        JsonText text => ModValue.Of(text.Value),
        JsonNumber number => ModValue.Of(number.Value),
        JsonBoolean truth => ModValue.Of(truth.Value),
        _ => ModValue.Nil,
    };
}
