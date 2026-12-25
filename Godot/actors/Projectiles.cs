using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>Plain projectiles made in code, of no kind of shot a data file gives (<see cref="ShotType"/>).</summary>
public static class Projectiles
{
    /// <summary>A projectile delivering <paramref name="hit"/>, launched from <paramref name="at"/> at <paramref name="velocity"/>.</summary>
    /// <param name="hit">The hit it delivers.</param>
    /// <param name="at">Its centre as it is launched.</param>
    /// <param name="velocity">Its launch speed.</param>
    /// <param name="settings">How it behaves.</param>
    /// <param name="launcher">Whatever launched it, which it never hits.</param>
    public static Projectile Of(Hit hit, PixelPosition at, PixelVelocity velocity, ProjectileSettings settings, ICollisionOwner? launcher)
    {
        var projectile = new Projectile { Name = "Projectile" };
        projectile.Launch(hit, at, velocity, settings, launcher);
        return projectile;
    }
}
