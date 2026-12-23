namespace Engine.Looks;

/// <summary>
/// One call of a function a look gives (#5311): what it is called for, and the way to the next giver down, which
/// <see cref="Base"/> calls. Made where it is called, and kept by no one after.
/// </summary>
public readonly struct LookCall
{
    /// <summary>The looks that give the function.</summary>
    private readonly LookChain _chain;

    /// <summary>The place in the chain of the look called, the highest being 0.</summary>
    private readonly int _at;

    /// <summary>What is loaded in play, for a <c>load_</c> function of a thing made in play; none otherwise.</summary>
    private readonly LookChain.InPlay? _inPlay;

    /// <summary>The room's place loaded in, for a <c>load_</c> function of one; none otherwise.</summary>
    private readonly Engine.World.Room.OnlyLookPlace? _place;

    /// <summary>The call of the look at <paramref name="at"/> of <paramref name="chain"/>, for one of a thing, a place and something made in play.</summary>
    /// <param name="chain">The looks that give the function.</param>
    /// <param name="at">The place in the chain of the look called, the highest being 0.</param>
    /// <param name="thing">The thing drawn, for a <c>draw_</c> function; null for a <c>load_</c> one.</param>
    /// <param name="place">The room's place loaded in; null for none.</param>
    /// <param name="inPlay">What is loaded in play; null for none.</param>
    internal LookCall(LookChain chain, int at, IDrawnByLook? thing, Engine.World.Room.OnlyLookPlace? place, LookChain.InPlay? inPlay) =>
        (_chain, _at, Thing, _place, _inPlay) = (chain, at, thing, place, inPlay);

    /// <summary>The thing play needs that the function draws, for a <c>draw_</c> function; none for a <c>load_</c> one.</summary>
    public IDrawnByLook? Thing { get; }

    /// <summary>The name in the room of the place the function loads in, for a <c>load_</c> function of a room's place; none otherwise.</summary>
    public string? Place => _place?.Name;

    /// <summary>
    /// What a thing only looked at made in play is the look of, as a look sees it, for a <c>load_</c> function of one; or, for a
    /// <c>load_</c> function of a room's place, what a look sees of the thing that would be made there, where whoever placed it
    /// gave that (<see cref="Engine.World.Room.OnlyLookPlace.Seen"/>), made the first time it is asked; none otherwise.
    /// </summary>
    public object? Seen => _inPlay?.Seen ?? _place?.Seen;

    /// <summary>
    /// Has the next giver down do its part: the next look shown that gives the function, a lower mod's or the game's own, and
    /// under them all the thing itself, which draws its own picture, or the game's own thing only looked at, which is made.
    /// </summary>
    public void Base() => _chain.CallFrom(_at + 1, Thing, _place, _inPlay);

    /// <summary>
    /// Whether <see cref="Base"/> would have a look draw the thing in the game's place, with nothing drawn: whether a look shown
    /// beneath gives the function and draws the thing (<see cref="LookFunction.Draws"/>), rather than the thing draw its own
    /// picture.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is the call of no thing's drawing.</exception>
    public bool BaseDraws() => _chain.DrawsFrom(_at + 1, Thing ?? throw new InvalidOperationException("Whether the next one down draws is asked only within a draw_ function, of the thing it draws."));
}
