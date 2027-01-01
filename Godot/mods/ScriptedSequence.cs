using Engine.Content;
using Engine.World;
using Godot;

namespace Engine.Mods;

/// <summary>
/// A sequence of a room that is a mod's code (#4979), which the room's file places as <c>scripted_sequence</c>: it starts
/// as any sequence does, and is played by the code it names, which takes the place of any member it has a function for.
/// </summary>
[ModOverridable]
[Tool]
public partial class ScriptedSequence : RoomSequence, IHasModCode
{
    /// <summary>The file of code that plays it, by its path in the mod.</summary>
    [Export]
    public virtual string CodeFile { get; set; } = "";

    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is { } room ? (room.Content, CodeFile) : null;

    /// <inheritdoc/>
    /// <remarks>What it plays is its code's to say, all of it.</remarks>
    protected override bool Play(Room room, int elapsed) =>
        throw (this is IModded modded ? modded.Lacks("play") : new InvalidOperationException($"The sequence \"{Name}\" is not made with its code."));

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        base._ExitTree();
        (this as IModded)?.LetGoOfCode();
    }
}
