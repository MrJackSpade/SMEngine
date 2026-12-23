using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// What the HUD shows, as a look of the HUD sees it (#5311), as the HUD was last brought up to date. Its places are in the HUD's
/// own pixels, which are the display's, with nought at the corner of the standard screen.
/// </summary>
/// <param name="View">All of the display.</param>
/// <param name="Parts">What the HUD always shows, each part's place: the energy, what is carried, and the map, in that order.</param>
/// <param name="Top">The place at the top of the display for what the HUD shows now and then, as a countdown.</param>
/// <param name="Countdown">An escape's countdown; nil while none shows.</param>
/// <param name="Selected">The icon of the item selected; nil while none is, or while the weapon readout shows it instead.</param>
/// <param name="Carried">What the player carries of the things the HUD has an icon for, each by its name, as
/// <c>big_rockets</c>, in the order of the icons, whether or not the weapon readout shows them instead; none while they
/// carry none.</param>
/// <param name="Works">The work the room's stations are at, as a save or a recharge; none while none is at any.</param>
/// <param name="LowEnergy">Whether the energy is low enough for the game to warn of it.</param>
/// <param name="Update">The update of play the HUD shows.</param>
/// <param name="HurtAt">The update of play on which something last hit the player; what the room takes, by its heat or its liquid, is no hit.</param>
/// <param name="Pausing">Whether the game is about to be paused.</param>
/// <param name="Death">The player's death, while it is played, as far as it has come now; nil while they live.</param>
/// <param name="Pause">The pause coming on, shown or going, as it is now; nil while play is not paused.</param>
/// <param name="Stations">The stations of the room, at work or not, in the order they stand in its file; none in a room with none.</param>
/// <param name="Raining">Whether rain falls on the room now, by the conditions of the room's own rain, whichever look draws it.</param>
/// <param name="Energy">The player's energy as the HUD draws it.</param>
/// <param name="Map">The map of the area the player is in; nil in a room on no map.</param>
/// <param name="Moved">How far the HUD lies from its place as it moves with the player, for the look to draw it there; the HUD's picture and the places told are at rest.</param>
/// <param name="Name">The name of the area, the station or the boss the player has come to, as it shows now, for the look to draw; nil while none is due, or something else has its place.</param>
[ModRecord("hud")]
public sealed record HudFacts(LookRect View, IReadOnlyList<HudPart> Parts, HudTop Top, HudCountdown? Countdown, HudItem? Selected, IReadOnlyList<string> Carried, IReadOnlyList<HudWork> Works,
    bool LowEnergy, double Update, double HurtAt, bool Pausing, HudDeath? Death, HudPause? Pause,
    IReadOnlyList<HudStation> Stations, bool Raining, HudEnergy Energy, SeenMap? Map, HudMoved Moved, HudNaming? Name);

/// <summary>The player's death as it is played (<see cref="HudFacts"/>), by the updates of the game: the look clock holds through most of it.</summary>
/// <param name="PlayedFor">The updates since their energy ran out: 1 as the first of them is shown.</param>
/// <param name="EndingFor">The updates since they began to go, as what they wear breaks up, no longer counted once they
/// are gone; nil until they do.</param>
[ModRecord("hud_death")]
public sealed record HudDeath(double PlayedFor, double? EndingFor);

/// <summary>A pause as it comes on and goes (<see cref="HudFacts"/>): the screen darkens over play, the pause screen comes out of the dark, and each goes as it came.</summary>
/// <param name="Dimmed">How far play has darkened for it, from 0 to 1: wholly while the pause screen shows.</param>
/// <param name="Shown">How far the pause screen has come out of the dark, from 0 to 1.</param>
/// <param name="Going">Whether it is going, play being gone back to, rather than coming on or shown.</param>
[ModRecord("hud_pause")]
public sealed record HudPause(double Dimmed, double Shown, bool Going);

