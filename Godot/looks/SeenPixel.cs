using Engine.Mods;

namespace Engine.Looks;

/// <summary>A pixel of a picture a thing of the game showed, as a look sees it (<see cref="SeenPicture"/>, #5311).</summary>
/// <param name="X">How far across the room it was drawn.</param>
/// <param name="Y">How far down the room it was drawn.</param>
/// <param name="Colour">Its colour as shown.</param>
[ModRecord("seen_pixel")]
public sealed record SeenPixel(int X, int Y, LookColour Colour);
