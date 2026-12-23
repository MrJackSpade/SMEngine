using Engine.Mods;

namespace Engine.Looks;

/// <summary>One of the last points of the player's way under a room's water, as a look sees it (<see cref="SeenLiquid"/>, #5478).</summary>
/// <param name="X">How far across the room the middle of their body was.</param>
/// <param name="Y">How far down the room it was.</param>
/// <param name="At">When they passed, by the look clock in seconds, as <c>self:time()</c> gives it.</param>
/// <param name="Speed">How fast they went there, in pixels an update; nought for a place no point has been laid in yet.</param>
[ModRecord("liquid_way_point")]
public sealed record LiquidWayPoint(double X, double Y, double At, double Speed);
