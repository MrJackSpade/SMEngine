using static Engine.World.PlacedKind;

namespace Engine.World.Effects;

/// <summary>The surroundings' looks a game's rooms may place by name; a game lists them among its own kinds (<see cref="Engine.Core.GameDefinition.PlacedKinds"/>).</summary>
public static class SurroundingKinds
{
    /// <summary>Every one of them.</summary>
    public static IReadOnlyList<PlacedKind> All { get; } =
    [
        Of<BoilingLiquid>(),
        Of<DrippingWater>(),
        Of<FallingSpores>(),
        Of<HeatGlow>(),
        Of<HeatShimmer>(),
        Of<ParticleRain>(),
        Of<RealFog>(),
        Of<RealWater>(),
    ];
}
