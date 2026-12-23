using Godot;

namespace Engine.Actors;

/// <summary>
/// A boss: an enemy whose fight has music of its own, and music for when it is won. Each is asked for by the boss at
/// the moment of its fight that is its own (<see cref="AskFightMusic"/>, <see cref="AskVictoryMusic"/>); one not named
/// is not asked for, and the music playing goes on.
/// </summary>
/// <remarks>
/// What else a fight is made of is the engine's too, and not a boss's alone: its stages are states
/// (<see cref="Components.StateMachine{TOwner}"/>), a wait between two a <see cref="Components.Pause{TOwner}"/>; its
/// looks as it is worn down a <see cref="Components.HealthBands{T}"/>; its parts the enemy's (<see cref="Enemy.PlayPart"/>);
/// a tail or a body of segments a <see cref="Components.Chain"/>; what its death scatters
/// <see cref="Enemy.DropScattered"/>. What it does to its room it tells the things listed on it.
/// </remarks>
public abstract partial class Boss : Enemy
{
    /// <summary>The music of the fight, by name; none where it is not named.</summary>
    [Export]
    public string FightMusic { get; set; } = "";

    /// <summary>The music once the fight is won, by name; none where it is not named.</summary>
    [Export]
    public string VictoryMusic { get; set; } = "";

    /// <summary>Asks for the fight's music, where it is named.</summary>
    protected void AskFightMusic() => AskMusic(FightMusic);

    /// <summary>
    /// Records the fight won, for a boss that stays where it is after it or goes in a way of its own: what its
    /// encounter and the room's own things wait on. One that dies (<see cref="Enemy.Die"/>) is recorded by its death.
    /// </summary>
    protected void RecordWon() => Room.MarkGone(Name);

    /// <summary>Asks for the music of the fight's being won, where it is named.</summary>
    protected void AskVictoryMusic() => AskMusic(VictoryMusic);

    /// <summary>Asks for the music named <paramref name="music"/>; nothing for no name.</summary>
    protected void AskMusic(string music)
    {
        ArgumentNullException.ThrowIfNull(music);
        if (music.Length > 0)
            Room.Session.Sounds.RequestMusic(music);
    }
}
