using Engine.Actors.Components;
using Engine.Mods;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A steam vent: a hazard whose timeline puffs a jet of steam one way and rests. It is the one owner of
/// whether it jets now and which way (<see cref="Jetting"/>, <see cref="Way"/>), which its steam in depth draws by
/// (<see cref="Engine.World.Effects.SteamJet"/>) and a look that draws in its place is handed (<see cref="SeenSteamVent"/>, #5311). Whether it
/// jets is read from the name of the picture its timeline shows now, here alone: a picture whose name says "jet" (bursting,
/// lengthening, full) is its jet. The way it points is its scene's to say (<see cref="Points"/>), one for each way.
/// </summary>
/// <remarks>
/// Its pictures are drawn jetting left, or up. The scene of one that jets right has its visual turned over left for right,
/// and that of one that jets down top for bottom, by a scale of exactly -1, so that each pixel lies on a pixel (#5512).
/// </remarks>
[ModOverridable]
public partial class SteamVent : Hazard
{
    /// <summary>What a look sees of it, once asked.</summary>
    private SeenSteamVent? _seenVent;

    /// <summary>The way its jet points: a step of one left, right, up or down.</summary>
    [Export]
    public virtual Vector2I Points { get; set; } = Vector2I.Up;

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        if (Points.LengthSquared() != 1)
            throw new InvalidOperationException($"The steam vent \"{Name}\" points {Points}, which is not a step of one left, right, up or down.");
        base.OnEnterRoom();
    }

    /// <summary>The name of the picture it shows now, without its folder or kind; empty while it shows none.</summary>
    protected virtual string ShownName
    {
        get
        {
            ActorVisual visual = EntityNode.ChildrenOf<ActorVisual>(this).FirstOrDefault() ?? throw new InvalidOperationException($"The steam vent \"{Name}\" has no visual.");
            return visual.IsVisibleInTree() && visual.ShownPicture is not null ? Path.GetFileNameWithoutExtension(visual.Picture) : "";
        }
    }

    /// <summary>Whether it jets now: its timeline shows its jet, bursting, lengthening or full.</summary>
    public virtual bool Jetting => ShownName.Contains("_jet", StringComparison.Ordinal);

    /// <summary>The way its jet points, a step of one across or down; none while it shows no picture.</summary>
    public virtual Vector2? Way => ShownName.Length == 0 ? null : (Vector2)Points;

    /// <summary>What a look that draws in its place sees of it: where it is, what it is, whether it jets now and which way.</summary>
    public override object Seen => _seenVent ??= new SeenSteamVent(this);
}
