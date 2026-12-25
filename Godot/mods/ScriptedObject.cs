using Engine.Content;
using Engine.World;
using Engine.World.Objects;

namespace Engine.Mods;

/// <summary>
/// A thing in a room whose behaviour is a mod's code (#4979): it moves and shows its timelines as any creature of a room
/// does, hurts nothing and cannot be hurt, and each thing it adds is asked of the code its data names. It is told words as
/// anything that can be told is.
/// </summary>
[ModKind("scripted_object")]
[ModOverridable]
public partial class ScriptedObject : Creature, ITriggerTarget
{
    /// <inheritdoc/>
    /// <remarks>What it does is its code's to say, all of it.</remarks>
    protected override void Behave() =>
        throw (this is IModded modded ? modded.Lacks("behave") : new InvalidOperationException($"{DataFile} names no code for \"{Name}\"."));

    /// <inheritdoc/>
    public override ScriptedObjectValues Values => (ScriptedObjectValues)base.Values;

    /// <inheritdoc/>
    protected override ScriptedObjectValues NewValues() => new();

    /// <inheritdoc/>
    protected override void ReadValues(ContentLibrary content)
    {
        EntityNode.AddColliders(this, Values.Colliders);
        base.ReadValues(content);
    }

    /// <summary>The number its data file gives under <paramref name="name"/> in its <c>numbers</c>.</summary>
    /// <param name="name">The number's name among the definition's <c>numbers</c>.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentException">It gives none.</exception>
    protected virtual double Number(string name) => ModData.Number(Values.Numbers, name, DataFile);

    /// <summary>It is told <paramref name="what"/> by a trigger of the room, a rule, or other code.</summary>
    /// <param name="what">The word it is told.</param>
    [ModName("on_told")]
    protected virtual void Told(string what)
    {
    }

    /// <summary>Told a word by a trigger of the room, a rule or other code, which its own code is told.</summary>
    /// <param name="what">The word.</param>
    public virtual void Triggered(string what) => Told(what);
}
