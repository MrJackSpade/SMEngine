using System.Text;
using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// A kind of thing a room's file places by name that is a class alone, with no scene and no definition of its own: what
/// the room itself is made of, its terrain, ways out, regions, effects and sequences. The engine's are
/// <see cref="Engine"/>; the game's are its definition's (<see cref="Core.GameDefinition.PlacedKinds"/>).
/// </summary>
/// <param name="Name">What a room's file calls it: the class's name in lower-case words joined by underscores.</param>
/// <param name="Make">Makes one.</param>
/// <param name="Exit">For a kind of exit, how one is read from a room's file as it is authored, by what it is called, its settings there, and the room's barriers; null for any other.</param>
public sealed record PlacedKind(string Name, Func<Node> Make, Func<ExitRef, PlacedValues, IReadOnlyList<PlacedBarrier>, AuthoredExit>? Exit = null)
{
    /// <summary>The kind that is the class <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">A node's class with a script of its own, which its name in files and its making come from.</typeparam>
    public static PlacedKind Of<T>()
        where T : Node, new() =>
        new(SnakeCase(typeof(T).Name), static () => new T());

    /// <summary>
    /// The path of the class's script, by which the editor knows one it has no object of the class for; empty for a kind that
    /// is Godot's own class, with none. Godot is asked, of one made and let go of again, as <see cref="Mods.ModClass"/> asks it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The class is not Godot's, and has no script.</exception>
    public string Script
    {
        get
        {
            Node one = Make();
            string? path = one.GetScript().As<Script>()?.ResourcePath;
            bool godots = one.GetType().Namespace == typeof(Node).Namespace;
            one.Free();
            return path ?? (godots ? "" : throw new InvalidOperationException($"The kind \"{Name}\" has no script."));
        }
    }

    /// <summary>Nothing of itself: a place that other things are parts of, moved and shown as one.</summary>
    private static PlacedKind Group { get; } = new("group", static () => new Node2D());

    /// <summary>The engine's kinds.</summary>
    public static IReadOnlyList<PlacedKind> Engine { get; } =
    [
        Group, Of<Terrain>(), Of<Backdrop>(), Of<BandedBackdrop>(), Of<BackdropWaveEffect>(), Of<TurningFloor>(),
        Of<EntryPoint>(), Of<Trigger>(), Of<Relay>(), Of<Liquid>(), Of<ColourEffect>(), Of<OverlayEffect>(),
        Of<CameraZone>(), Of<ViewFloor>(), Of<RoomWatch>(), Of<SetupPatch>(),
        Of<LiquidBubbling>(), Of<ChasingLiquid>(), Of<TypedWords>(),
        Of<Objects.BossEncounter>(), Of<Objects.HiddenArea>(), Of<Objects.ConditionRegion>(),
        Of<Actors.Components.ActorVisual>(), Of<Actors.Components.SurfaceEmission>(),
        Of<Mods.ScriptedSequence>(),
    ];

    /// <summary><paramref name="name"/>, a name as code writes one, in lower-case words joined by underscores, as files write them.</summary>
    /// <param name="name">As "BossEncounter" or "HUDPage"; a run of capitals is one word, its last beginning the next where a small letter follows.</param>
    public static string SnakeCase(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var words = new StringBuilder();
        for (int at = 0; at < name.Length; at++)
        {
            if (char.IsAsciiLetterUpper(name[at]) && at > 0 && (!char.IsAsciiLetterUpper(name[at - 1]) || (at + 1 < name.Length && char.IsAsciiLetterLower(name[at + 1]))))
                words.Append('_');
            words.Append(char.ToLowerInvariant(name[at]));
        }

        return words.ToString();
    }

    /// <summary>The name of a thing written in lower-case words joined by underscores, as code writes one.</summary>
    /// <param name="words">As "boss_encounter", each word of which begins with a capital in what is given back.</param>
    public static string PascalCase(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return string.Concat(words.Split('_').Select(word => word.Length == 0 ? "" : char.ToUpperInvariant(word[0]) + word[1..]));
    }
}