/// <summary>The player's energy as the HUD draws it now (<see cref="HudFacts"/>), each thing it draws of it by the rectangle it takes up within its dark edge.</summary>
/// <param name="Tanks">The tanks, the first to fill first; none while there are none.</param>
/// <param name="Figures">The two figures, the tens first.</param>
/// <param name="Reserves">The tanks of the reserve, the first to fill first; none while there are none, or where the
/// HUD draws none, as with the weapon readout off.</param>
/// <param name="Auto">The mark that says the reserves refill the energy by themselves; nil while it is not drawn.</param>
/// <param name="Amount">How much energy there is.</param>
/// <param name="Shown">The value it shows as: what there is, or, while it rolls to a new amount as a counter's wheels turn, where it has got to, between two whole values.</param>
[ModRecord("hud_energy")]
public sealed record HudEnergy(IReadOnlyList<LookRect> Tanks, IReadOnlyList<LookRect> Figures, IReadOnlyList<LookRect> Reserves, LookRect? Auto, double Amount, double Shown);

/// <summary>A part of what the HUD always shows (<see cref="HudFacts"/>).</summary>
/// <param name="X">How far across its left edge is.</param>
/// <param name="Y">How far down its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
/// <param name="Glows">Whether what is drawn in it brings a glow of its own.</param>
[ModRecord("hud_part")]
public sealed record HudPart(double X, double Y, double Width, double Height, bool Glows);

/// <summary>The place at the top of the display for what the HUD shows now and then (<see cref="HudFacts"/>).</summary>
/// <param name="X">How far across its middle is.</param>
/// <param name="Y">How far down it begins.</param>
/// <param name="UnderMap">Whether it is the place under the map, the icons of what is carried having the display's middle.</param>
[ModRecord("hud_top")]
public sealed record HudTop(double X, double Y, bool UnderMap);

/// <summary>An escape's countdown as the HUD shows it (<see cref="HudFacts"/>).</summary>
/// <param name="X">How far across its left edge is.</param>
/// <param name="Y">How far down its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
/// <param name="ShownFor">The updates of play since it came up.</param>
/// <param name="Left">What is left of it, in hundredths of a second.</param>
/// <param name="Bright">How many times as bright as it is it shows: more than 1 for a moment on each new second.</param>
[ModRecord("hud_countdown")]
public sealed record HudCountdown(double X, double Y, double Width, double Height, double ShownFor, double Left, double Bright);

/// <summary>How far the HUD lies from its place as it moves with the player (<see cref="HudFacts"/>), each part by its depth.</summary>
/// <param name="Energy">The energy, nearest the eye.</param>
/// <param name="Middle">What is carried, and what shows now and then, as a countdown.</param>
/// <param name="Map">The map, furthest from the eye.</param>
[ModRecord("hud_moved")]
public sealed record HudMoved(HudShift Energy, HudShift Middle, HudShift Map);

/// <summary>How far a part of the HUD lies from its place (<see cref="HudMoved"/>), in whole pixels.</summary>
/// <param name="X">How far across.</param>
/// <param name="Y">How far down.</param>
[ModRecord("hud_shift")]
public sealed record HudShift(double X, double Y);

/// <summary>The name of the area, the station or the boss the player has come to, as it shows now (<see cref="HudFacts"/>).</summary>
/// <param name="Lines">Its lines as they are now, a letter yet to settle a scrambled one or none; the line under a station's name last.</param>
/// <param name="Rules">The rules each side of it, as far as they have drawn outward; none before they begin, or where there is no room for them.</param>
/// <param name="RuleColour">The colour of its rules.</param>
/// <param name="Words">Its whole words.</param>
/// <param name="Under">The whole words of the line under a station's name, its area's; empty for any other.</param>
/// <param name="Boss">Whether it is a boss's.</param>
/// <param name="Reads">Whether it reads whole, each letter settled: a sound of it is due as it first does.</param>
/// <param name="Updates">The updates of play it has shown for.</param>
/// <param name="Lasts">The updates of play it shows for in all.</param>
/// <param name="Middle">How far across its middle is.</param>
/// <param name="Rule">How long each rule is once drawn; 0 where there is no room for them.</param>
/// <param name="TwoLines">Whether it is broken over two lines.</param>
/// <param name="UnderStrip">Whether it stands under the HUD's strip, where there is no place for it at the top.</param>
/// <param name="Takes">The rectangle it takes up, its rules wholly drawn, with a shadow under it and a clear space about it.</param>
[ModRecord("hud_name")]
public sealed record HudNaming(IReadOnlyList<HudNameLine> Lines, IReadOnlyList<LookRect> Rules, LookColour RuleColour, string Words, string Under, bool Boss, bool Reads,
    double Updates, double Lasts, double Middle, double Rule, bool TwoLines, bool UnderStrip, LookRect Takes);

