using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// A page of words the game shows in the style of the HUD, as a look of the HUD draws it (<c>draw_page</c>, #5311): its words are in
/// the picture the look's pens read the HUD by. Its places are in the pixels of the screen it is shown on.
/// </summary>
/// <param name="Name">Which page it is, by [its name](names.md#pages-in-the-huds-style).</param>
/// <param name="Lines">Its lines, from its top, each with the place it takes up.</param>
/// <param name="ShownFor">The updates since it began to be shown.</param>
/// <param name="Within">In how many updates from then it is to be wholly shown; nil where each line comes in its own time.</param>
/// <param name="EndingFor">The updates since it began to go; nil until it does.</param>
/// <param name="View">All of the display, which the stage it is shown on fills in.</param>
[ModRecord("hud_page")]
public sealed record HudPage(string Name, IReadOnlyList<HudLine> Lines, double ShownFor, double? Within, double? EndingFor, LookRect? View = null);

/// <summary>A line of a page of words (<see cref="HudPage"/>).</summary>
/// <param name="X">How far across its left edge is.</param>
/// <param name="Y">How far down its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
/// <param name="From">How many updates after the page began to be shown the line begins to be written.</param>
[ModRecord("hud_line")]
public sealed record HudLine(double X, double Y, double Width, double Height, double From);
