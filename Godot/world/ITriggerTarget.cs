namespace Engine.World;

/// <summary>Something a trigger, a switch or a sequence can tell to do one of the things it knows how to do, by name.</summary>
public interface ITriggerTarget
{
    /// <summary>Does the named thing. A name the target does not know is an error.</summary>
    /// <param name="what">The thing's name, one of those the target's own kind says it can be told.</param>
    void Triggered(string what);
}

/// <summary>Telling the things a node lists, by their paths from it, a word (<see cref="ITriggerTarget"/>).</summary>
public static class Telling
{
    /// <summary>Tells the thing at <paramref name="path"/> from <paramref name="teller"/> to do <paramref name="what"/>.</summary>
    /// <exception cref="InvalidOperationException">Nothing is there, or what is there cannot be told.</exception>
    public static void Tell(this Godot.Node teller, Godot.NodePath path, string what)
    {
        ArgumentNullException.ThrowIfNull(teller);
        ArgumentNullException.ThrowIfNull(path);
        (teller.GetNodeOrNull(path) as ITriggerTarget
            ?? throw new InvalidOperationException($"\"{teller.Name}\" is to tell \"{path}\" to \"{what}\", but that is nothing that can be told."))
            .Triggered(what);
    }

    /// <summary>Tells each of the things at <paramref name="paths"/> from <paramref name="teller"/> to do <paramref name="what"/>, in their order.</summary>
    /// <exception cref="InvalidOperationException">One of them is not there, or cannot be told.</exception>
    public static void Tell(this Godot.Node teller, IEnumerable<Godot.NodePath> paths, string what)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (Godot.NodePath path in paths)
            teller.Tell(path, what);
    }
}
