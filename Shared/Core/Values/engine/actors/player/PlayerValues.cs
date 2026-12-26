namespace Engine.Values;

/// <summary>What the data file of a player gives it.</summary>
[Engine.Json.JsonSerializable]
public partial class PlayerValues
{
    /// <summary>The file of code, by its path in the mod, whose functions take the place of the player's own of their names, from the next time play is begun; what it has none of goes on as the player's own.</summary>
    public string? Code { get; set; }

    /// <summary>The file of code of each of the player's states that has one, by the state's name in the reference, as "running_state": its functions take the place of the state's own of their names, from the next time the state is begun.</summary>
    public Dictionary<string, string>? States { get; set; }

    /// <summary>How far the body reaches to each side of its middle, in pixels.</summary>
    public int HalfWidth { get; set; } = 5;

    /// <summary>How many updates a knockback lasts.</summary>
    public int KnockbackUpdates { get; set; } = 12;

    /// <summary>
    /// The most whole pixels one move of the player's own across goes, either way: its own speed with whatever is given
    /// it from outside, a carry or a push, counted together. Only the whole pixels are held to it; the move's part of a
    /// pixel is kept.
    /// </summary>
    public int MostWholeAcross { get; set; } = 15;

    /// <summary>How many updates after being hurt the player cannot be hurt again.</summary>
    public int InvincibleUpdates { get; set; } = 60;

    /// <summary>
    /// How many updates each picture of turning around on the ground is held, in order: the turn lasts as long as they
    /// do. None turns at once.
    /// </summary>
    public int[] TurnPictures { get; set; } = [];

    /// <summary>
    /// The effect left at the player's feet on landing, by the data file of its timeline; empty for none.
    /// </summary>
    public string LandEffect { get; set; } = "";

    /// <summary>The most pixels climbed for each pixel moved across a slope.</summary>
    public int ClimbPerPixel { get; set; } = 2;

    /// <summary>The energy the player starts a new game able to hold, and with.</summary>
    public int StartingEnergy { get; set; } = 99;

    /// <summary>
    /// The most of each other amount the player starts a new game able to hold, by the amount's name, holding none of it:
    /// a currency, or an item held by count. None for a player who starts able to hold energy alone.
    /// </summary>
    public Dictionary<string, int>? StartingCapacities { get; set; }

    /// <summary>How many slots the player's loadout has; none for no loadout.</summary>
    public int? LoadoutSlots { get; set; }

    /// <summary>For how many updates after walking off a floor the jump pressed still jumps as from the ground; none for no such grace.</summary>
    public int? LedgeGraceUpdates { get; set; }

    /// <summary>
    /// A jump pressed in the air, held on or let go, counts as pressed afresh on the update after the player lands when
    /// it was pressed no more than this many updates before that update; none for a press that is not kept.
    /// </summary>
    public int? JumpPressBufferUpdates { get; set; }

    /// <summary>Whether a dash that has become momentum is lost as the dash action is let go; none for one that is kept.</summary>
    public bool? DashEndsWhenLetGo { get; set; }

    /// <summary>The action whose press dodges, by name: a short burst ahead during which no hit lands on the player. None for no dodge.</summary>
    public string? DodgeAction { get; set; }

    /// <summary>How many pixels an update a dodge moves; none for no dodge.</summary>
    public double? DodgeSpeed { get; set; }

    /// <summary>How many updates a dodge lasts; none for no dodge.</summary>
    public int? DodgeUpdates { get; set; }

    /// <summary>What the player must be able to do to dodge, by its name in the inventory; none for nothing.</summary>
    public string? DodgeNeeds { get; set; }

    /// <summary>The player's swing; none for a player who has none.</summary>
    public SwingData? Swing { get; set; }

    /// <summary>Whether the player can crouch.</summary>
    public bool CanCrouch { get; set; } = true;

    /// <summary>Whether pressing down while running crouches; when not, the player runs on.</summary>
    public bool CrouchWhileRunning { get; set; } = true;

    /// <summary>Whether the player can take the low form.</summary>
    public bool CanCrawl { get; set; }

    /// <summary>Whether the player can jump while in the low form.</summary>
    public bool CanJumpWhileCrawling { get; set; }

    /// <summary>
    /// The equipment that must be switched on for the player to take the low form; empty when none is needed.
    /// </summary>
    public string CrawlNeeds { get; set; } = "";

    /// <summary>
    /// The equipment that must be switched on for the player to jump while in the low form; empty when none is needed.
    /// </summary>
    public string JumpWhileCrawlingNeeds { get; set; } = "";

    /// <summary>
    /// How near a wall must be, in pixels, for the player to jump off it. A game's player may find the wall its own way.
    /// </summary>
    public int WallJumpReach { get; set; } = 1;

    /// <summary>For how many updates a dash at its full speed, once stored, is kept to launch the player; none for a player who stores no dash.</summary>
    public int? StoredDashUpdates { get; set; }

    /// <summary>The speed a stored dash launches the player at, in pixels an update.</summary>
    public double? StoredDashLaunchSpeed { get; set; }

    /// <summary>For how many updates a blast of the player's own throws them, as a knockback throws them, without hurting; none for not at all.</summary>
    public int? OwnBlastThrowUpdates { get; set; }

    /// <summary>Whether the player, in the air with a wall within <see cref="WallJumpReach"/>, jumps off it as the jump is pressed.</summary>
    public bool? CanWallJump { get; set; }

