namespace Engine.Looks;

/// <summary>
/// What the game works out of a room's liquid being stirred, by the player and the enemies going through it, for the looks that draw it
/// (<see cref="SeenLiquid.Stirred"/>, #5478): asked only as a look asks, and nothing of play.
/// </summary>
internal interface ILiquidStirred
{
    /// <summary>How the liquid is thrown up.</summary>
    LiquidSplashing Splashing { get; }

    /// <summary>The last splashes thrown, each in its place.</summary>
    IReadOnlyList<LiquidSplash> Splashes { get; }

    /// <summary>When the last of the splashes is over, by the look clock in seconds; -1 where none has been thrown.</summary>
    double SplashesUntil { get; }

    /// <summary>What the splashes threw up that has yet to land, or has landed within the last few updates.</summary>
    IReadOnlyList<LiquidDrop> Drops { get; }

    /// <summary>The bodies at the liquid, the player's first.</summary>
    IReadOnlyList<LiquidBody> Bodies { get; }

    /// <summary>The last points of the player's way under it, each in its place; none for a liquid they leave no way through.</summary>
    IReadOnlyList<LiquidWayPoint> Way { get; }

    /// <summary>When the last of what the player left along that way is over, by the look clock in seconds; -1 where no point has been laid.</summary>
    double WayUntil { get; }
}
