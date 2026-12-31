using Engine.Actors;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.Ui;
using Godot;

namespace Engine.World;

public partial class Room
{
    /// <summary>What has taken over a place during the turns being taken, and so waits for the next update's.</summary>
    private readonly HashSet<IRoomEntity> _takenOver = [];

    /// <summary>
    /// Whether <paramref name="entity"/> has just taken over the place of something that left it, since the turns were
    /// last taken: in its place (<see cref="SpawnInPlaceOf"/>), or given the place whose turn was being taken (<see cref="Spawn(Node2D, IRoomEntity)"/>).
    /// </summary>
    /// <param name="entity">What has just come into the room.</param>
    public bool TakesOverPlace(IRoomEntity entity) => _takenOver.Contains(entity);

    /// <summary>
    /// Whether something holds one of the room's places for what the enemies launch and leave: a pickup, the remains
    /// of the destroyed, a projectile that is not the player's, and an effect whose leaver said so.
    /// </summary>
    /// <param name="entity">Anything that lives in a room, in it or about to be.</param>
    private static bool HoldsPlace(IRoomEntity entity) =>
        entity is IHoldsPlace { HoldsPlace: true };

    /// <summary>Where something the enemies launched or left is kept: among the room's count, or uncounted.</summary>
    private LaunchedThings PlacesFor(IRoomEntity entity) => entity is IHoldsPlace { IsUncounted: true } ? _uncounted : _launched;

    /// <summary>Whether the room has room for something more the enemies launch or leave.</summary>
    public bool HasFreePlace => _launched.HasRoom;

    /// <summary>Everything counted among what the room's enemies launch and leave, in the order of their turns.</summary>
    public IReadOnlyList<IRoomEntity> PlaceHolders => _launched.InTurn();

    /// <summary>The enemies' projectiles in the order they are tried: that of their places.</summary>
    private List<Projectile> EnemyShotsInTurn() =>
        [.. LaunchedInTurn().OfType<Projectile>().Where(projectile => projectile.Side == HitSide.Enemies)];

