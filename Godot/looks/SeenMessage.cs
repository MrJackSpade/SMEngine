using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// A message on a band, as a look of a message sees it (#5469): each thing asked of it is worked out as it is asked, and there is
/// nothing to change. The game that shows its messages so says what its band holds.
/// </summary>
[ModKind("seen_message", ForLooks = true)]
public abstract partial class SeenMessage : IViewOf
{
    /// <inheritdoc/>
    public abstract Godot.GodotObject Seen { get; }

    /// <summary>Whether it is an item's message, shown as one is taken, and not a notice, as a station's.</summary>
    [ForMods]
    public abstract bool IsItem { get; }

    /// <summary>Its lines of words, from its top, each where it lies on the standard screen: they stay as they are while it shows, but for the colours of a question's answers.</summary>
    [ForMods]
    public abstract IReadOnlyList<MessageLine> Lines { get; }

    /// <summary>How much of each of its lines the band has typed now, from the left, from 0 to 1, in the order of its lines.</summary>
    [ForMods]
    public abstract IReadOnlyList<double> Typed { get; }

    /// <summary>How many updates it stays up, once open, before it can go; 0 for one that can go at once.</summary>
    [ForMods]
    public abstract int HoldsFor { get; }

    /// <summary>How many updates have passed since the band first showed, play being held under it or not.</summary>
    [ForMods]
    public abstract int ShownFor { get; }

    /// <summary>Whether it has begun to close.</summary>
    [ForMods]
    public abstract bool Closing { get; }
}

/// <summary>Which of a message's words a line of them is of (<see cref="MessageLine"/>).</summary>
public enum MessagePart
{
    /// <summary>An item's name.</summary>
    Title,

    /// <summary>How an item is used, or what a notice says.</summary>
    Use,

    /// <summary>What an item is, smaller, under the rule.</summary>
    Description,

    /// <summary>The answers of a question.</summary>
    Answers,
}

/// <summary>A line of a message's words (<see cref="SeenMessage"/>).</summary>
/// <param name="Part">Which of the message's words it is of.</param>
/// <param name="X">How far across its left edge is.</param>
/// <param name="Y">How far down its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
/// <param name="Letters">Its letters, from its left, the spaces between its words left out.</param>
/// <param name="Keys">The keys of buttons drawn among its words, from its left; none where it has none.</param>
[ModRecord("message_line")]
public sealed record MessageLine(MessagePart Part, double X, double Y, double Width, double Height, IReadOnlyList<MessageLetter> Letters, IReadOnlyList<MessageKey> Keys);

/// <summary>A letter of a message's words, as the band writes it (<see cref="MessageLine"/>): <c>pen:words(letter.text, letter.x, letter.y, letter.lettering)</c> writes it where the band does.</summary>
/// <param name="Text">The letter.</param>
/// <param name="X">How far across its cell begins.</param>
/// <param name="Y">How far down its cell begins.</param>
/// <param name="Width">How far from it the next letter begins.</param>
/// <param name="Top">How far down the capitals of its lettering begin.</param>
/// <param name="Height">How tall the capitals are.</param>
/// <param name="Lettering">The lettering it is written in, by its data file.</param>
/// <param name="Colour">The one colour all of it is written in, before the band turns it to its own light.</param>
[ModRecord("message_letter")]
public sealed record MessageLetter(string Text, double X, double Y, double Width, double Top, double Height, string Lettering, LookColour Colour);

/// <summary>A button's key drawn among a message's words (<see cref="MessageLine"/>), which the band goes on drawing beneath what a look draws.</summary>
/// <param name="Letter">The one letter it shows; nil for one that shows a shape, an arrow or a word.</param>
/// <param name="X">How far across its left edge is.</param>
/// <param name="Y">How far down its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
[ModRecord("message_key")]
public sealed record MessageKey(string? Letter, double X, double Y, double Width, double Height);
