namespace Engine.Core;

/// <summary>A kind of file of the player's that a game may rewrite as it is read (<see cref="GameDefinition.FromEarlierVersion"/>).</summary>
public enum PlayerFile
{
    /// <summary>A saved game, whole.</summary>
    Save,

    /// <summary>A line of a recording.</summary>
    RecordingLine,
}
