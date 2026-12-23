namespace Engine.Looks;

/// <summary>
/// The looks of a room that give one function, by name (#5311), the highest first and the game's own last, each asked for it
/// once, as the chain is found or as it joins the room's looks after: what is
/// called in the game's place, each giver having the next one down do its part where it asks (<see cref="LookCall.Base"/>).
/// Under them all is the game's own thing: a thing play needs draws its own picture, or a thing only looked at is made.
/// </summary>
internal sealed class LookChain
{
    /// <summary>The function's whole name, such as "draw_liquid".</summary>
    private readonly string _name;

    /// <summary>The looks that give it, shown or not, each with its function, the highest first.</summary>
    private readonly List<(ILook Look, LookFunction Function)> _givers = [];

    /// <summary>Makes the game's own thing at the room's place of the name given; null for a function that loads in no place.</summary>
    private readonly Action<string>? _makesPlace;

    /// <summary>Whether the call now under way of a thing's drawing came down to the thing's own picture.</summary>
    private bool _reachedOwn;

    /// <summary>The looks of <paramref name="looks"/> that give <paramref name="name"/>, ranked; <paramref name="makesPlace"/> makes the game's own thing at a place, for a <c>load_</c> function.</summary>
    /// <param name="name">The function's whole name, such as "draw_liquid".</param>
    /// <param name="looks">The room's looks, in the order those that rank alike are to be asked in.</param>
    /// <param name="makesPlace">Given the place's name; null for a function that loads in no place of the room's.</param>
    public LookChain(string name, IEnumerable<ILook> looks, Action<string>? makesPlace)
    {
        (_name, _makesPlace) = (name, makesPlace);
        foreach (ILook look in looks)
            TakeIn(look);
    }

    /// <summary>Takes <paramref name="look"/> in, where it gives the function, after those that rank as high; answers whether it is the first.</summary>
    /// <param name="look">The look, not taken in already.</param>
    public bool TakeIn(ILook look)
    {
        if (look.Gives(_name) is not { } function)
            return false;
        int at = _givers.Count;
        while (at > 0 && _givers[at - 1].Look.Rank > look.Rank)
            at--;
        _givers.Insert(at, (look, function));
        return _givers.Count == 1;
    }

    /// <summary>Lets go of <paramref name="look"/>, where it is one that gives the function; answers whether it was the last.</summary>
    /// <param name="look">The look, whether or not it gives the function.</param>
    public bool LetGo(ILook look)
    {
        for (int at = 0; at < _givers.Count; at++)
        {
            if (!ReferenceEquals(_givers[at].Look, look))
                continue;
            _givers.RemoveAt(at);
            return _givers.Count == 0;
        }

        return false;
    }

    /// <summary>Whether no look gives it.</summary>
    public bool IsEmpty => _givers.Count == 0;

    /// <summary>The highest look shown that gives it; none where none does.</summary>
    public ILook? Top
    {
        get
        {
            foreach ((ILook look, _) in _givers)
            {
                if (look.IsShown)
                    return look;
            }

            return null;
        }
    }

    /// <summary>Has the looks draw <paramref name="thing"/> this frame, and answers whether it draws its own picture.</summary>
    /// <param name="thing">The thing the function draws.</param>
    public bool Draws(IDrawnByLook thing)
    {
        _reachedOwn = false;
        CallFrom(0, thing, null, null);
        return _reachedOwn;
    }

    /// <summary>Has the highest look shown that gives it load in the place <paramref name="place"/>, or the game's own thing be made there.</summary>
    /// <param name="place">The place, with nothing made there.</param>
    public void Loads(Engine.World.Room.OnlyLookPlace place) => CallFrom(0, null, place, null);

    /// <summary>
    /// Has the highest look shown that gives it load in place of a thing only looked at made in play, handed <paramref name="seen"/>;
    /// or <paramref name="make"/> make the game's own.
    /// </summary>
    /// <param name="seen">What it is the look of, as a look sees it.</param>
    /// <param name="make">Makes the game's own thing.</param>
    public void LoadsInPlay(object seen, Action make) => CallFrom(0, null, null, new InPlay(seen, make));

    /// <summary>Calls the first giver shown from <paramref name="from"/> on; where there is none, the game's own thing does its part.</summary>
    /// <param name="from">The place in the chain asked first, the highest look's being 0.</param>
    /// <param name="thing">The thing drawn; null for a <c>load_</c> function.</param>
    /// <param name="place">The room's place loaded in; null for none.</param>
    /// <param name="inPlay">What is loaded in play; null for none.</param>
    public void CallFrom(int from, IDrawnByLook? thing, Engine.World.Room.OnlyLookPlace? place, InPlay? inPlay)
    {
        for (int at = from; at < _givers.Count; at++)
        {
            if (!_givers[at].Look.IsShown)
                continue;
            _givers[at].Function.Call(new LookCall(this, at, thing, place, inPlay));
            return;
        }

        if (thing is not null)
            _reachedOwn = true;
        else if (inPlay is not null)
            inPlay.Make();
        else
            (_makesPlace ?? throw new InvalidOperationException("A function of drawing was called with no thing to draw."))(place?.Name ?? throw new InvalidOperationException("A function of loading was called with no place."));
    }

    /// <summary>
    /// Whether a giver shown from <paramref name="from"/> on draws <paramref name="thing"/> in the game's place, each asked in turn
    /// and none called, rather than the thing draw its own picture.
    /// </summary>
    /// <param name="from">The place in the chain asked first, the highest look's being 0.</param>
    /// <param name="thing">The thing the function draws.</param>
    public bool DrawsFrom(int from, IDrawnByLook thing)
    {
        for (int at = from; at < _givers.Count; at++)
        {
            if (_givers[at].Look.IsShown && _givers[at].Function.Draws(thing))
                return true;
        }

        return false;
    }

    /// <summary>A thing only looked at made in play: what it is the look of, as a look sees it, and what makes the game's own.</summary>
    /// <param name="Seen">What it is the look of, read-only and of a kind that is a look's.</param>
    /// <param name="Make">Makes the game's own thing.</param>
    internal sealed record InPlay(object Seen, Action Make);
}
