namespace Engine.Actors;

/// <summary>
/// What the player carries: equipment owned and switched on, and amounts with their capacities, such as energy and
/// each kind of ammunition. The engine keeps the books; the game says which equipment and amounts exist.
/// </summary>
/// <remarks>
/// What the player carries into a world begun again (<see cref="CarryOver"/>) is theirs to use, but not the world's
/// doing: the world's questions about what it has given them (<see cref="Collected"/>, <see cref="CollectedCapacity"/>)
/// leave it out until the world gives it again (<see cref="Collect"/>, <see cref="Expand"/>). A capacity carried over is
/// given back by the world's expansions before they add to it, so the player never holds more than the world has.
/// <para>
/// Equipment is what the player owns and switches; an ability is what it lets them do, and what is asked for wherever
/// something is done (<see cref="Can"/>). Which equipment grants which is the game's data (<see cref="EquipmentAbilities"/>),
/// so that another piece may grant the same, or a new one a part of it (#4977).
/// </para>
/// </remarks>
public sealed class Inventory
{
    /// <summary>The name of the amount that is the player's health.</summary>
    public const string Energy = "energy";

    /// <summary>The equipment the player owns, switched on or not.</summary>
    private readonly HashSet<string> _owned = new(StringComparer.Ordinal);

    /// <summary>The equipment switched on by the player's own switches, what is lent to them among it.</summary>
    private readonly HashSet<string> _switchedOn = new(StringComparer.Ordinal);

    /// <summary>How much the player has of each amount; one not listed is none.</summary>
    private readonly Dictionary<string, int> _amounts = new(StringComparer.Ordinal);

    /// <summary>The most the player can hold of each amount; one not listed cannot be held.</summary>
    private readonly Dictionary<string, int> _capacities = new(StringComparer.Ordinal);

    /// <summary>The needs the player is in, which drop tables follow (<see cref="DropTable"/>).</summary>
    private readonly HashSet<string> _needs = new(StringComparer.Ordinal);

    /// <summary>The equipment owned that came from another world and that this one has not given.</summary>
    private readonly HashSet<string> _carriedOver = new(StringComparer.Ordinal);

    /// <summary>How much of each capacity came from another world and has not been given by this one; one not listed is none.</summary>
    private readonly Dictionary<string, int> _carriedCapacities = new(StringComparer.Ordinal);

    /// <summary>What the equipment that is on lets the player do, worked out again whenever any of that changes.</summary>
    private readonly HashSet<string> _abilities = new(StringComparer.Ordinal);

    /// <summary>Equipment held on or off over the player's own switches (<see cref="HoldSwitches"/>), by its name.</summary>
    private readonly Dictionary<string, bool> _held = new(StringComparer.Ordinal);

    /// <summary>What each piece of equipment lets the player do; until the game's is given, the ability of its own name.</summary>
    private EquipmentAbilities _grants = EquipmentAbilities.ByName;

    /// <summary>How many slots the loadout has; none for a player with no loadout.</summary>
    private int _slots;

    /// <summary>The pieces in the loadout's slots, in the order they were put in.</summary>
    private readonly List<string> _slotted = [];

    /// <summary>Whether anything switched on lets the player do what <paramref name="ability"/> names.</summary>
    /// <param name="ability">The ability, by its name, as "heat_protection".</param>
    public bool Can(string ability) => _abilities.Contains(ability);

    /// <summary>Whether anything switched on lets the player do any of what is named.</summary>
    /// <param name="abilities">The abilities, by their names; none of them is answered no.</param>
    public bool CanAny(IEnumerable<string> abilities) => abilities.Any(_abilities.Contains);

    /// <summary>Whether <paramref name="equipment"/>, switched on or not, is what lets the player do what <paramref name="ability"/> names.</summary>
    /// <param name="equipment">The piece, by its name; it need not be owned.</param>
    /// <param name="ability">The ability, by its name.</param>
    public bool Grants(string equipment, string ability) => _grants.Of(equipment).Contains(ability);

