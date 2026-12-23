namespace Engine.Looks;

/// <summary>
/// A look in a room (#5311), as the look system drives it, whatever its behaviour is written in: a mod's Luau
/// (<see cref="LiveLook"/>) or the game's own C#. The host knows a look only by this and what else of the look's contracts it
/// takes part in (<see cref="ISteppedLook"/>, <see cref="IDrawnLook"/>, <see cref="IToldLook"/>), each found once as it
/// joins the room's looks.
/// </summary>
public interface ILook
{
    /// <summary>
    /// How high it lies among the looks that give one function: 0 for the highest mod's, more for each mod beneath it, and
    /// the most there is (<see cref="GamesOwn"/>) for the game's own, which every mod's look of a function takes the place of.
    /// </summary>
    int Rank { get; }

    /// <summary>Whether it is shown as the display is now: a look not shown steps, draws and gives nothing.</summary>
    bool IsShown { get; }

    /// <summary>
    /// The function it gives of the name <paramref name="name"/> (<c>draw_&lt;name&gt;</c>, <c>load_&lt;name&gt;</c>), in the
    /// place of the next one down; none where it gives none. Asked once for each name.
    /// </summary>
    /// <param name="name">The function's whole name, such as "draw_liquid".</param>
    LookFunction? Gives(string name);

    /// <summary>The rank of the game's own looks: beneath every mod's.</summary>
    public const int GamesOwn = int.MaxValue;
}
