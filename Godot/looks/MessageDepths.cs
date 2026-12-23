using Engine.Mods;

namespace Engine.Looks;

/// <summary>Where a pen of a look of a message draws (#5468), by name.</summary>
[ModNames("Message depths")]
public static class MessageDepths
{
    /// <summary>In the band's picture of its words, in front of them and of what is drawn among them, as a button's key.</summary>
    public const string OnMessage = "on_message";

    /// <summary>That <paramref name="name"/> is such a depth. Within it, the pens are drawn in the order the look's data gives them.</summary>
    /// <exception cref="ArgumentException">There is no such depth.</exception>
    public static int Of(string name) => name == OnMessage ? 0 : throw new ArgumentException($"\"{name}\" is no depth a look of a message draws at: {OnMessage} is.");
}
