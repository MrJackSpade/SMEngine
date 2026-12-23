namespace Engine.Shared;

/// <summary>When a reaction puts its target into its status.</summary>
public enum StatusWhen
{
    /// <summary>Never: the reaction has no status.</summary>
    Never,

    /// <summary>On every such hit.</summary>
    Always,

    /// <summary>
    /// Only when the hit would otherwise kill, and the target is not already under the status with time of it left:
    /// the target takes the status afresh and lives. One whose status's time has run out, on the turn that still
    /// holds it, takes it again, as an enemy whose freeze has run out is frozen anew by a hit that would kill it.
    /// </summary>
    InsteadOfDying,
}
