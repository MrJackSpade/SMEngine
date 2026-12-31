using Engine.Actors;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Engine.Looks;

/// <summary>An enemy as a look sees it (#5311): where it is, what it is, how it shows and whether it can be shot, and nothing to change.</summary>
/// <param name="enemy">The enemy seen, in the room.</param>
[ModKind("seen_enemy", ForLooks = true)]
public sealed partial class SeenEnemy(Enemy enemy) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => enemy;

    /// <summary>Its id (#5936): the same in every game played with the same mods, so that one game can name it to another; -1 for one in no world's room.</summary>
    [ForMods]
    private long Id => enemy.Id;

    /// <summary>Where the enemy is in the room.</summary>
    [ForMods]
    private PixelPosition Position => enemy.Position;

    /// <summary>The rectangle of the enemy's own body in the room; nil for one with none.</summary>
    [ForMods]
    private LookRect? Body => enemy.OwnRect is { } own ? LookRect.Of(own) : null;

    /// <summary>The enemy's definition, by its file's path, as <c>enemies/crawler.json</c>.</summary>
    [ForMods]
    private string Definition => enemy.DataFile;

    /// <summary>
    /// The boss it is, by the name its definition's file has, as <c>giant</c>, while the room's fight with it goes on
    /// and it has risen to it: one that sits or lies as the fight starts once it is on its feet, any other from the
    /// fight's start. Nil for any other enemy, and for a boss before that and once it is beaten.
    /// </summary>
    [ForMods]
    private string? Boss => enemy.HasRisenToFight && enemy.Room.Objects.OfType<BossEncounter>().Any(fight => fight.HasStarted && !fight.IsFinished && fight.GetNodeOrNull(fight.Boss) == enemy)
        ? Path.GetFileNameWithoutExtension(enemy.DataFile) : null;

    /// <summary>The pictures it shows now, in the order it draws them, wherever they lie in the room; none while it shows none.</summary>
    [ForMods]
    internal IReadOnlyList<SeenPicture> Pictures => [.. enemy.Visuals.Select(visual => SeenPicture.Of(visual, enemy.Room)).OfType<SeenPicture>()];

    /// <summary>
    /// Whether a shot of the player's can hit it now, on a part of it the display shows. Nil while it has no part to be hit or to touch
    /// with at all, as a boss still fading in may.
    /// </summary>
    [ForMods]
    private bool? Hittable
    {
        get
        {
            Collider[] parts = [.. EntityNode.CollidersOf(enemy).Where(part => part.Enabled && part.Role is ColliderRole.Hurtbox or ColliderRole.Hitbox)];
            if (parts.Length == 0)
                return null;
            PixelRect shown = enemy.Room.Shown.RectOf(enemy.Room.Camera);
            return enemy.IsHitBy(HitSide.Player) && parts.Any(part => part.Role == ColliderRole.Hurtbox && part.RoomRect.Overlaps(shown));
        }
    }
}
