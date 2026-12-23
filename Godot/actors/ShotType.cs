using Engine.Collision;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Actors;

/// <summary>
/// A kind of shot something other than the player's weapons launches: the hit it delivers and how its projectile
/// behaves. An enemy's spit, a boss's fireball and the burst a bomb leaves on ending are all these.
/// </summary>
/// <remarks>
/// <code>
/// { "damage": 30, "kinds": ["bomb"], "speed": 2, "sound": "explosion", "scene": "",
///   "projectile": { "width": 32, "height": 32, "motion": "still", "lasts_updates": 8, "hits_each_update": true,
///                   "meeting_terrain": "passes_through_and_hits", "meeting_target": "passes_through", "view_margin": -1 } }
/// </code>
/// </remarks>
public sealed class ShotType
{
    /// <summary>The library the shot's scene is loaded from, which keeps it.</summary>
    private readonly ContentLibrary _content;

    /// <summary>A kind of shot of values already checked (<see cref="From"/>).</summary>
    /// <param name="damage">The damage of its hit, 0 or more.</param>
    /// <param name="kinds">The kinds its hit carries, at least one.</param>
    /// <param name="speed">How fast it is launched, for its launcher to use; nothing where the launcher decides.</param>
    /// <param name="sound">The sound of its launch, by name; empty for none.</param>
    /// <param name="scene">The scene of its projectile; empty for a plain one.</param>
    /// <param name="code">The file of a mod's code that behaves for its projectile; empty for none.</param>
    /// <param name="settings">How its projectile behaves.</param>
    /// <param name="content">Where its scene is loaded from.</param>
    private ShotType(int damage, IReadOnlyList<HitKind> kinds, Pixels speed, string sound, string scene, string code, ProjectileSettings settings, ContentLibrary content)
    {
        _content = content;
        Damage = damage;
        Kinds = kinds;
        Speed = speed;
        Sound = sound;
        Scene = scene;
        Code = code;
        Settings = settings;
    }

    /// <summary>The damage of the shot's hit.</summary>
    public int Damage { get; }

    /// <summary>The kinds the shot's hit carries.</summary>
    public IReadOnlyList<HitKind> Kinds { get; }

    /// <summary>How fast the shot is launched, for whoever launches it to use; zero when the launcher decides.</summary>
    public Pixels Speed { get; }

    /// <summary>The sound asked for as the shot is launched, by name; empty for none.</summary>
    public string Sound { get; }

    /// <summary>The scene of its projectile, when the projectile is a class of its own; empty for a plain projectile.</summary>
    public string Scene { get; }

    /// <summary>The file of a mod's code that behaves for its projectile (<see cref="Mods.ScriptedShot"/>); empty for one the game's own behaves for.</summary>
    public string Code { get; }

    /// <summary>How the shot's projectile behaves.</summary>
    public ProjectileSettings Settings { get; }

    /// <summary>The data file it was read from, by its path, which a look draws its projectiles by (#5311); empty for one made from data in code.</summary>
    public string File { get; private set; } = "";

    /// <summary>
    /// The kind of shot <paramref name="data"/> writes, whose projectile's scene and pictures are loaded from
    /// <paramref name="content"/> as the first of its shots is launched.
    /// </summary>
    /// <param name="data">The shot's values as its file writes them; one that lists no kinds is of <see cref="HitKind.Contact"/>.</param>
    /// <param name="content">The game's content, which the kind of shot keeps.</param>
    /// <exception cref="InvalidDataException">It gives a negative damage or a hit that carries no kind, or both a scene and code.</exception>
    public static ShotType From(ShotData data, ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(content);
        List<HitKind> kinds = data.Kinds is { } given ? [.. given.Select(kind => new HitKind(kind))] : [HitKind.Contact];
        if (data.Damage < 0 || kinds.Count == 0)
            throw new InvalidDataException("A shot gives a negative damage, or a hit that carries no kind.");
        if (data.Scene is not null && data.Code is not null)
            throw new InvalidDataException("A shot gives both a scene and code, either of which says how its projectile behaves.");
        return new ShotType(
            data.Damage,
            kinds,
            data.Speed ?? Pixels.Zero,
            data.Sound ?? "",
            data.Scene ?? "",
            data.Code ?? "",
            data.Projectile is { } projectile ? ProjectileSettings.From(projectile) : new ProjectileSettings(),
            content);
    }

    /// <summary>Reads the kind of shot in the data file at <paramref name="path"/>.</summary>
    /// <param name="content">The game's content, the mods played with laid over it.</param>
    /// <param name="path">The data file's path within the assets tree, as "player/shots/bomb_burst.json".</param>
    /// <exception cref="ContentException">The file is not a usable shot.</exception>
    public static ShotType Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        ShotData data = content.Data<ShotData>(path);
        return ContentLibrary.Made(path, () =>
        {
            ShotType made = From(data, content);
            made.File = path;
            return made;
        });
    }

    /// <summary>
    /// Makes the shot's projectile at <paramref name="at"/>, moving at <paramref name="velocity"/>, on
    /// <paramref name="side"/>, never hitting <paramref name="launcher"/>.
    /// </summary>
    /// <param name="at">Its centre as it is launched, in the room.</param>
    /// <param name="velocity">Its speed across and down, in pixels an update.</param>
    /// <param name="side">Whose shot it is, which says what it harms.</param>
    /// <param name="launcher">What launched it, which its hit passes by; null for nothing.</param>
    /// <param name="source">What the hit is said to come of (<see cref="Hit.Source"/>); null for nothing in particular.</param>
    /// <returns>The projectile, in no room yet.</returns>
    public Projectile Launch(PixelPosition at, PixelVelocity velocity, HitSide side, ICollisionOwner? launcher, object? source) =>
        LaunchDoing(Damage, at, velocity, side, launcher, source);

    /// <summary>
    /// Makes the shot's projectile as <see cref="Launch"/> does, with a hit of <paramref name="damage"/> in place of
    /// the shot's own: for fire that does the harm of what it came of.
    /// </summary>
    /// <param name="damage">The damage of its hit, 0 or more.</param>
    /// <param name="at">Its centre as it is launched, in the room.</param>
    /// <param name="velocity">Its speed across and down, in pixels an update.</param>
    /// <param name="side">Whose shot it is, which says what it harms.</param>
    /// <param name="launcher">What launched it, which its hit passes by; null for nothing.</param>
    /// <param name="source">What the hit is said to come of (<see cref="Hit.Source"/>); null for nothing in particular.</param>
    /// <returns>The projectile, in no room yet.</returns>
    public Projectile LaunchDoing(int damage, PixelPosition at, PixelVelocity velocity, HitSide side, ICollisionOwner? launcher, object? source)
    {
        if (damage < 0)
            throw new ArgumentOutOfRangeException(nameof(damage), damage, "A hit does no less than no damage.");
        var hit = new Hit(damage, side, [.. Kinds]) { Source = source, Direction = velocity.OverOneUpdate };
        Projectile projectile = Make();
        projectile.ShotFile = File;
        projectile.Launch(hit, at, velocity, Settings, launcher);
        return projectile;
    }

    /// <summary>Makes the shot's projectile: one of its scene, or a plain one.</summary>
    private Projectile Make()
    {
        if (Code.Length > 0)
            return new Mods.ScriptedShot(Code) { Name = "Projectile" };
        if (Scene.Length == 0)
            return new Projectile { Name = "Projectile" };
        Node root = _content.LoadScene(Scene).Instantiate();
        return root as Projectile
            ?? throw new InvalidOperationException($"The projectile scene \"{Scene}\" has a {root.GetType().Name} at its root, not a Projectile.");
    }
}
