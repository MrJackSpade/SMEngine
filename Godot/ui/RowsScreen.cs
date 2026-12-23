using Engine.Core;
using Engine.Input;

namespace Engine.Ui;

/// <summary>
/// A screen that is a page of rows, worked as <see cref="RowsCursor"/> says. A screen of a game is one of these: it lays
/// its page out (<see cref="Lay"/>), in the look the game gives, and says what taking each row does
/// (<see cref="Take"/>) and what leaving does (<see cref="Back"/>). It may fade in, and fade out before it hands over
/// (<see cref="FadeOutTo"/>).
/// </summary>
public abstract partial class RowsScreen : GameMode
{
    /// <summary>What a screen lays out for the rows screen to work.</summary>
    /// <param name="Rows">The rows, already added to what they are shown on.</param>
    /// <param name="Cursor">What points at the row chosen, already added; it is played on once an update.</param>
    /// <param name="Fade">What the screen comes up out of black by and goes back into it by, already added; null for a screen that does neither.</param>
    /// <param name="MoveSound">The sound of the cursor moving to another row.</param>
    protected sealed record Laid(MenuRows Rows, CinematicSprite Cursor, ScreenFade? Fade, string MoveSound);

    /// <summary>The cursor on the rows; null until the screen is shown.</summary>
    private RowsCursor? _cursor;

    /// <summary>What the screen fades by; null for one that does not, and until it is shown.</summary>
    private ScreenFade? _fade;

    /// <summary>The sound of the cursor moving to another row.</summary>
    private string _moveSound = "";

    /// <summary>Makes what follows once the screen has faded out; null while nothing waits on it.</summary>
    private Func<GameMode>? _afterFade;

    /// <summary>The row the cursor is on, the first being 0.</summary>
    protected int Row => Cursor.Row;

    /// <summary>The rows as laid out.</summary>
    /// <exception cref="InvalidOperationException">The screen has not been shown.</exception>
    protected MenuRows Rows => Cursor.Rows;

    /// <summary>The channel its sounds are asked for on.</summary>
    protected virtual string SoundChannel => "menu";

    private RowsCursor Cursor => _cursor ?? throw new InvalidOperationException($"The screen \"{GetType().Name}\" has not been shown.");

    /// <summary>Lays the screen out: its backdrop, its heading, its rows and its cursor, each added to where it is shown.</summary>
    protected abstract Laid Lay();

    /// <summary>What taking <paramref name="row"/> does: the mode that follows at once, or this screen to stay on it (as one that fades out first does).</summary>
    /// <param name="row">The row the cursor is on.</param>
    protected abstract GameMode Take(int row);

    /// <summary>What leaving the screen by back does: the mode that follows at once, or this screen to stay on it.</summary>
    protected abstract GameMode Back();

    /// <summary>Called once the screen is laid out and its cursor stands on its first row.</summary>
    protected virtual void OnShown()
    {
    }

    /// <summary>What the screen does of its own each update before its rows are worked, once it has faded in: a mode to go on with in place of working them (this screen to wait), or null to work them.</summary>
    /// <param name="input">The update's input.</param>
    protected virtual GameMode? BeforeRows(GameInput input) => null;

    /// <summary>Called as the player moves the cursor to another row, before it stands there.</summary>
    protected virtual void OnMoved()
    {
    }

    /// <summary>Called as the cursor comes to stand on <paramref name="row"/>, as rows are shown and at every move: for what the screen writes of the row.</summary>
    /// <param name="row">The row.</param>
    protected virtual void OnRowChosen(int row)
    {
    }

    /// <summary>Whether <paramref name="row"/> takes left and right (<see cref="TakeSide"/>).</summary>
    /// <param name="row">The row the cursor is on.</param>
    protected virtual bool TakesSides(int row) => false;

    /// <summary>What left or right does on a row that takes them; the sound of the cursor moving is played.</summary>
    /// <param name="row">The row the cursor is on.</param>
    /// <param name="by">-1 for left, 1 for right.</param>
    protected virtual void TakeSide(int row, int by)
    {
    }

    /// <inheritdoc/>
    protected override void Enter()
    {
        Laid laid = Lay();
        _fade = laid.Fade;
        _moveSound = laid.MoveSound;
        _cursor = new RowsCursor(laid.Cursor, moved: () => { Sound(_moveSound); OnMoved(); }, stood: OnRowChosen) { TakesSides = TakesSides };
        _cursor.Show(laid.Rows, 0);
        _fade?.FadeIn(_fade.Levels);
        OnShown();
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        RowsCursor cursor = Cursor;
        cursor.Animate();
        if (_fade is { IsDone: false } fade)
        {
            fade.Step();
            if (!fade.IsDone || _afterFade is not { } then)
                return this;
            _afterFade = null;
            return then();
        }

        if (BeforeRows(input) is { } instead)
            return instead;
        switch (cursor.Step(input))
        {
            case RowsCursor.Asked.Back:
                return Back();
            case RowsCursor.Asked.Taken:
                return Take(cursor.Row);
            case RowsCursor.Asked.Left:
                Sound(_moveSound);
                TakeSide(cursor.Row, -1);
                return this;
            case RowsCursor.Asked.Right:
                Sound(_moveSound);
                TakeSide(cursor.Row, 1);
                return this;
            default:
                return this;
        }
    }

    /// <summary>Shows <paramref name="rows"/> in place of the rows the screen had, the cursor on <paramref name="row"/> of them.</summary>
    /// <param name="rows">The rows now shown, already added to where they are shown.</param>
    /// <param name="row">The row the cursor stands on, the first being 0.</param>
    protected void ShowRows(MenuRows rows, int row) => Cursor.Show(rows, row);

    /// <summary>Fades the screen out, and then goes on; nothing more is asked of the player meanwhile.</summary>
    /// <param name="then">Makes what follows, once the screen is black.</param>
    /// <exception cref="InvalidOperationException">The screen was laid out with nothing to fade by.</exception>
    protected void FadeOutTo(Func<GameMode> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        ScreenFade fade = _fade ?? throw new InvalidOperationException($"The screen \"{GetType().Name}\" has nothing to fade out by.");
        fade.FadeOut(fade.Levels);
        _afterFade = then;
    }

    /// <summary>Asks for the sound named <paramref name="sound"/> on the screen's channel.</summary>
    /// <param name="sound">The sound's name.</param>
    protected void Sound(string sound) => Session.Sounds.Request(sound, channel: SoundChannel);
}
