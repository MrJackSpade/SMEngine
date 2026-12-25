namespace Engine.Values;

/// <summary>A kind of shot something fires: the hit it delivers and the projectile that carries it.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ShotData
{
    /// <summary>The file of code, by its path in the mod, whose functions take the place of its projectile's own of their names; what it has none of goes on as its projectile's own.</summary>
    public string? Code { get; set; }

    /// <summary>The damage it does.</summary>
    public int Damage { get; set; }

    /// <summary>The kinds of hit it carries; contact alone when not given.</summary>
    public List<string>? Kinds { get; set; }

    /// <summary>How fast it is launched.</summary>
    public Pixels? Speed { get; set; }

    /// <summary>The sound of it being fired.</summary>
    public string? Sound { get; set; }

    /// <summary>The scene of its projectile; the plain projectile when not given.</summary>
    public string? Scene { get; set; }

    /// <summary>How its projectile behaves.</summary>
    public ProjectileData? Projectile { get; set; }
}