/// <summary>A line of a name on the HUD (<see cref="HudNaming"/>).</summary>
/// <param name="Text">Its words as they are now.</param>
/// <param name="X">How far across they begin.</param>
/// <param name="Y">How far down their top lies.</param>
/// <param name="Lettering">The lettering they are written in, by its data file, as a pen takes it (<c>pen:words</c>).</param>
/// <param name="Colour">Their colour.</param>
[ModRecord("hud_name_line")]
public sealed record HudNameLine(string Text, double X, double Y, string Lettering, LookColour Colour);

/// <summary>An item's icon on the HUD (<see cref="HudFacts"/>).</summary>
/// <param name="X">How far across its left edge is.</param>
/// <param name="Y">How far down its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
/// <param name="Counted">Whether a count of it stands under it.</param>
[ModRecord("hud_item")]
public sealed record HudItem(double X, double Y, double Width, double Height, bool Counted);

/// <summary>A station of the room (<see cref="HudFacts"/>), in the room's pixels.</summary>
/// <param name="Does">What it does once it has worked: saves the game, reveals the area's map, or refills what the player carries.</param>
/// <param name="Refills">The amounts it fills, each by its name, as <c>rockets</c>; none for one that refills
/// nothing.</param>
/// <param name="X">How far across the room its left edge is.</param>
/// <param name="Y">How far down the room its top edge is.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How high it is.</param>
[ModRecord("hud_station")]
public sealed record HudStation(World.Objects.Station.Does Does, IReadOnlyList<string> Refills, double X, double Y, double Width, double Height);

/// <summary>A figure the HUD writes, as a look that draws the energy in the game's place is handed it.</summary>
/// <param name="Shows">The figure, from 0 to 9.</param>
/// <param name="X">How far across what lies within its picture's edge begins.</param>
/// <param name="Y">How far down it begins.</param>
/// <param name="Colour">The colour it is drawn in.</param>
[ModRecord("hud_figure")]
public sealed record HudFigure(int Shows, double X, double Y, LookColour Colour);

/// <summary>A figure of the lettering the HUD writes figures in.</summary>
/// <param name="Picture">Its picture, by its path, a pixel of dark edge all round it: the edge is drawn as it is, and what lies within in the figure's colour.</param>
/// <param name="Width">How wide the picture is, its edge included.</param>
/// <param name="Height">How high it is, its edge included.</param>
/// <param name="Glow">The picture of the glow about it, by its path, which reaches two pixels past the figure's each way and is added to what lies beneath; nil where it brings none.</param>
[ModRecord("hud_numeral")]
public sealed record HudNumeral(string Picture, double Width, double Height, string? Glow);

/// <summary>A tank of energy the HUD shows, as a look that draws the energy in the game's place is handed it.</summary>
/// <param name="Full">Whether it is full, as the game would draw it now.</param>
/// <param name="X">How far across what lies within its edge begins.</param>
/// <param name="Y">How far down it begins.</param>
[ModRecord("hud_tank")]
public sealed record HudTank(bool Full, double X, double Y);

/// <summary>What the HUD draws a full tank of energy with, or an empty one: a picture, or a square.</summary>
/// <param name="Picture">Its picture, by its path, a pixel of dark edge all round it; nil for a square, which has a dark edge about it, filled for a full tank and its sides alone, a pixel wide about the dark, for an empty one.</param>
/// <param name="Width">How wide what lies within its edge is.</param>
/// <param name="Height">How high that is.</param>
/// <param name="Colour">The colour a square is drawn in; white for a picture, drawn as it is.</param>
/// <param name="Glow">The picture of the glow about its picture, by its path, which reaches two pixels past the picture's edge each way and is added to what lies beneath; nil where it brings none, and for a square.</param>
[ModRecord("hud_tank_look")]
public sealed record HudTankLook(string? Picture, double Width, double Height, LookColour Colour, string? Glow);

/// <summary>What a station of the room is at (<see cref="HudFacts"/>).</summary>
/// <param name="Message">The message that says its work is done, by its name, as <c>save_completed</c>: which work it is.</param>
/// <param name="Done">How far along it is, from 0 to 1, which it is on the update it finishes.</param>
/// <param name="Tells">Whether the game leaves that message out, for the look to tell of it.</param>
[ModRecord("hud_work")]
public sealed record HudWork(string Message, double Done, bool Tells);
