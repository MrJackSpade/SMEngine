namespace Engine.Looks;

/// <summary>
/// A function a look gives in the place of the next one down (#5311), as <c>draw_liquid</c> or <c>load_real_water</c>: a mod's
/// Luau or the game's own C#, called alike. Within it, <see cref="LookCall.Base"/> has the next one down do its part.
/// </summary>
public abstract class LookFunction
{
    /// <summary>Does what the function does, in <paramref name="call"/>.</summary>
    /// <param name="call">What it is called for, and the way to the next giver down.</param>
    public abstract void Call(in LookCall call);

    /// <summary>
    /// Whether, called to draw <paramref name="thing"/>, it draws it in the game's place rather than have the next one down
    /// draw it; asked, with nothing drawn, only where a look above it asks (<see cref="LookCall.BaseDraws"/>).
    /// </summary>
    /// <param name="thing">The thing it would be called for.</param>
    public abstract bool Draws(IDrawnByLook thing);

    /// <summary>
    /// The game's own function that <paramref name="giving"/> is, which draws a thing exactly where <paramref name="draws"/>
    /// says, by the same condition its drawing goes by.
    /// </summary>
    /// <param name="giving">What the function does in a call of it.</param>
    /// <param name="draws">Whether it draws a thing itself, asked without its being called.</param>
    public static LookFunction Of(LookGiving giving, Func<IDrawnByLook, bool> draws)
    {
        ArgumentNullException.ThrowIfNull(giving);
        ArgumentNullException.ThrowIfNull(draws);
        return new Native(giving, draws);
    }

    /// <summary>A function of the game's own (<see cref="Of"/>).</summary>
    /// <param name="giving">What the function does in a call of it.</param>
    /// <param name="draws">Whether it draws a thing itself.</param>
    private sealed class Native(LookGiving giving, Func<IDrawnByLook, bool> draws) : LookFunction
    {
        /// <inheritdoc/>
        public override void Call(in LookCall call) => giving(call);

        /// <inheritdoc/>
        public override bool Draws(IDrawnByLook thing) => draws(thing);
    }
}

/// <summary>What a function of the game's own does in a call of it (<see cref="LookFunction.Of"/>).</summary>
/// <param name="call">What it is called for, and the way to the next giver down.</param>
public delegate void LookGiving(in LookCall call);
