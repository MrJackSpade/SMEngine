namespace Engine.Values;

/// <summary>What the data file of an enemy gives it.</summary>
[Engine.Json.JsonSerializable]
public partial class EnemyValues
{
    /// <summary>The scene a thing placed by this file is made from (<see cref="DefinitionData"/>); none for values no thing is placed by.</summary>
    public string? Scene { get; set; }

    /// <summary>The file of code, by its path in the mod, whose functions take the place of the enemy's own of their names; what it has none of goes on as the enemy's own.</summary>
    public string? Code { get; set; }

    /// <summary>How much damage destroys it.</summary>
    [Engine.Json.JsonName("health")]
    public int MaxHealth { get; set; } = 1;

    /// <summary>The damage it does to the player on contact; zero for none.</summary>
    public int ContactDamage { get; set; }

    /// <summary>How it answers hits of each kind, each answer by a name of its own, so that a mod may add one or change one by its name; every hit does its full damage when none are given.</summary>
    public Dictionary<string, ReactionData>? Reactions { get; set; }

    /// <summary>
    /// The answers a part of it may give a hit in place of its reactions, each by its name: the rules of one, of which
    /// the first a hit matches says what becomes of it. A pose gives one to a part, and a state to the whole enemy.
    /// </summary>
    public Dictionary<string, List<HitAnswerRuleData>>? Answers { get; set; }

    /// <summary>What it leaves behind when it is destroyed; nothing when not given.</summary>
    public DropTableData? Drops { get; set; }

    /// <summary>Its timelines, each by its name.</summary>
    public Dictionary<string, TimelineData>? Timelines { get; set; }

    /// <summary>The sizes of its colliders, each by its name; as its scene sizes them when not given.</summary>
    public Dictionary<string, Box>? Colliders { get; set; }

    /// <summary>How many updates it flashes on being hurt; 8 when not given.</summary>
    public int? HurtFlashUpdates { get; set; }

    /// <summary>The colours it shows while hurt.</summary>
    public Dictionary<string, Dictionary<string, string>>? HurtColours { get; set; }

    /// <summary>The colours it shows while frozen.</summary>
    public Dictionary<string, Dictionary<string, string>>? FrozenColours { get; set; }

    /// <summary>Whether it is drawn in front of the room's tiles.</summary>
    public bool? InFrontOfTiles { get; set; }

    /// <summary>Where it stands among what stands in the room; behind the player when not given.</summary>
    public Standing? Standing { get; set; }

    /// <summary>Whether it is held still while it is hurt; it is when not given.</summary>
    public bool? StunnedWhileHurt { get; set; }

    /// <summary>The sound of it being hurt.</summary>
    public string? HurtSound { get; set; }

    /// <summary>What it shows and sounds as a shot is spent on it doing nothing.</summary>
    public EnemyEffectData? Dud { get; set; }

    /// <summary>What it shows and sounds as it dies.</summary>
    public EnemyEffectData? Death { get; set; }

    /// <summary>The sound of it being put into each status, by the status.</summary>
    public Dictionary<string, string>? StatusSounds { get; set; }

    /// <summary>The shots it fires, each by its name.</summary>
    public Dictionary<string, ShotData>? Shots { get; set; }

    /// <summary>Where its pictures lie from its place.</summary>
    public Point? PictureOffset { get; set; }
}