    /// <summary>Goes by <paramref name="grants"/> for what each piece of equipment lets the player do.</summary>
    /// <param name="grants">What each piece grants, as the game's data file has it.</param>
    public void GoBy(EquipmentAbilities grants)
    {
        ArgumentNullException.ThrowIfNull(grants);
        _grants = grants;
        WorkOutAbilities();
    }

    /// <summary>
    /// Works out what the player can do from what is on: every piece switched on that is not held off, and every piece
    /// held on. A piece for the loadout is on only while it is in a slot.
    /// </summary>
    private void WorkOutAbilities()
    {
        _abilities.Clear();
        foreach (string equipment in _switchedOn.Where(equipment => _held.GetValueOrDefault(equipment, true) && (!_grants.IsForSlots(equipment) || _slotted.Contains(equipment)))
            .Concat(_held.Where(held => held.Value).Select(held => held.Key)))
        {
            _abilities.UnionWith(_grants.Of(equipment));
        }
    }

    /// <summary>How many slots the loadout has; none for a player with no loadout.</summary>
    public int Slots => _slots;

    /// <summary>The pieces in the loadout's slots, in the order they were put in.</summary>
    public IReadOnlyList<string> Slotted => _slotted;

    /// <summary>Whether <paramref name="equipment"/> is in a slot of the loadout.</summary>
    /// <param name="equipment">The piece, by its name.</param>
    public bool IsSlotted(string equipment) => _slotted.Contains(equipment);

