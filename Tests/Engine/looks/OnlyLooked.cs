using Engine.Looks;
using Godot;

namespace Engine.Tests.Looks;

/// <summary>A thing a room places that is only looked at, of the look name "only_looked", which counts how many of it are ever made.</summary>
public partial class OnlyLooked : Node2D, IOnlyLook
{
    /// <summary>A new one, counted.</summary>
    public OnlyLooked() => System.Threading.Interlocked.Increment(ref s_made);

    /// <summary>How many have been made in all, by every check of the run; never set back.</summary>
    private static int s_made;

    /// <summary>How many have been made in all.</summary>
    public static int EverMade => System.Threading.Volatile.Read(ref s_made);

    /// <inheritdoc/>
    public string LookName => "only_looked";
}
