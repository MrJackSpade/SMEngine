using Engine.Core;

namespace Engine.Ui;

/// <summary>
/// A menu of settings as the rows on its pages work it (<see cref="ISettingsRows"/>): the game it is of, what makes its rows,
/// the room played beneath it, the page shown, and what its book of pages does.
/// </summary>
public interface ISettingsMenu
{
    /// <summary>The game.</summary>
    GameSession Session { get; }

    /// <summary>What makes the menu's rows, once a menu.</summary>
    OptionRows Make { get; }

    /// <summary>The name of the room played beneath the menu; empty at home, and for a room made from no scene.</summary>
    string Room { get; }

    /// <summary>The menu itself, which a screen laid over it hands back to.</summary>
    GameMode Mode { get; }

    /// <summary>The name of the page shown now.</summary>
    string ShownPage { get; }

    /// <summary>Shows the page named <paramref name="page"/>, the cursor on <paramref name="row"/>.</summary>
    /// <param name="page">The page's name.</param>
    /// <param name="row">The row the cursor stands on, from 0.</param>
    void Show(string page, int row = 0);

    /// <summary>Shows the page named <paramref name="page"/> as one asked from the page shown, which leaving it goes back to.</summary>
    /// <param name="page">The page's name.</param>
    void Ask(string page);

    /// <summary>Goes back from the page shown.</summary>
    void Back();

    /// <summary>Lays the page shown out again as the settings now stand, the cursor where it is.</summary>
    void LayOut();

    /// <summary>Asks for text, <paramref name="before"/> already there, which narrows what <paramref name="narrow"/> is given as it is typed.</summary>
    /// <param name="before">What is there as it is asked for, and what cancel puts back.</param>
    /// <param name="narrow">Given what is typed, as it is typed and as it is kept.</param>
    void AskText(string before, Action<string> narrow);

    /// <summary>Lays <paramref name="screen"/> over the menu, which it hands back to.</summary>
    /// <param name="screen">A screen made over <see cref="Mode"/>.</param>
    void Open(GameMode screen);

    /// <summary>Keeps what was set, as leaving the menu does.</summary>
    void Keep();
}
