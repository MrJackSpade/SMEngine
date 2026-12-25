using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Mods;

/// <summary>
/// An enemy whose behaviour is a mod's code (#4979): everything an enemy has is the base's, and each thing a particular
/// enemy adds is asked of the code its data names, by the function of its name. A function the code leaves out does as the
/// base does. Its definition names this class's scene, and its <c>colliders</c> are whatever the definition gives, each
/// with the role of its name.
/// </summary>
[ModKind("scripted_enemy")]
[ModOverridable]
public partial class ScriptedEnemy : Enemy
{
    /// <inheritdoc/>
    /// <remarks>What it does is its code's to say, all of it.</remarks>
    protected override void Behave() =>
        throw (this is IModded modded ? modded.Lacks("behave") : new InvalidOperationException($"{DataFile} names no code for the enemy \"{Name}\"."));

    /// <inheritdoc/>
    public override ScriptedEnemyValues Values => (ScriptedEnemyValues)base.Values;

    /// <inheritdoc/>
    protected override ScriptedEnemyValues NewValues() => new();

    /// <inheritdoc/>
    protected override void ReadValues(ContentLibrary content)
    {
        EntityNode.AddColliders(this, Values.Colliders);
        base.ReadValues(content);
        _poses = Values.Poses is { } poses ? ColliderPoses.From(poses, this) : null;
    }

    /// <summary>The count of places is the game's own enemies', and has no room kept for a mod's (#5072): its shots are
    /// never refused, and keep none of the game's from being fired.</summary>
    public override bool ShotsTakePlaces => false;

    /// <summary>The poses its data file gives; null where it gives none.</summary>
    private ColliderPoses? _poses;

    /// <summary>
    /// Takes the pose <paramref name="name"/> of those its data file gives in its <c>poses</c>: each collider the pose
    /// names is put where the pose has it, and every other that any pose names is switched off.
    /// </summary>
    /// <param name="name">The pose, by its name among the definition's <c>poses</c>.</param>
    /// <exception cref="InvalidOperationException">Its data gives no such pose.</exception>
    protected virtual void TakePose(string name) =>
        (_poses ?? throw new InvalidOperationException($"{DataFile} gives no poses.")).Take(name);

    /// <summary>The number its data file gives under <paramref name="name"/> in its <c>numbers</c>.</summary>
    /// <param name="name">The number's name among the definition's <c>numbers</c>.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentException">It gives none.</exception>
    protected virtual double Number(string name) => ModData.Number(Values.Numbers, name, DataFile);
}

/// <summary>What the data of a mod's scripted things gives their code.</summary>
internal static class ModData
{
    /// <summary>The number <paramref name="numbers"/> gives as <paramref name="name"/>, in the data file <paramref name="file"/>.</summary>
    /// <param name="numbers">The numbers the file gives, by name; null for a file that gives none.</param>
    /// <param name="name">The number's name.</param>
    /// <param name="file">The data file's path within the assets tree, for what is said where there is no such number.</param>
    /// <exception cref="ArgumentException">They give none.</exception>
    public static double Number(Dictionary<string, double>? numbers, string name, string file) =>
        numbers is not null && numbers.TryGetValue(name, out double number) ? number : throw new ArgumentException($"{file} gives no number \"{name}\".");
}
