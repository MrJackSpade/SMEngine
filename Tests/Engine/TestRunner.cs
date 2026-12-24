using System.Reflection;
using Engine.Content;
using Godot;

namespace Engine.Tests;

/// <summary>
/// Runs the project's checks and ends the process: exit code 0 when every check passed, 1 otherwise. A check is a
/// public, parameterless method marked <see cref="CheckAttribute"/> on a class with a parameterless constructor; each
/// check gets a fresh instance. Names given after "--" on the command line limit the run to checks whose class or
/// method name contains one of them. With "--mod=folder", the argument the game is started with to play a mod, only the
/// checks kept in that mod's folder are run; each still lays the mod itself, with the options it is about. With
/// "--shard=index/count" among them the process runs its share of those checks (<see cref="CheckShard"/>), as one of
/// several run side by side.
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
    private List<(Type Type, MethodInfo Method)> _checks = [];

    /// <summary>How many of the checks have been run.</summary>
    private int _run;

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
            Run(_checks[_run]);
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
    private static List<(Type Type, MethodInfo Method)>? FindChecks(string[] arguments)
    {
        const string ShardArgument = "--shard=";
        string[] filters = [.. arguments.Where(argument => !argument.StartsWith(ShardArgument, StringComparison.Ordinal)
            && !argument.StartsWith(InstalledMods.FolderArgument, StringComparison.Ordinal))];
        string? mod = InstalledMods.AskedFolder(arguments);
        if (arguments.FirstOrDefault(argument => argument.StartsWith(ShardArgument, StringComparison.Ordinal)) is { } shard)
        {
            string[] parts = shard[ShardArgument.Length..].Split('/');
            CheckShard.Set(int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
        }

        var checks = Assembly.GetExecutingAssembly().GetTypes()
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(method => method.GetCustomAttribute<CheckAttribute>() is not null)
                .OrderBy(method => method.Name, StringComparer.Ordinal)
                .Select(method => (Type: type, Method: method)))
            .Where(check => mod is null || check.Method.GetCustomAttribute<CheckAttribute>()!.IsKeptIn(mod))
            .Where(check => filters.Length == 0 || filters.Any(filter =>
                check.Type.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                check.Method.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (checks.Count == 0)
        {
            string where = mod is null ? "" : $" in {mod}";
            Console.Error.WriteLine(filters.Length == 0
                ? $"No checks were found{where}."
                : $"No check{where} matches: {string.Join(", ", filters)}.");
            return null;
        }

        // A check is run whole by one process of several, in turn, unless it splits its cases among them all.
        // A share may hold no check: it reports none.
        return [.. checks.Where((check, at) => check.Method.GetCustomAttribute<CheckAttribute>()!.SplitsCases || at % CheckShard.Count == CheckShard.Index)];
    }

    /// <summary>Runs one check on a fresh instance of its class and prints its result, a failure in full.</summary>
    /// <param name="check">The check: its class and its method.</param>
    private void Run((Type Type, MethodInfo Method) check)
    {
        var (type, method) = check;
        string name = $"{type.Name}.{method.Name}";
        try
        {
            object instance = Activator.CreateInstance(type)
                ?? throw new InvalidOperationException($"{type.FullName} could not be created.");
            CheckShard.BeginCheck();
            method.Invoke(instance, null);
            if (method.GetCustomAttribute<CheckAttribute>()!.SplitsCases && !CheckShard.WasAsked)
                throw new TargetInvocationException(new InvalidOperationException($"{name} says it splits its cases and never asked for its share."));
            Console.Out.WriteLine($"pass  {name}");
        }
        catch (TargetInvocationException invocation) when (invocation.InnerException is not null)
        {
            // The runner's job is to report every check's result, so a failing check is recorded and the run goes on.
            _failed++;
            Console.Out.WriteLine($"FAIL  {name}");
            Console.Error.WriteLine($"{name}: {invocation.InnerException}");
        }
    }
}
