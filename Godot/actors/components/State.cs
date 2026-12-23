namespace Engine.Actors.Components;

/// <summary>
/// One of the things its owner can be doing. A state holds its own data, which exists only while the owner is in it,
/// and names the state that follows it.
/// </summary>
/// <remarks>
/// It serves something small as it does the player: an enemy's stages are each a small class nested in the enemy, its
/// data the parameters it is made with, and a wait between two of them is a <see cref="Pause{TOwner}"/>.
/// </remarks>
/// <typeparam name="TOwner">What the state belongs to.</typeparam>
public abstract class State<TOwner>
{
    /// <summary>What the state is called, for a check, a mod or a log to read: its class's name, unless it says another.</summary>
    public virtual string Name => GetType().Name;

    /// <summary>Called once as the owner enters this state.</summary>
    /// <param name="owner">What enters it.</param>
    public virtual void Enter(TOwner owner)
    {
    }

    /// <summary>Runs one update and returns the state the owner is in next: this one to carry on, or another.</summary>
    /// <param name="owner">What is in it, which the state acts on.</param>
    public abstract State<TOwner> Step(TOwner owner);

    /// <summary>Called once as the owner leaves this state.</summary>
    /// <param name="owner">What leaves it, before it enters the next.</param>
    public virtual void Exit(TOwner owner)
    {
    }
}
