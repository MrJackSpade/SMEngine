using Engine.Mods;

namespace Engine.Looks;

/// <summary>A bit a look took back from the engine's bits (<c>self:take_back</c>, #5311), as it was then.</summary>
/// <param name="X">How far across the room the whole pixel it lay at is.</param>
/// <param name="Y">How far down the room that pixel is.</param>
/// <param name="Colour">Its colour as it had cooled.</param>
/// <param name="Alpha">How much of it was drawn, from 0 to 1, as it had cooled.</param>
[ModRecord("bit_taken")]
public sealed record BitTaken(int X, int Y, LookColour Colour, double Alpha);