    /// <summary>
    /// Adds something to the room later: once everything in <paramref name="after"/> has left the room, and then
    /// <paramref name="updates"/> updates on, counting only those on which what the enemies launch plays. The room owns it until then, and frees it if the room is left first.
    /// It joins as what the enemies launch and leave take their turns on the update it is due, after them: what plays
    /// later in that update, as a great blast does, finds it there.
    /// </summary>
    /// <param name="node">What is to join, already set as it is to begin.</param>
    /// <param name="after">What must have left the room before the count begins; empty for nothing.</param>
    /// <param name="updates">How many updates it waits after that; zero for none.</param>
    /// <param name="from">What made it, whose id its own is counted from (#5936); none to count it from what launched it, or the room's.</param>
    /// <exception cref="ArgumentException"><paramref name="node"/> is nothing that lives in a room.</exception>
    public void SpawnLater(Node2D node, IEnumerable<Node> after, int updates, IRoomEntity? from = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (node is not IRoomEntity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        _arriving.Add((node, [.. after], updates));
        _laterFrom[node] = from;
    }

    /// <summary>
    /// Counts down what is waiting to be added to the room, as the update ends. The wait after what it waited on has
    /// gone is held by a spent drop, one of what the enemies launch and leave: it is counted only when
    /// <paramref name="counts"/> says those play on this update.
    /// </summary>
    /// <param name="counts">Whether what the enemies launch and leave plays on this update.</param>
    private void CountArriving(bool counts)
    {
        if (!counts)
            return;
        for (int index = _arriving.Count - 1; index >= 0; index--)
        {
            (Node2D node, List<Node> after, int updates) = _arriving[index];
            if (LeftToWaitFor(after) == 0 && updates > 0)
                _arriving[index] = (node, after, updates - 1);
        }
    }

    /// <summary>
    /// Adds what is due of what waits to be added: as if each were one of them waiting out its count, at
    /// the end of its count, among what the enemies launch and leave, so it is in the room for the rest of the update.
    /// </summary>
    private void JoinArrived()
    {
        for (int index = _arriving.Count - 1; index >= 0; index--)
        {
            (Node2D node, List<Node> after, int updates) = _arriving[index];
            if (LeftToWaitFor(after) > 0 || updates > 0)
                continue;
            _arriving.RemoveAt(index);
            _laterFrom.Remove(node, out IRoomEntity? from);
            Spawn(node, from);
        }
    }

    /// <summary>How many of what something waits for are still in the room, forgetting those that have left.</summary>
    /// <param name="after">What it waits for; those that have left are taken out of the list.</param>
    private int LeftToWaitFor(List<Node> after)
    {
        after.RemoveAll(waited => !IsInstanceValid(waited) || waited.GetParent() != this);
        return after.Count;
    }

    /// <summary>
    /// Adds something to the room while it is being played. It first takes part in the phase after the one it was added
    /// in. Something that holds one of the places of what the enemies launch and leave is not added when the room has
    /// none free: it is done with, and this returns false. One the keeping says has the turn under way
    /// (<see cref="LaunchedThings.HasTurnUnderWay"/>) takes that turn over (<see cref="TakesOverPlace"/>).
    /// </summary>
    /// <param name="node">What is to join, already set as it is to begin; it is freed when there is no place for it.</param>
    /// <param name="from">What made it, whose id its own is counted from (#5936); none to count it from what launched it, or the room's.</param>
    /// <returns>Whether it joined the room.</returns>
    /// <exception cref="ArgumentException"><paramref name="node"/> is nothing that lives in a room.</exception>
    public bool Spawn(Node2D node, IRoomEntity? from = null)
    {
        if (node is not IRoomEntity entity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        if (HoldsPlace(entity))
        {
            if (!PlacesFor(entity).TryAdd(entity))
            {
                node.QueueFree();
                return false;
            }

            if (_launched.HasTurnUnderWay(entity))
                _takenOver.Add(entity);
        }

        AddChild(node);
        _joining = (true, from);
        Join(entity);
        return true;
    }

    /// <summary>
    /// Adds something to the room in the place of <paramref name="leaving"/>, which is taken out of the room: what is
    /// added holds the place the other held, and waits for the next update for its first turn.
    /// </summary>
    /// <param name="leaving">What holds one of the room's places now.</param>
    /// <param name="node">What is to join in its stead, already set as it is to begin.</param>
    /// <exception cref="ArgumentException"><paramref name="node"/> is nothing that lives in a room.</exception>
    public void SpawnInPlaceOf(IRoomEntity leaving, Node2D node)
    {
        if (node is not IRoomEntity entity)
            throw new ArgumentException($"A {node.GetType().Name} is not something that lives in a room.", nameof(node));
        _launched.Replace(leaving, entity);
        _takenOver.Add(entity);
        Remove(leaving);
        AddChild(node);

        // What takes another's place is made from it.
        _joining = (true, leaving);
        Join(entity);
    }

    /// <summary>
    /// Has a free place of the room held, for the pause of a spent drop (<see cref="PlayRules.SpentDropUpdates"/>),
    /// by something that shows nothing at <paramref name="at"/>: what a drop that rolled nothing leaves where it was
    /// to be a thing of its own. With no pause, or no place free, nothing is held.
    /// </summary>
    /// <param name="at">Where the drop would have lain, which the place is left with for its next holder.</param>
    public void HoldFreePlace(PixelPosition at)
    {
        int updates = Session.Definition.PlayRules.SpentDropUpdates;
        if (updates > 0)
            Spawn(Effect.HoldingPlace(at, updates));
    }

    /// <summary>
    /// Takes a spent drop out of the room and has the place it held go on being held, for the pause the game's
    /// definition gives (<see cref="PlayRules.SpentDropUpdates"/>), by something that shows nothing. With no
    /// pause it is only taken out.
    /// </summary>
    /// <param name="spent">The drop, taken or run out; one that holds no place is only taken out.</param>
    /// <param name="at">Where what holds its place on stands, showing nothing.</param>
    public void HoldPlaceOf(IRoomEntity spent, PixelPosition at)
    {
        int updates = Session.Definition.PlayRules.SpentDropUpdates;
        if (updates > 0 && _launched.Has(spent))
            SpawnInPlaceOf(spent, Effect.HoldingPlace(at, updates));
        else
            Remove(spent);
    }

    /// <summary>Whether what the enemies have launched and left was held still on the update last played, and so is not shown.</summary>
    private bool _launchedHidden;

    /// <summary>What was hidden for being held still when the room was last shown, which is shown again once it is not.</summary>
    private readonly HashSet<Node2D> _hiddenLaunched = [];

    /// <summary>
    /// Shows what holds one of the room's places, or hides it while it is held still (<see cref="Stopped.Launched"/>):
    /// what was hidden and is no longer held still, or no longer holds a place, is shown again.
    /// </summary>
    private void ShowLaunched()
    {
        foreach (Node2D shown in _hiddenLaunched)
        {
            if (IsInstanceValid(shown))
                shown.Visible = true;
        }

        _hiddenLaunched.Clear();
        if (!_launchedHidden)
            return;
        foreach (Node2D held in LaunchedInTurn().OfType<Node2D>())
        {
            held.Visible = false;
            _hiddenLaunched.Add(held);
        }
    }
}
