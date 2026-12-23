using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// One of the last splashes thrown up of a room's liquid, as a look sees it (<see cref="SeenLiquid"/>, #5478): where feet broke its surface or
/// a head came up through it, or a little spray as feet came out or waded.
/// </summary>
/// <param name="X">Where along the surface it began.</param>
/// <param name="At">When it began, by the look clock in seconds, as <c>self:time()</c> gives it.</param>
/// <param name="High">How high it throws, in pixels; nought for a place no splash has been thrown in yet.</param>
/// <param name="Along">How fast what threw it went along the surface, in pixels an update, to the right more than nought.</param>
/// <param name="Reach">How far the body that threw it reaches to each side of its middle.</param>
/// <param name="Down">How fast the body went down through the surface, in pixels an update; less than nought going up, and nought for the spray of wading.</param>
/// <param name="Spray">Whether it is spray, and not the splash of feet going in or a head coming up.</param>
/// <param name="Update">The update of the look clock it began on, as <c>self:updates()</c> counts them.</param>
[ModRecord("liquid_splash")]
public sealed record LiquidSplash(double X, double At, double High, double Along, double Reach, double Down, bool Spray, long Update);
