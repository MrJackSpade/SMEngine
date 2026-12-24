namespace Engine.Actors;

/// <summary>
/// What a player has taken in their hand to use, of the things they carry (<see cref="Inventory"/>): ammunition they
/// have some of, or equipment that is switched on; or nothing. It is chosen round a ring, by itself, or only for as
/// long as its use is held, and may be put away again once it has been used. What having a thing in hand does, and
/// what asks for a choice, are the game's.
/// </summary>
/// <param name="inventory">What the player carries.</param>
/// <remarks>It is kept by whatever asks for the choice: a game's controls, not its player.</remarks>
public sealed class ItemInHand(Inventory inventory)
{
    /// <summary>What was in hand before something was taken only while its use is held; null while nothing is so taken.</summary>
    private string? _before;

    /// <summary>What is in hand, by name; empty for nothing.</summary>
    public string Selected { get; private set; } = "";

    /// <summary>Whether what is in hand is put away once it has been used, which is the game's to do (<see cref="PutAway"/>).</summary>
    public bool PutAwayOnceUsed { get; set; }

    /// <summary>Another of the same player's, with the same in hand: what a choice would come to is asked of it, and this one is left as it is.</summary>
    public ItemInHand Copy() => new(inventory) { _before = _before, Selected = Selected, PutAwayOnceUsed = PutAwayOnceUsed };

    /// <summary>Whether <paramref name="item"/> can be taken in hand: ammunition there is some of, or equipment that is switched on.</summary>
    /// <param name="item">Its name; empty, for nothing in hand, always can.</param>
    public bool CanSelect(string item)
    {
        ArgumentNullException.ThrowIfNull(item);

        // A count is some while it is not nought: one run below nought is too.
        return item.Length == 0 || (inventory.Capacity(item) > 0 ? inventory.Amount(item) != 0 : inventory.IsOn(item));
    }

    /// <summary>Whether what is in hand is what lets the player do what <paramref name="ability"/> names.</summary>
    /// <param name="ability">What is done with it.</param>
    public bool Holds(string ability) => Selected.Length > 0 && inventory.Grants(Selected, ability);

    /// <summary>Takes <paramref name="item"/> in hand; given nothing, nothing.</summary>
    /// <exception cref="ArgumentException">It cannot be taken in hand now.</exception>
    /// <param name="item">Its name; empty for nothing.</param>
    public void Select(string item)
    {
        if (!CanSelect(item))
            throw new ArgumentException($"\"{item}\" cannot be taken in hand now.", nameof(item));
        Selected = item;
    }

    /// <summary>Puts what is in hand away.</summary>
    public void PutAway()
    {
        Selected = "";
        PutAwayOnceUsed = false;
    }

    /// <summary>Takes in hand the next thing that can be after what is there, round the ring: nothing in hand is on it too.</summary>
    /// <param name="ring">What can be taken in hand, in the order the choice goes round it.</param>
    /// <param name="putAwayOnceUsed">Whether what is taken, if anything, is put away once it has been used.</param>
    public void SelectNext(IEnumerable<string> ring, bool putAwayOnceUsed)
    {
        string[] round = ["", .. ring];
        int at = Array.IndexOf(round, Selected);
        do
        {
            at = (at + 1) % round.Length;
        }
        while (!CanSelect(round[at]));
        Selected = round[at];
        PutAwayOnceUsed = Selected.Length > 0 && putAwayOnceUsed;
    }

    /// <summary>Takes <paramref name="item"/> in hand where it can be, or, in hand already, puts it away. Returns whether what is in hand changed.</summary>
    /// <param name="item">Its name.</param>
    public bool Toggle(string item)
    {
        string before = Selected;
        Selected = Selected == item ? "" : CanSelect(item) ? item : Selected;
        if (Selected == before)
            return false;
        PutAwayOnceUsed = false;
        return true;
    }

    /// <summary>
    /// Has <paramref name="held"/> in hand for as long as it is given, update by update, and what was there before back
    /// as it no longer is, where that can still be taken. What is in hand already is used from there, and stays. Returns
    /// whether what is in hand changed.
    /// </summary>
    /// <param name="held">What is used while held; null for nothing held.</param>
    public bool HoldToUse(string? held)
    {
        if (held is not null && held == Selected && _before is null)
            return false;
        string before = Selected;
        if (held is not null)
        {
            _before ??= Selected;
            Selected = held;
        }
        else if (_before is { } back)
        {
            Selected = CanSelect(back) ? back : "";
            _before = null;
        }

        if (Selected == before)
            return false;
        PutAwayOnceUsed = false;
        return true;
    }

    /// <summary>Takes <paramref name="item"/> in hand until what is held to use is let go (<see cref="HoldToUse"/>), which brings back what was there.</summary>
    /// <param name="item">Its name.</param>
    public void TakeForNow(string item)
    {
        _before ??= Selected;
        Selected = item;
    }
}
