using Engine.Shared;

namespace Engine.Actors.Components;

/// <summary>
/// The rule of a chain that hangs from a root and swings: each joint swings about the one before it, a swing starting
/// at the base and passing down the chain, each joint setting off a little after the last, so that it curls like a
/// whip. Left to itself it sways between its limits; given a target it lashes out to it, its joints stretching as
/// they go. Angles are in 256ths of a turn from straight down, growing toward the right.
/// </summary>
/// <remarks>
/// Its owner sets what it is to do (<see cref="SwingStep"/>, the targets, the limits), swings it (<see cref="Swing"/>),
/// and has it placed from <see cref="Root"/> (<see cref="Place"/>), which chains the joints together and lets those that
/// are stretching stretch or draw in. A joint is the rule's own record of a link; the chain's link of the same number
/// takes its place and the way it points.
/// </remarks>
public sealed class ChainSwing : IChainRule
{
    /// <summary>One joint of the chain: a link as the swing knows it.</summary>
    public sealed class Joint
    {
        private readonly ChainSwing _of;

        internal Joint(ChainSwing of, Pixels rest, Pixels longest, int angle, Joint? previous)
        {
            (_of, Rest, Longest, Angle, Previous, Distance) = (of, rest, longest, angle, previous, rest);
            (Stagger, Direction) = (of.FirstStagger, -1);
            if (previous is not null)
                previous.Next = this;
        }

        /// <summary>How far it sits from the joint before it at rest.</summary>
        public Pixels Rest { get; }

        /// <summary>How far it sits from the joint before it at its farthest.</summary>
        public Pixels Longest { get; }

        /// <summary>The joint before it.</summary>
        public Joint? Previous { get; }

        /// <summary>The joint after it.</summary>
        public Joint? Next { get; private set; }

        /// <summary>Its angle from that of the joint before it; from straight down, for the base.</summary>
        public int Angle { get; set; }

        /// <summary>How far it sits from the joint before it now.</summary>
        public Pixels Distance { get; set; }

        /// <summary>A distance it is stretching out to; none when it is not stretching.</summary>
        public Pixels? TargetDistance { get; set; }

        /// <summary>Where it is, in the room.</summary>
        public PixelPosition Position { get; set; }

        /// <summary>Where it sits from the joint before it.</summary>
        public PixelOffset Offset { get; private set; }

        /// <summary>Whether it is in motion: waiting its turn to swing, or swinging.</summary>
        public bool Active => State != Swinging.Resting;

        /// <summary>The way it swings: 1 toward the right, -1 toward the left.</summary>
        public int Direction { get; internal set; }

        /// <summary>The way it points: its own angle added to that of the joint before it.</summary>
        public int Pointing => Turns.Wrap(Previous is null ? Angle : Angle + Previous.Angle);

        internal Swinging State { get; set; }

        internal int Stagger { get; set; }

        /// <summary>Sets it in motion, to swing when its turn comes; nothing for one in motion already.</summary>
        public void Activate()
        {
            if (State == Swinging.Resting)
                State = Swinging.Staggering;
        }

        /// <summary>Its offset is its whole pixels of distance laid along the way it points.</summary>
        internal void Lay()
        {
            int reach = Distance.Whole;
            Offset = PixelOffset.FromWhole(_of.Reach(Pointing, reach), _of.Reach(Pointing + Turns.PerTurn / 4, reach));
        }
    }

    internal enum Swinging
    {
        Resting,
        Staggering,
        Swinging,
    }

    private readonly List<Joint> _joints = [];

    /// <summary>
    /// How far a length of whole pixels laid along an angle reaches along the angle's sine, to the nearest 256th of the
    /// sine and what is short of a whole pixel dropped: what a swing reckons by unless it is given another.
    /// </summary>
    public static int ReachToNearest(int angle, int length) => Turns.Sine(angle) * length / 256;

    /// <summary>How far a length laid along an angle reaches along the angle's sine, in whole pixels (<see cref="ReachToNearest"/> unless set).</summary>
    public Func<int, int, int> Reach { get; init; } = ReachToNearest;

    /// <summary>How far through its wait a joint added to the chain begins: at <see cref="JointSpacing"/> or beyond, it swings the moment it is set in motion.</summary>
    public int FirstStagger { get; init; }

    /// <summary>How far a joint that is lashing out stretches toward, in pixels.</summary>
    public Pixels LashStretch { get; init; }

    /// <summary>How fast a stretched joint draws back in, in pixels an update.</summary>
    public Pixels DrawInSpeed { get; init; } = Pixels.FromNumber(0.5);

    /// <summary>The joints, from the base to the tip.</summary>
    public IReadOnlyList<Joint> Joints => _joints;

    /// <summary>The joint at its base.</summary>
    public Joint Base => _joints[0];

    /// <summary>The joint at its tip.</summary>
    public Joint Tip => _joints[^1];

    /// <summary>Where it hangs from: the base sits its own offset from here.</summary>
    public PixelPosition Root { get; set; }

    /// <summary>A place across that every joint is held at, as when its owner is seen end on; none when it hangs freely.</summary>
    public int? HeldAcross { get; set; }

