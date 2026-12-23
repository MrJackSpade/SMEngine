using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// What the game tells looks has happened (#5311), by name, each answered by a look's code that gives <c>on_&lt;name&gt;</c>:
/// for a look alone, as nothing of play follows them. A look is told them after the update they happened in. Each is given
/// where it happened and then one table of its facts, as they were when it happened: <c>on_&lt;name&gt;(self, x, y, facts)</c>.
/// What the game
/// shows by a name of its own choosing, as a bridge breaking, is a cue (<see cref="World.Room.Shows(string, Engine.Shared.PixelPosition)"/>), answered by
/// <c>on_cue</c>.
/// </summary>
[ModNames("Look signals")]
public static class LookSignals
{
    /// <summary>The player came down onto the ground, at their feet: <c>on_player_landed(self, x, y, landing)</c>, how fast (<see cref="LandingFacts"/>).</summary>
    public const string PlayerLanded = "player_landed";

    /// <summary>
    /// The player jumped off a wall, at the bottom of their body on the side of the wall, which is behind the way they face:
    /// <c>on_player_wall_jumped(self, x, y, jump)</c>, with their body as they jumped (<see cref="WallJumpFacts"/>).
    /// </summary>
    public const string PlayerWallJumped = "player_wall_jumped";

    /// <summary>The player's feet went into the room's liquid, where they crossed its surface: <c>on_player_entered_liquid(self, x, y, liquid)</c>, its kind (<see cref="LiquidFacts"/>).</summary>
    public const string PlayerEnteredLiquid = "player_entered_liquid";

    /// <summary>The player's feet came out of the room's liquid, where they crossed its surface: <c>on_player_left_liquid(self, x, y, liquid)</c>, its kind (<see cref="LiquidFacts"/>).</summary>
    public const string PlayerLeftLiquid = "player_left_liquid";

    /// <summary>
    /// The room hurt the player by its heat or its liquid, told once for each update it does, at the middle of their body:
    /// <c>on_player_burned(self, x, y, burn)</c>, with what of the room hurt them (<see cref="BurnFacts"/>).
    /// </summary>
    public const string PlayerBurned = "player_burned";

    /// <summary>
    /// A block of the room's terrain broke, told once for each of its tiles, at the tile's middle:
    /// <c>on_block_broke(self, x, y, breaking)</c>, with the picture the tile stood in and its colours, and the kinds of the hit
    /// that broke it (<see cref="BreakFacts"/>).
    /// </summary>
    public const string BlockBroke = "block_broke";

    /// <summary>
    /// An enemy died, where it stood: <c>on_enemy_died(self, x, y, death)</c>, with its body, its definition and the death
    /// its remains play (<see cref="DeathFacts"/>).
    /// </summary>
    public const string EnemyDied = "enemy_died";

    /// <summary>An enemy was frozen, where it stands: <c>on_enemy_frozen(self, x, y, enemy)</c>, with its body and colours (<see cref="ThingFacts"/>).</summary>
    public const string EnemyFrozen = "enemy_frozen";

    /// <summary>
    /// An enemy stopped being frozen and lives on, where it stands: <c>on_enemy_thawed(self, x, y, enemy)</c>, with its body and
    /// colours (<see cref="ThingFacts"/>). One that dies frozen is told its death alone.
    /// </summary>
    public const string EnemyThawed = "enemy_thawed";

    /// <summary>
    /// An item the player took left the room, as its message closed, at the middle of where it lay:
    /// <c>on_item_taken(self, x, y, item)</c>, with what of the room it took up and its colours (<see cref="ThingFacts"/>).
    /// </summary>
    public const string ItemTaken = "item_taken";

    /// <summary>
    /// A drop was left in the room, at the middle of what of the room it takes up: <c>on_drop_made(self, x, y, made)</c>, with
    /// the drop as a look sees it and the enemy it came from, where one did (<see cref="DropFacts"/>).
    /// </summary>
    public const string DropMade = "drop_made";

    /// <summary>
    /// The player took a drop, at the middle of where it lay: <c>on_drop_taken(self, x, y, drop)</c>, with what of the room it
    /// took up and its colours (<see cref="ThingFacts"/>). One whose time ran out is told <see cref="DropRanOut"/>.
    /// </summary>
    public const string DropTaken = "drop_taken";

    /// <summary>
    /// A drop's time ran out, untaken, at the middle of where it lay: <c>on_drop_ran_out(self, x, y, drop)</c>, with what of the
    /// room it took up and its colours (<see cref="ThingFacts"/>).
    /// </summary>
    public const string DropRanOut = "drop_ran_out";

    /// <summary>Every signal the game tells looks of.</summary>
    internal static readonly IReadOnlyList<string> All =
    [
        PlayerLanded, PlayerWallJumped, PlayerEnteredLiquid, PlayerLeftLiquid, PlayerBurned, BlockBroke, EnemyDied, EnemyFrozen, EnemyThawed, ItemTaken,
        DropMade, DropTaken, DropRanOut,
    ];
}
