using Engine.Actors.Components;

namespace Engine.Tests.Actors;

/// <summary>Checks of the states something small goes through, and the wait between two of them.</summary>
public sealed class StateChecks
{
    /// <summary>What goes through the states: it counts the updates each acting state ran.</summary>
    private sealed class Owner
    {
        public int Acted { get; set; }
    }

    /// <summary>A state that acts each update, with a count of its own that exists only while its owner is in it.</summary>
    private sealed class Acting(int times) : State<Owner>
    {
        private int _left = times;

        /// <inheritdoc/>
        public override State<Owner> Step(Owner owner)
        {
            owner.Acted++;
            return --_left > 0 ? this : new Pause<Owner>(3, () => new Acting(1), "Resting");
        }
    }

    /// <summary>A state is called by its class's name unless it says another, and its machine is called as it is.</summary>
    [Check]
    public void AStateIsCalledByItsClassAndAPauseByTheNameItIsGiven()
    {
        var owner = new Owner();
        var states = new StateMachine<Owner>(owner, new Acting(1));
        Expect.Equal("Acting", states.Name);
        states.Step();
        Expect.Equal("Resting", states.Name);
        Expect.Equal("Pause", new Pause<Owner>(1, () => new Acting(1)).Name);
    }

    /// <summary>
    /// A pause does nothing for as many updates as it is given, names what follows on the last of them, and what follows
    /// first runs on the update after.
    /// </summary>
    [Check]
    public void APauseLastsItsUpdatesAndWhatFollowsRunsOnTheUpdateAfter()
    {
        var owner = new Owner();
        var states = new StateMachine<Owner>(owner, new Acting(2));
        states.Step();
        states.Step();
        Expect.Equal(2, owner.Acted);
        Expect.True(states.Current is Pause<Owner>, "the pause follows the second act");
        states.Step();
        states.Step();
        Expect.True(states.Current is Pause<Owner>, "two updates of three leave it pausing");
        states.Step();
        Expect.True(states.Current is Acting, "the third names what follows");
        Expect.Equal(2, owner.Acted);
        states.Step();
        Expect.Equal(3, owner.Acted);
    }

    /// <summary>A pause of no updates is refused.</summary>
    [Check]
    public void APauseOfNoUpdatesIsRefused() =>
        Expect.Throws<ArgumentOutOfRangeException>(() => new Pause<Owner>(0, () => new Acting(1)));
}