    /// <summary>How far each joint swings in an update.</summary>
    public int SwingStep { get; set; }

    /// <summary>How far a joint swings before the next sets off: less makes a curlier chain.</summary>
    public int JointSpacing { get; set; }

    /// <summary>How fast a joint stretches out, in pixels an update.</summary>
    public Pixels ExtensionSpeed { get; set; }

    /// <summary>The angle a swing to the left is lashing out to; none when it is not.</summary>
    public int? LeftwardTarget { get; set; }

    /// <summary>The angle a swing to the right is lashing out to; none when it is not.</summary>
    public int? RightwardTarget { get; set; }

    /// <summary>How far left it may swing, and how far right.</summary>
    public (int Leftward, int Rightward) Limits { get; set; }

    /// <summary>Whether none of its joints is in motion.</summary>
    public bool IsAtRest => _joints.All(joint => !joint.Active);

    /// <summary>Whether all of its joints are in motion.</summary>
    public bool IsAllMoving => _joints.All(joint => joint.Active);

    /// <summary>Adds a joint to its tip: how far it sits from the one before it at rest and at its farthest, and its angle.</summary>
    public Joint Add(Pixels rest, Pixels longest, int angle)
    {
        var joint = new Joint(this, rest, longest, angle, _joints.Count > 0 ? _joints[^1] : null);
        _joints.Add(joint);
        return joint;
    }

    /// <summary>Sets every joint in motion at once.</summary>
    public void ActivateAll()
    {
        foreach (Joint joint in _joints)
            joint.Activate();
    }

    /// <summary>Turns the chain over as its owner turns about: every joint at rest's length, its angle the other way, swinging left.</summary>
    public void Mirror()
    {
        foreach (Joint joint in _joints)
        {
            joint.Distance = joint.Rest;
            joint.Angle = -joint.Angle;
            joint.Direction = -1;
        }
    }

    /// <summary>Swings every joint for one update.</summary>
    public void Swing()
    {
        foreach (Joint joint in _joints)
            Swing(joint);
    }

    /// <summary>
    /// Chains the joints together from <see cref="Root"/>, stretches and draws in those that are stretching, and gives
    /// each link its joint's place and the way it points.
    /// </summary>
    public void Place(IReadOnlyList<ChainLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        if (links.Count != _joints.Count)
            throw new InvalidOperationException($"A swing of {_joints.Count} joints cannot place a chain of {links.Count} links.");
        Base.Position = Held(Root + Base.Offset);
        for (Joint previous = Base; previous.Next is { } joint; previous = joint)
            joint.Position = Held(previous.Position + joint.Offset);

        foreach (Joint joint in _joints.Skip(1))
        {
            if (joint.TargetDistance is { } target)
            {
                if (target < joint.Distance)
                    joint.TargetDistance = null;
                Pixels longer = joint.Distance + ExtensionSpeed;
                joint.Distance = longer > joint.Longest ? joint.Longest : longer;
            }
            else if (joint.Distance > joint.Rest)
            {
                joint.Distance -= DrawInSpeed;
            }
        }

        for (int index = 0; index < links.Count; index++)
            (links[index].Position, links[index].Pointing) = (_joints[index].Position, _joints[index].Pointing);
    }

    private PixelPosition Held(PixelPosition chained) =>
        HeldAcross is { } across ? new PixelPosition(Pixels.FromWhole(across), chained.Y) : chained;

    private void Swing(Joint joint)
    {
        if (joint.Active)
        {
            if (joint.State != Swinging.Swinging)
            {
                // It waits its turn; when that comes the next joint begins to wait for its own.
                if (joint.Stagger < JointSpacing)
                {
                    joint.Stagger += SwingStep;
                    return;
                }

                joint.State = Swinging.Swinging;
                if (joint.Next is { } next)
                {
                    next.Activate();
                    next.Direction = joint.Direction;
                }
            }

            int direction = joint.Direction;
            int swung = joint.Angle + direction * SwingStep;
            int limit = direction < 0 ? Limits.Leftward : Limits.Rightward;
            int? target = direction < 0 ? LeftwardTarget : RightwardTarget;
            if (target is { } aimed)
            {
                joint.TargetDistance = LashStretch;
                if (Reaches(swung, aimed, direction))
                {
                    if (joint.Previous is not { Active: true })
                    {
                        // The lash ends joint by joint, each coming to rest once the one before it has.
                        joint.Angle = aimed;
                        joint.State = Swinging.Resting;
                        joint.Stagger = 0;
                        joint.Direction = -direction;
                        return;
                    }

                    joint.Direction = -direction;
                    joint.Angle = limit;
                }
                else
                {
                    joint.Angle = swung;
                }
            }
            else if (Reaches(swung, limit, direction))
            {
                joint.Direction = -direction;
                joint.Angle = limit;
            }
            else
            {
                joint.Angle = swung;
            }
        }

        joint.Lay();
    }

    private static bool Reaches(int angle, int bound, int direction) => direction < 0 ? angle <= bound : angle >= bound;
}
