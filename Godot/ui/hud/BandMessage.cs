using Godot;

namespace Engine.Ui;

/// <summary>
/// A piece of a paragraph of a message on the visor: words; or something drawn among them, of its own size (a button's key, an item's icon, a button's name),
/// and for a button's key the <paramref name="Glyph"/> the game's messages draw for the button, by its picture's path.
/// </summary>
/// <param name="Words">What it says, broken at its spaces where a line needs; not read for something drawn.</param>
/// <param name="Drawn">The node that draws it, placed on its line; null for words.</param>
/// <param name="Size">How wide and tall what is drawn is, in pixels; not read for words.</param>
/// <param name="Glyph">For a button's key, the picture the game's messages draw for the button, by its path; empty for
/// anything else.</param>
public readonly record struct BandPiece(string Words, Control? Drawn = null, Vector2I Size = default, string Glyph = "");

/// <summary>
/// A message as a band shows it: an item's, with its <paramref name="Title"/>, the item's
/// <paramref name="Picture"/>, if it has one, how it is used and its description; or, with no title, a station's or the ship's
/// notice, its lines as <paramref name="Use"/>, and the words of its <paramref name="Answers"/> where it asks.
/// </summary>
/// <param name="Title">What the item is called; empty for a notice, which is how one is told.</param>
/// <param name="Use">How the item is used, or the notice's lines: paragraphs, each its pieces.</param>
/// <param name="Description">What the item is, in paragraphs likewise.</param>
/// <param name="Picture">What the item looks like; null where it has no picture, and for a notice.</param>
/// <param name="Answers">What its two answers say; null for a message that asks nothing.</param>
public sealed record BandMessage(
    string Title, IReadOnlyList<IReadOnlyList<BandPiece>> Use, IReadOnlyList<IReadOnlyList<BandPiece>> Description, Texture2D? Picture = null, (string Yes, string No)? Answers = null)
{
    /// <summary>Whether it is a notice, not an item's.</summary>
    public bool IsNotice => Title.Length == 0;
}
