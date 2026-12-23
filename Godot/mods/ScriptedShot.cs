using Engine.Actors;

namespace Engine.Mods;

/// <summary>
/// A shot whose behaviour is a mod's code, the file <paramref name="file"/> (#4979): what a shot is, what it meets and how it
/// looks are its data's, as any shot's are, and each thing a particular one adds is asked of the code.
/// </summary>
/// <param name="file">The file of code, by its path in the mod.</param>
[ModStandIn]
public sealed partial class ScriptedShot(string file) : Projectile
{
    /// <inheritdoc/>
    /// <remarks>Its cues are its mod's code's, and what listens for a cue reached.</remarks>
    protected override bool TakesAnyCue => true;

    /// <summary>What <see cref="Code"/> gives; null until it is first asked for, and once the shot has left the tree.</summary>
    private ModPart? _code;

    /// <summary>The shot's code, opened the first time it is asked for.</summary>
    private ModPart Code => _code ??= new ModPart(Room.Content, file, this);

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        base._ExitTree();
        _code?.LetGo();
        _code = null;
    }
}
