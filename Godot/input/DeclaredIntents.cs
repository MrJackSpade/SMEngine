using Engine.Content;
using Engine.Json;
using Engine.Mods;

namespace Engine.Input;

/// <summary>An intent a mod declares (#5690): something the player can ask for that the mod adds.</summary>
/// <param name="Intent">The intent, by the name the mod gives it.</param>
/// <param name="Words">What a page that binds buttons shows it by: the name of some of the mod's words, or the words themselves.</param>
public readonly record struct DeclaredIntent(GameAction Intent, string Words);

/// <summary>
/// The intents the mods that are on declare, from one data file each may give:
/// <code>
/// { "use_ice_missile": { "name": "mapping_ice_missile" } }
/// </code>
/// The key is the intent's name, as a scheme's code answers it, a binding keeps it and data names it; <c>name</c> is its words,
/// which are in the mod's own languages. A name is one mod's alone: one that is the game's, or another mod's that is on, is an error.
/// </summary>
public static class DeclaredIntents
{
    /// <summary>The data file mods declare their intents in.</summary>
    [ModFile(null)]
    public const string File = ControlScheme.Folder + "/intents.json";

    /// <summary>The intents the mods laid over <paramref name="content"/> declare, the first mod's last.</summary>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="own">The engine's intents and the game's, whose names no mod may take.</param>
    /// <param name="commands">What only the settling of the game's schemes gives, whose names no mod may take either.</param>
    /// <exception cref="ContentException">The file declares what is no intent, or one that is there already.</exception>
    public static IReadOnlyList<DeclaredIntent> Read(ContentLibrary content, IReadOnlyCollection<GameAction> own, IReadOnlySet<GameAction> commands)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(commands);
        if (!content.Has(File))
            return [];
        var declared = new List<DeclaredIntent>();
        var givenBy = new Dictionary<string, string>(StringComparer.Ordinal);
        content.ReadLayers(File, (given, folder) =>
        {
            foreach ((string name, JsonValue value) in given.Members)
            {
                if (value is not JsonObject { Members.Count: 1 } held || held["name"] is not JsonText { Value: { Length: > 0 } words })
                    throw new JsonReadException(name, value.Line, "gives no \"name\", the words the intent is shown by");
                if (own.Contains(new GameAction(name)))
                    throw new JsonReadException(name, value.Line, "is an intent of the game's own: a mod's has a name of its own");
                if (commands.Contains(new GameAction(name)))
                    throw new JsonReadException(name, value.Line, "is a command of the game's own, which its control schemes alone give: a mod's intent has a name of its own");
                if (givenBy.TryGetValue(name, out string? other))
                    throw new JsonReadException(name, value.Line, $"is declared already, in {other}: two mods that are on cannot declare one intent");
                givenBy[name] = folder is null ? File : Path.Combine(folder, File);
                declared.Add(new DeclaredIntent(new GameAction(name), words));
            }
        });
        return declared;
    }
}