    /// <summary>What the player must be able to do to jump off a wall, by its name in the inventory; none for nothing.</summary>
    public string? WallJumpNeeds { get; set; }

    /// <summary>How many times the player may jump again in the air before they next stand on the ground; none for never.</summary>
    public int? AirJumps { get; set; }

    /// <summary>What the player must be able to do to jump again in the air, by its name in the inventory; none for nothing.</summary>
    public string? AirJumpNeeds { get; set; }

    /// <summary>How many updates each picture of crouching down is held, in order; none crouches at once.</summary>
    public int[] CrouchPictures { get; set; } = [];

    /// <summary>
    /// How many updates each picture of standing up from a crouch is held, in order; none stands at once.
    /// </summary>
    public int[] StandPictures { get; set; } = [];

    /// <summary>
    /// How many updates each picture of taking the low form is held, in order; none takes it at once.
    /// </summary>
    public int[] CrawlEnterPictures { get; set; } = [];

    /// <summary>
    /// How many updates each picture of leaving the low form is held, in order; none leaves it at once.
    /// </summary>
    public int[] CrawlLeavePictures { get; set; } = [];

    /// <summary>
    /// How many updates each picture of the player's settling after landing on their feet is held, in order. Settled, a
    /// jump already held may once more count as pressed afresh, where the game gives the player that.
    /// </summary>
    public int[] LandingPictures { get; set; } = [];

    /// <summary>
    /// How many updates each picture of a jump's gathering is held, in order: a jump from the ground gathers itself
    /// that long, moving nothing, before it rises.
    /// </summary>
    public int[] JumpStartPictures { get; set; } = [];

    /// <summary>
    /// A jump still held as the player lands or finishes a turn counts as pressed afresh on the next update when it has
    /// been held for fewer updates than this; zero for no such thing.
    /// </summary>
    public int JumpBufferUpdates { get; set; }

    /// <summary>
    /// The upward speed a jump is cut to when the jump action is let go early, as a number of pixels.
    /// </summary>
    public double JumpCutSpeed { get; set; } = 1;

    /// <summary>The upward speed the low form bounces with on landing from a fast fall; zero for no bounce.</summary>
    public double CrawlBounceSpeed { get; set; }

    /// <summary>The upward speed of the low form's second bounce, which follows its first.</summary>
    public double CrawlSecondBounceSpeed { get; set; }

    /// <summary>The least falling speed, in whole pixels, at which the low form bounces on landing.</summary>
    public int CrawlBounceFallSpeed { get; set; } = 3;

    /// <summary>The equipment that, switched on, gives jumps their boosted speeds; empty when nothing does.</summary>
    public string JumpBoostNeeds { get; set; } = "";

    /// <summary>
    /// The action that, held while running, builds a dash: speed on top of running that is kept as momentum through the
    /// air. Empty when the player cannot dash.
    /// </summary>
    public string DashAction { get; set; } = "";

    /// <summary>The speed a dash gains each update, as a number of pixels.</summary>
    public double DashAcceleration { get; set; } = 0.0625;

    /// <summary>The most speed a dash adds.</summary>
    public double DashCap { get; set; } = 2;

    /// <summary>The equipment that, switched on, raises the most speed a dash adds; empty when nothing does.</summary>
    public string DashBoostNeeds { get; set; } = "";

    /// <summary>The most speed a dash adds while that equipment is switched on.</summary>
    public double BoostedDashCap { get; set; } = 2;

    /// <summary>
    /// How far the body reaches above and below its middle in each form, in pixels, by the form's name. The engine's
    /// states use "standing", "crouching" and "crawling"; a game's own states may add forms.
    /// </summary>
    public Dictionary<string, int> Forms { get; set; } = [];

    /// <summary>How the player moves in each medium, by its name. One of them is named "air".</summary>
    public Dictionary<string, PlayerMediumData> Mediums { get; set; } = [];

    /// <summary>
    /// The aims in which a turn begun standing takes no jump: a jump pressed during it starts none, and the turn runs
    /// its time out. The way held still keeps it reversing, as in any turn.
    /// </summary>
    public List<Aim> JumplessTurnAims { get; set; } = [];

    /// <summary>
    /// The timelines the player is shown by, each by its name: a look's, then the way faced, then the aim
    /// ("standing_right_up"), or with less of that where there is none so exact, and those passed through from one look to
    /// another ("falling_to_standing_right").
    /// </summary>
    public Dictionary<string, TimelineData>? Timelines { get; set; }

    /// <summary>
    /// Where the player's shots leave them, from their own place, by stance, facing and aim; a shot for which none is
    /// given leaves from the edge of the body. The plain player's stances are "standing" and "running".
    /// </summary>
    public Dictionary<string, Dictionary<string, Dictionary<string, Point>>>? Muzzles { get; set; }

    /// <summary>
    /// The player's armours, the strongest first: the first whose ability they have divides the damage of a hit and of
    /// what goes on hurting them. None for a player without armour.
    /// </summary>
    public List<ArmourData>? Armours { get; set; }

    /// <summary>The energy at or below which the player is low on it, and is warned.</summary>
    public int LowEnergy { get; set; }

    /// <summary>
    /// The amount that is the player's reserve: with their energy gone and any of it left, it is poured into their
    /// energy and they live. None for a player with none.
    /// </summary>
    public string? ReserveAmount { get; set; }

    /// <summary>For each source of ongoing damage, the equipment any of which, switched on, cancels it.</summary>
    public Dictionary<string, List<string>>? OngoingDamageCancelledBy { get; set; }
}