    /// <summary>Gives the loadout <paramref name="slots"/> slots.</summary>
    /// <param name="slots">How many, 0 or more.</param>
    /// <exception cref="InvalidOperationException">More pieces are in slots than that.</exception>
    public void SetSlots(int slots)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slots);
        if (_slotted.Count > slots)
            throw new InvalidOperationException($"The loadout holds {_slotted.Count} pieces ({string.Join(", ", _slotted)}) and is given {slots} slots.");
        _slots = slots;
    }

    /// <summary>
    /// Puts a piece the player owns into a slot of the loadout, where one is free, and returns whether it went in: from
    /// then it grants what it grants (<see cref="EquipmentAbilities.IsForSlots"/>).
    /// </summary>
    /// <param name="equipment">The piece, by its name; one already in a slot does not go in again.</param>
    /// <exception cref="InvalidOperationException">The player does not own it, or it is no piece for the loadout.</exception>
    public bool Slot(string equipment)
    {
        if (!_owned.Contains(equipment))
            throw new InvalidOperationException($"The player does not own \"{equipment}\".");
        if (!_grants.IsForSlots(equipment))
            throw new InvalidOperationException($"\"{equipment}\" is no piece for the loadout: the game's equipment does not mark it for slots.");
        if (_slotted.Contains(equipment) || _slotted.Count >= _slots)
            return false;
        _slotted.Add(equipment);
        WorkOutAbilities();
        return true;
    }

    /// <summary>Takes a piece out of its slot, and returns whether it was in one: from then it grants nothing.</summary>
    /// <param name="equipment">The piece, by its name.</param>
    public bool Unslot(string equipment)
    {
        if (!_slotted.Remove(equipment))
            return false;
        WorkOutAbilities();
        return true;
    }

    /// <summary>Puts back the pieces a saved game says were in the loadout's slots, in their order.</summary>
    /// <param name="equipment">The pieces, by their names; each must be owned already.</param>
    /// <exception cref="InvalidOperationException">One of them is not owned.</exception>
    public void RestoreSlotted(IEnumerable<string> equipment)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        _slotted.Clear();
        foreach (string piece in equipment)
        {
            if (!_owned.Contains(piece))
                throw new InvalidOperationException($"The saved game has \"{piece}\" in a slot, which the player does not own.");
            _slotted.Add(piece);
        }

        WorkOutAbilities();
    }

    /// <summary>Whether the player has as much of every amount as <paramref name="prices"/> asks.</summary>
    /// <param name="prices">How much of each amount is asked, by its name.</param>
    public bool CanSpendAll(IReadOnlyDictionary<string, int> prices)
    {
        ArgumentNullException.ThrowIfNull(prices);
        return prices.All(price => Amount(price.Key) >= price.Value);
    }

    /// <summary>Takes all of what <paramref name="prices"/> asks, of every amount, if the player has all of it, and returns whether they did: nothing is taken otherwise.</summary>
    /// <param name="prices">How much of each amount is asked, by its name.</param>
    public bool SpendAll(IReadOnlyDictionary<string, int> prices)
    {
        if (!CanSpendAll(prices))
            return false;
        foreach ((string amount, int quantity) in prices)
            _amounts[amount] = Amount(amount) - quantity;
        return true;
    }

    /// <summary>
    /// Holds each piece of equipment <paramref name="switches"/> names on or off, owned or not, in place of the player's
    /// own switch of it, until the next call; an empty one lets every switch go back to the player's. Held, a piece is on
    /// or off for what the player can do and for <see cref="IsOn"/>, and nothing else changes: not what they own, not
    /// their own switches (<see cref="SwitchedOn"/>), and so nothing of it is in a save. For a tester's tool, the glitch
    /// beams (#5327).
    /// </summary>
    /// <param name="switches">The pieces held, by their names: true for on, false for off.</param>
    public void HoldSwitches(IReadOnlyDictionary<string, bool> switches)
    {
        ArgumentNullException.ThrowIfNull(switches);
        _held.Clear();
        foreach ((string equipment, bool on) in switches)
            _held[equipment] = on;
        WorkOutAbilities();
    }

    /// <summary>Whether the player is in the named need: short of something, and not yet recovered.</summary>
    /// <param name="need">The need, by the name a drop table gives it.</param>
    public bool IsInNeed(string need) => _needs.Contains(need);

    /// <summary>Records that the player has fallen into the named need, or has recovered from it.</summary>
    /// <param name="need">The need, by the name a drop table gives it.</param>
    /// <param name="inNeed">True for fallen into it, false for recovered.</param>
    public void SetInNeed(string need, bool inNeed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(need);
        if (inNeed)
            _needs.Add(need);
        else
            _needs.Remove(need);
    }

    /// <summary>The equipment owned, for saving.</summary>
    public IReadOnlyCollection<string> Owned => _owned;

    /// <summary>The equipment switched on, for saving.</summary>
    public IReadOnlyCollection<string> SwitchedOn => _switchedOn;

    /// <summary>The names of the amounts that have a capacity, for saving.</summary>
    public IReadOnlyCollection<string> Amounts => _capacities.Keys;

    /// <summary>Gives the player a piece of equipment, switched on. One they already own stays as they have it switched.</summary>
    /// <param name="equipment">The piece, by its name.</param>
    public void Grant(string equipment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(equipment);
        if (!_owned.Add(equipment))
            return;
        _switchedOn.Add(equipment);
        WorkOutAbilities();
    }

    /// <summary>
    /// The world gives the player a piece of equipment: owned and switched on, and no longer carried over from another
    /// world, if it was.
    /// </summary>
    /// <param name="equipment">The piece, by its name; one already owned and switched off is switched on again.</param>
    public void Collect(string equipment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(equipment);
        _owned.Add(equipment);
        _switchedOn.Add(equipment);
        _carriedOver.Remove(equipment);
        WorkOutAbilities();
    }

    /// <summary>Whether the player owns a piece of equipment.</summary>
    /// <param name="equipment">The piece, by its name; one only lent is not owned.</param>
    public bool Owns(string equipment) => _owned.Contains(equipment);

    /// <summary>Whether the world has given the player a piece of equipment: owned, and not carried over from another world.</summary>
    /// <param name="equipment">The piece, by its name.</param>
    public bool Collected(string equipment) => _owned.Contains(equipment) && !_carriedOver.Contains(equipment);

    /// <summary>The equipment owned that was carried over from another world and that this one has not given, for saving.</summary>
    public IReadOnlyCollection<string> CarriedOver => _carriedOver;

    /// <summary>How much of the most of an amount was carried over from another world and not given by this one.</summary>
    /// <param name="amount">The amount, by its name, as "rockets".</param>
    public int CarriedCapacity(string amount) => _carriedCapacities.GetValueOrDefault(amount);

    /// <summary>How much of the most of an amount the world has given the player: all of it but what was carried over.</summary>
    /// <param name="amount">The amount, by its name, as "rockets".</param>
    public int CollectedCapacity(string amount) => Capacity(amount) - CarriedCapacity(amount);

    /// <summary>Whether a piece of equipment is switched on: owned and switched on, or lent (<see cref="Lend"/>).</summary>
    /// <param name="equipment">The piece, by its name; one held on or off is answered as it is held.</param>
    public bool IsOn(string equipment) => _held.TryGetValue(equipment, out bool held) ? held : _switchedOn.Contains(equipment);

    /// <summary>
    /// Switches a piece of equipment on whether or not the player owns it: one they do not own is lent, theirs to use
    /// and not to keep. It is on and still not owned, so nothing counts it among what they have collected, and a save
    /// keeps nothing of it.
    /// </summary>
    /// <param name="equipment">The piece, by its name.</param>
    public void Lend(string equipment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(equipment);
        _switchedOn.Add(equipment);
        WorkOutAbilities();
    }

    /// <summary>
    /// Switches a piece of owned equipment to the other of on and off, and says whether it is now on. Switched on, the
    /// others of each group it is kept apart in that are on are switched off.
    /// </summary>
    /// <param name="equipment">The piece, by its name.</param>
    /// <param name="apart">The groups of equipment of which one alone is on at a time, each by its pieces' names; none for a piece kept apart from nothing.</param>
    /// <exception cref="InvalidOperationException">The player does not own it.</exception>
    public bool Toggle(string equipment, IEnumerable<IReadOnlyList<string>> apart)
    {
        ArgumentNullException.ThrowIfNull(apart);
        bool on = !IsOn(equipment);
        Switch(equipment, on);
        if (!on)
            return false;
        foreach (IReadOnlyList<string> group in apart.Where(group => group.Contains(equipment)))
        {
            foreach (string other in group.Where(other => other != equipment && IsOn(other)))
                Switch(other, false);
        }

        return true;
    }

    /// <summary>Switches a piece of owned equipment on or off.</summary>
    /// <param name="equipment">The piece, by its name.</param>
    /// <param name="on">True to switch it on, false to switch it off.</param>
    /// <exception cref="InvalidOperationException">The player does not own it.</exception>
    public void Switch(string equipment, bool on)
    {
        if (!_owned.Contains(equipment))
            throw new InvalidOperationException($"The player does not own \"{equipment}\".");
        if (on)
            _switchedOn.Add(equipment);
        else
            _switchedOn.Remove(equipment);
        WorkOutAbilities();
    }

    /// <summary>How much of an amount the player has.</summary>
    /// <param name="amount">The amount, by its name, as <see cref="Energy"/> or "rockets".</param>
    /// <returns>How much there is; below 0 for a count run below it (<see cref="TakeOneRunningBelowZero"/>).</returns>
    public int Amount(string amount) => _amounts.GetValueOrDefault(amount);

    /// <summary>The most of an amount the player can hold; zero for an amount they cannot hold at all.</summary>
    /// <param name="amount">The amount, by its name.</param>
    public int Capacity(string amount) => _capacities.GetValueOrDefault(amount);

    /// <summary>Whether the player can hold no more of an amount, which includes not being able to hold any.</summary>
    /// <param name="amount">The amount, by its name.</param>
    public bool IsFull(string amount) => Amount(amount) >= Capacity(amount);

    /// <summary>Sets the most of an amount the player can hold. What they have is cut down to it if it is more.</summary>
    /// <param name="amount">The amount, by its name.</param>
    /// <param name="capacity">The most of it they can hold, 0 or more.</param>
    public void SetCapacity(string amount, int capacity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(amount);
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _capacities[amount] = capacity;
        _amounts[amount] = Math.Min(Amount(amount), capacity);
    }

    /// <summary>
    /// The world raises the most of an amount the player can hold by <paramref name="by"/>: as much of it as was carried
    /// over from another world is given back first, and only the rest raises it.
    /// </summary>
    /// <param name="amount">The amount, by its name.</param>
    /// <param name="by">How much the world gives, 0 or more; none of the amount itself is given with it.</param>
    public void Expand(string amount, int by)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(amount);
        ArgumentOutOfRangeException.ThrowIfNegative(by);
        int given = Math.Min(by, CarriedCapacity(amount));
        SetCarriedCapacity(amount, CarriedCapacity(amount) - given);
        SetCapacity(amount, Capacity(amount) + by - given);
    }

    /// <summary>
    /// Takes everything <paramref name="other"/> holds into a world begun again, in place of what this one held: what it
    /// owns beyond what this one owned, and the most of each amount beyond this one's, is carried over, the player's to
    /// use and not the world's doing (see the remarks).
    /// </summary>
    /// <param name="other">The inventory as the other world left it, which is not changed; never this one.</param>
    public void CarryOver(Inventory other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
            throw new InvalidOperationException("An inventory cannot carry itself over into a world begun again.");
        var begunWith = new HashSet<string>(_owned, StringComparer.Ordinal);
        var begunCapacities = new Dictionary<string, int>(_capacities, StringComparer.Ordinal);
        TakeAllOf(other);
        _carriedOver.Clear();
        _carriedOver.UnionWith(_owned.Where(equipment => !begunWith.Contains(equipment)));
        _carriedCapacities.Clear();
        foreach ((string amount, int capacity) in _capacities)
            SetCarriedCapacity(amount, Math.Max(0, capacity - begunCapacities.GetValueOrDefault(amount)));
    }

    /// <summary>Puts back what a saved game says was carried over from another world (<see cref="CarryOver"/>).</summary>
    /// <param name="equipment">The pieces carried over, by their names; each must be owned already.</param>
    /// <param name="capacities">How much of each capacity was carried over, by the amount's name; no more than the capacity already restored.</param>
    public void RestoreCarriedOver(IEnumerable<string> equipment, IReadOnlyDictionary<string, int> capacities)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(capacities);
        foreach (string owned in equipment)
        {
            if (!_owned.Contains(owned))
                throw new InvalidOperationException($"\"{owned}\" is carried over, and the player does not own it.");
            _carriedOver.Add(owned);
        }

        foreach ((string amount, int carried) in capacities)
        {
            if (carried > Capacity(amount))
                throw new InvalidOperationException($"{carried} of the most of \"{amount}\" is carried over, more than the {Capacity(amount)} held.");
            SetCarriedCapacity(amount, carried);
        }
    }

    /// <summary>Records how much of a capacity is still counted as another world's; none is kept as no record at all.</summary>
    /// <param name="amount">The amount, by its name.</param>
    /// <param name="carried">How much of its capacity was carried over and not yet given back, 0 or more.</param>
    private void SetCarriedCapacity(string amount, int carried)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(carried);
        if (carried == 0)
            _carriedCapacities.Remove(amount);
        else
            _carriedCapacities[amount] = carried;
    }

    /// <summary>Adds to an amount, up to its capacity, and returns how much was added.</summary>
    /// <param name="amount">The amount, by its name.</param>
    /// <param name="quantity">How much is offered, 0 or more; what there is no room for is not taken.</param>
    public int Add(string amount, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        int added = Math.Min(quantity, Capacity(amount) - Amount(amount));
        if (added > 0)
            _amounts[amount] = Amount(amount) + added;
        return Math.Max(added, 0);
    }

    /// <summary>Fills an amount to its capacity.</summary>
    /// <param name="amount">The amount, by its name.</param>
    public void Fill(string amount) => _amounts[amount] = Capacity(amount);

    /// <summary>
    /// Takes from an amount if the player has that much, and returns whether they did. A count run below nought
    /// (<see cref="TakeOnePastNothing"/>) still has some to spend, and runs on below it by what is taken.
    /// </summary>
    /// <param name="amount">The amount, by its name.</param>
    /// <param name="quantity">How much is asked for, 0 or more; it is taken whole or not at all.</param>
    public bool Spend(string amount, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        if (Amount(amount) < 0)
        {
            for (int each = 0; each < quantity; each++)
                TakeOnePastNothing(amount);
            return true;
        }

        if (Amount(amount) < quantity)
            return false;
        _amounts[amount] = Amount(amount) - quantity;
        return true;
    }

    /// <summary>
    /// Takes one of an amount whether any is left or not: with none left it runs on below nought
    /// (<see cref="OneFewerPastNothing"/>). A count run below nought still has some: it can be spent
    /// (<see cref="Spend"/>), and what is added to it is added to what it is.
    /// </summary>
    public void TakeOnePastNothing(string amount)
    {
        int left = Amount(amount);
        _amounts[amount] = left > 0 ? left - 1 : OneFewerPastNothing(left);
    }

    /// <summary>
    /// What a count with none left, or run below nought, becomes as one more is taken of it
    /// (<see cref="TakeOnePastNothing"/>): plainly one fewer. A game whose counts go another way there gives its own.
    /// </summary>
    public Func<int, int> OneFewerPastNothing { get; set; } = static left => left - 1;

    /// <summary>Takes from an amount, stopping at nothing left.</summary>
    /// <param name="amount">The amount, by its name.</param>
    /// <param name="quantity">How much is lost, 0 or more, as far as there is any.</param>
    public void Lose(string amount, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        _amounts[amount] = Math.Max(0, Amount(amount) - quantity);
    }

    /// <summary>
    /// Puts an amount back to a saved value, up to its capacity. A count saved run below nought
    /// (<see cref="TakeOnePastNothing"/>) comes back as it was saved.
    /// </summary>
    /// <param name="amount">The amount, by its name; its capacity must have been restored first.</param>
    /// <param name="quantity">How much of it was saved.</param>
    public void Restore(string amount, int quantity) => _amounts[amount] = Math.Min(quantity, Capacity(amount));

    /// <summary>
    /// Takes everything <paramref name="other"/> holds in place of what this one held: what is owned and what is
    /// switched on, each amount and the most of it, each need, and what of it was carried over from another world. For a
    /// player made anew who carries what the one before carried.
    /// </summary>
    /// <param name="other">The inventory copied, which is not changed; this one itself changes nothing.</param>
    public void TakeAllOf(Inventory other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
            return;
        _owned.Clear();
        _owned.UnionWith(other._owned);
        _switchedOn.Clear();
        _switchedOn.UnionWith(other._switchedOn);
        _slots = other._slots;
        _slotted.Clear();
        _slotted.AddRange(other._slotted);
        GoBy(other._grants);
        _needs.Clear();
        _needs.UnionWith(other._needs);
        _capacities.Clear();
        foreach ((string amount, int capacity) in other._capacities)
            _capacities[amount] = capacity;
        _amounts.Clear();
        foreach ((string amount, int quantity) in other._amounts)
            _amounts[amount] = quantity;
        _carriedOver.Clear();
        _carriedOver.UnionWith(other._carriedOver);
        _carriedCapacities.Clear();
        foreach ((string amount, int carried) in other._carriedCapacities)
            _carriedCapacities[amount] = carried;
    }
}
