using Engine.Core;

namespace Engine.Ui;

/// <summary>
/// A cinematic written as a list of steps (<see cref="Sequence"/>): it says its script once, on its first update,
/// and the script is played an update at a time until its last step is over.
/// </summary>
public abstract partial class ScriptedCinematic : Cinematic
{
    private Sequence? _script;

    /// <summary>The steps of the cinematic, in order: asked once, on its first update.</summary>
    protected abstract Sequence Script();

    /// <inheritdoc/>
    protected sealed override bool Play(int elapsed) => (_script ??= Script()).PlayUpdate();
}
