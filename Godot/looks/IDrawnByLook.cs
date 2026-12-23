namespace Engine.Looks;

/// <summary>
/// A thing play needs, which a look may draw in its place (#5311), as a room's liquid: the looks that give
/// <c>draw_&lt;name&gt;</c> of its <see cref="LookName"/>, a mod's or the game's own, are asked to draw it each frame shown, the
/// highest first, each having the next one down draw where it asks (<see cref="LookCall.Base"/>, <c>self:draw_base()</c>), and
/// the thing draws its own picture only where the last of them asks. The thing itself, its sound and its timing stay the game's.
/// </summary>
public interface IDrawnByLook
{
    /// <summary>The name a look's function of it is called by, after <c>draw_</c>.</summary>
    string LookName { get; }

    /// <summary>Has it draw its own picture, or not, until told otherwise.</summary>
    /// <param name="shown">Whether it draws it: false where a look draws the thing and asks for no more. Told each frame a look may draw it.</param>
    void ShowOwn(bool shown);

    /// <summary>It as a mod's look sees it, which its function is given: a thing of a kind that is a look's.</summary>
    object Seen { get; }
}
