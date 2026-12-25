namespace Engine.Configuration;

/// <summary>
/// Makes a partial property read a setting of the player's, and is all that a setting needs: the setting and its
/// place in the list menus are made from (<see cref="ConfiguredSettings"/>) are written from it as the game is built. The property is read from the <c>Configuration</c> its class has, its own or a base class's, each time it is
/// asked, so it is always as the player last set it.
/// <code>
/// [Configuration("Graphics:Flashing", Default = true)]
/// private partial bool Flashing { get; }
/// </code>
/// Its path says where it is shown, and may change freely; where the player's file keeps it is its <see cref="Key"/>.
/// Any number of properties may read one setting, by its path, one of them giving its <see cref="Key"/>. What is said of it is said by any one of them, and two that say
/// different things are an error of the build. A setting is a bool; an enum; an int with its <see cref="Max"/> and
/// <see cref="Step"/>, or its <see cref="Choices"/>; text; an int, a bool, an enum or text that may be none; or values by
/// name, an <see cref="IReadOnlyDictionary{TKey, TValue}"/> of text. A property with a setter writes the setting too.
/// Code that is handed a configuration, and has none of its own, reads through a small struct of such properties made of it
/// (<see cref="Settings.StandardSettings"/>).
/// </summary>
/// <param name="path">Where the setting is shown: the page it is on and its name, parted by ':'. Its words are named for that name.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ConfigurationAttribute(string path) : Attribute
{
    /// <summary>Where the setting is shown.</summary>
    public string Path { get; } = path;

    /// <summary>
    /// Where the player's file keeps it: a section and a name, parted by ':'. The full name of the property's class and the
    /// property's own where none is given (<c>Game.Elevator:FastElevators</c>), so that a class or property renamed keeps
    /// what players set only if it is then given the key it had.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>What it is until the player sets it, of the property's type; its type's own default, or a number's least, where none is given.</summary>
    public object? Default { get; set; }

    /// <summary>The least a whole number can be; 0 where none is given.</summary>
    public int Min { get; set; }

    /// <summary>The most a whole number can be.</summary>
    public int Max { get; set; }

    /// <summary>Every value text or a whole number can have, in the order a menu steps through them; any other is an error as it is read.</summary>
    public object[]? Choices { get; set; }

    /// <summary>How far one step of a menu takes a whole number.</summary>
    public int Step { get; set; }
}
