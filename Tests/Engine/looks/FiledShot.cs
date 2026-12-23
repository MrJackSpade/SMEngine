using Engine.Actors;

namespace Engine.Tests.Looks;

/// <summary>A shot of a kind with a data file of its own, <c>shots/pellet.json</c>, which a look may draw it by (#5311).</summary>
public partial class FiledShot : Projectile
{
    /// <inheritdoc/>
    protected override string LookFile => "shots/pellet.json";
}
