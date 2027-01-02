using Engine.Content;
using Godot;

namespace Engine.Tests;

/// <summary>
/// Runs the project's checks and ends the process: exit code 0 when every check passed, 1 otherwise. A check is a
/// public, parameterless method marked <see cref="CheckAttribute"/> on a class with a parameterless constructor, which the
/// checks generator lists as the project is compiled (<see cref="FoundChecks"/>); each check gets a fresh instance. Names given after "--" on the command line limit the run to checks whose class or
/// method name contains one of them. With "--mod=folder", the argument the game is started with to play a mod, only the
/// checks kept in that mod's folder are run; each still lays the mod itself, with the options it is about. With
/// "--shard=index/count" among them the process runs its share of those checks (<see cref="CheckShard"/>), as one of
/// several.
/// Each check takes 10 seconds at the most (<see cref="CheckTime"/>): one that took longer fails.
/// <para>
/// One check is run each frame. The engine does at a frame's end what was put off until then: it frees the nodes that
/// were to be freed and makes the calls that were put off. Run all in one frame, the checks left every such node and
/// call waiting for as long as the process lived, until the engine could hold no more of them.
/// </para>
/// </summary>
public partial class TestRunner : Node
{
    /// <summary>The runner itself, from when it is readied; null where the checks are run by anything else.</summary>
    private static Node? _stage;

    /// <summary>
    /// A node inside the scene tree, for the few checks whose subject works only there, such as playing sound. A check
    /// that puts something under it takes it away again.
    /// </summary>
    public static Node Stage => _stage ?? throw new InvalidOperationException("The checks are not being run by the test runner.");

    /// <summary>The checks this process runs, in the order they are run; none before the runner is readied.</summary>
    private List<FoundCheck> _checks = [];

    /// <summary>How many of the checks have been run.</summary>
    private int _run;

    /// <summary>
    /// How much memory the process holds, in bytes, before what the checks are done with is collected at once: collected in its
    /// own time, it is there still as the next check loads what it needs, and a process past a gigabyte is ended (<c>check.ps1</c>).
    /// </summary>
    private const long CollectsPast = 600L << 20;

    /// <summary>How many of the checks run have failed.</summary>
    private int _failed;


    /// <inheritdoc/>
    public override void _Ready()
    {
        _stage = this;
        try
        {
            if (FindChecks(OS.GetCmdlineUserArgs()) is { } checks)
                _checks = checks;
            else
                End(1);
        }
        catch (Exception exception)
        {
            // The process boundary: nothing may escape to the engine, which would log it and carry on.
            Console.Error.WriteLine(exception.ToString());
            End(1);
        }
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        try
        {
            if (_run < _checks.Count)
            {
                FoundCheck check = _checks[_run];
                string name = $"{check.Class}.{check.Method}";
                CheckTime.Begin(name);
                HashSet<ulong> before = [.. Orphans()];
                bool passed = Run(check, name);
                CheckTime.End();
                FreeLeft(before);
                if (System.Environment.WorkingSet > CollectsPast)
                {
                    // Twice, as what Godot holds for an object is let go by the object's finalizer.
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                if (passed && CheckTime.Elapsed > CheckTime.Limit)
                {
                    passed = false;
                    Console.Error.WriteLine($"{name}: took {CheckTime.Elapsed.TotalSeconds:0.0} seconds, past the {CheckTime.Limit.TotalSeconds} a check may take.");
                }

                if (!passed)
                    _failed++;
                Console.Out.WriteLine($"{(passed ? "pass" : "FAIL")}  {name}");
                _run++;
                return;
            }

            Console.Out.WriteLine($"{_checks.Count - _failed} passed, {_failed} failed.");
            End(_failed == 0 ? 0 : 1);
        }
        catch (Exception exception)
        {
            // The process boundary: nothing may escape to the engine, which would log it and carry on.
            Console.Error.WriteLine(exception.ToString());
            End(1);
        }
    }

    /// <summary>The nodes in no tree, by their numbers: asked through the class database, as the C# binding gives the numbers cut to 32 bits.</summary>
    private static IEnumerable<ulong> Orphans() => ClassDB.ClassCallStatic("Node", "get_orphan_node_ids").AsGodotArray().Select(static id => id.AsUInt64());

    /// <summary>
    /// Frees the nodes a check made and let go of without freeing them, which nothing else would for as long as the process runs:
    /// each holds its room, and the room every picture loaded for it, and a run of all the checks grew by every one.
    /// </summary>
    /// <param name="before">The nodes outside the tree before the check, by their numbers, which are not its to free.</param>
    private static void FreeLeft(HashSet<ulong> before)
    {
        foreach (ulong id in Orphans().Where(id => !before.Contains(id)).ToList())
        {
            // One freed already went with the node it was under.
            if (IsInstanceIdValid(id) && InstanceFromId(id) is Node { } left && left.GetParent() is null && !left.IsQueuedForDeletion())
                left.Free();
        }
    }

    /// <summary>Ends the process with an exit code, and runs no more checks while the engine closes.</summary>
    /// <param name="exitCode">The exit code.</param>
    private void End(int exitCode)
    {
        SetProcess(false);
        GetTree().Quit(exitCode);
    }

    /// <summary>
    /// Finds the checks this process runs: every one the filters admit, of which its share. With none that match, it
    /// says so and returns null; a share that holds no check is not that, and reports none run.
    /// </summary>
    /// <param name="arguments">What followed "--" on the command line: names to limit the run to, the mod whose checks to run, and the share.</param>
    private static List<FoundCheck>? FindChecks(string[] arguments)
    {
        const string ShardArgument = "--shard=";
        string[] filters = [.. arguments.Where(argument => !argument.StartsWith(ShardArgument, StringComparison.Ordinal)
            && !argument.StartsWith(InstalledMods.FolderArgument, StringComparison.Ordinal))];
        string? mod = InstalledMods.AskedFolder(arguments);
        CheckShard share = CheckShard.Whole;
        if (arguments.FirstOrDefault(argument => argument.StartsWith(ShardArgument, StringComparison.Ordinal)) is { } shard)
        {
            share = CheckShard.Parse(shard[ShardArgument.Length..]);
        }

        var checks = FoundChecks.All
            .Where(check => mod is null || check.IsKeptIn(mod))
            .Where(check => filters.Length == 0 || filters.Any(filter =>
                check.Class.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                check.Method.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (checks.Count == 0)
        {
            string where = mod is null ? "" : $" in {mod}";
            Console.Error.WriteLine(filters.Length == 0
                ? $"No checks were found{where}."
                : $"No check{where} matches: {string.Join(", ", filters)}.");
            return null;
        }

        // A share may hold no check: it reports none.
        return [.. checks.Where((_, at) => share.Holds(at))];
    }

    /// <summary>Runs one check on a fresh instance of its class, and prints a failure in full.</summary>
    /// <returns>Whether it passed.</returns>
    /// <param name="check">The check.</param>
    /// <param name="name">Its class and method, which a failure is told by.</param>
    private static bool Run(FoundCheck check, string name)
    {
        try
        {
            check.Run();
            return true;
        }
        catch (Exception failure)
        {
            // The runner's job is to report every check's result, so a failing check is recorded and the run goes on.
            Console.Error.WriteLine($"{name}: {failure}");
            return false;
        }
    }
}
