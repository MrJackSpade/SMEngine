using Engine.Mods;

namespace Engine.Looks;

/// <summary>What a look is told of a tile of a block that broke (<see cref="LookSignals.BlockBroke"/>, #5311), as it stood before it broke.</summary>
/// <param name="Colours">The colours the tile was drawn in as it stood, the most used first (<see cref="Content.ContentLibrary.Palette"/>); none where it was drawn in none.</param>
/// <param name="Block">The rectangle of the whole block the tile was of.</param>
/// <param name="Picture">The picture the tile was drawn with as it stood, by its path, a tile's size, which a pen draws as it is (<c>pen:picture_part</c>); empty where it was drawn with none.</param>
/// <param name="Kinds">Every kind the hit that broke it carried, by its name, as <c>big_bomb</c>; none where no hit
/// broke it, as a block that crumbles under what stands on it.</param>
[ModRecord("breaking")]
public sealed record BreakFacts(IReadOnlyList<LookColour> Colours, LookRect Block, string Picture, IReadOnlyList<string> Kinds);
