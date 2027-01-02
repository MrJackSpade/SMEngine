using Engine.Input;
using Engine.Ui;

namespace Engine.Core;

/// <summary>
/// Play arrived at from black: the screen stays black for a number of updates, then comes up level by level with play
/// going on beneath it, and play is its own once it is lit. Where it is told to, the game is saved as it stands as the
/// arrival begins, play's room and player set up by then.
/// </summary>
public partial class ArrivalMode : GameMode
{
    /// <summary>What play may not do beneath the fade: nothing it leads to is followed while the screen comes up.</summary>
    private static readonly PlayTerms BeneathTheFade = new() { PlayerMayDie = false, PlayerMayBeSaved = false, MayPause = false, MayConverse = false, ServicesMayTakeOver = false };

    /// <summary>The play arrived at.</summary>
    private readonly PlayingMode _playing;

    /// <summary>Where the game is saved as the arrival begins; null for no save.</summary>
    private readonly (string Room, string EntryPoint)? _savesAt;

    /// <summary>The levels the screen comes up by, and the updates each is shown.</summary>
    private readonly int _levels, _updatesALevel;

    /// <summary>The black updates left before play.</summary>
    private int _waitsLeft;

    /// <summary>The updates of play shown as the screen comes up.</summary>
    private int _faded;

    /// <summary>Whether it has begun.</summary>
    private bool _begun;

    /// <summary>What the sounds are given at the close of the update under way.</summary>
    private ClosingSoundWork _closing = ClosingSoundWork.Usual;

    /// <summary>An arrival at <paramref name="playing"/>.</summary>
    /// <param name="playing">The play arrived at.</param>
    /// <param name="waits">The updates the screen is black before play.</param>
    /// <param name="levels">The levels the screen comes up by.</param>
    /// <param name="updatesALevel">The updates each level is shown.</param>
    /// <param name="savesAt">Where the game is saved as the arrival begins; null for no save.</param>
    public ArrivalMode(PlayingMode playing, int waits, int levels, int updatesALevel, (string Room, string EntryPoint)? savesAt = null)
    {
        ArgumentNullException.ThrowIfNull(playing);
        ArgumentOutOfRangeException.ThrowIfNegative(waits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(levels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(updatesALevel);
        _playing = playing;
        _waitsLeft = waits;
        (_levels, _updatesALevel) = (levels, updatesALevel);
        _savesAt = savesAt;
    }

    /// <summary>The play arrived at.</summary>
    protected PlayingMode Playing => _playing;

    /// <inheritdoc/>
    public override GameMode? Keeps => _playing;

    /// <inheritdoc/>
    public override bool GivesMusicItsTurn => _waitsLeft == 0;

    /// <inheritdoc/>
    public override ClosingSoundWork SoundWorkAtClose => _closing;

    /// <summary>Called before the game is saved as the arrival begins, for what a game puts in order first.</summary>
    protected virtual void BeforeSaving()
    {
    }

    /// <summary>Called once the arrival has begun, the game saved where it is, before play's first update.</summary>
    protected virtual void OnBegun()
    {
    }

    /// <inheritdoc/>
    protected override void Enter()
    {
        // The black is the screen's own darkness, which this brings up level by level.
        Session.Darkness.Show(Session.Darkness.Levels);
        _begun = true;

        // Play, made beneath this, has its room and its player set up by now: the game is saved as it stands.
        if (_savesAt is { } at)
        {
            BeforeSaving();
            Session.Saves.Write(Session.Slot, SaveData.Capture(Session, at.Room, at.EntryPoint));
        }

        OnBegun();
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        if (!_begun)
            throw new InvalidOperationException("The arrival has not begun.");
        ScreenDarkness darkness = Session.Darkness;
        if (_waitsLeft > 0)
        {
            _waitsLeft--;
            _closing = ClosingSoundWork.None;
            return this;
        }

        // A whole update of play, shown at the level the screen had reached before this update's step.
        _closing = ClosingSoundWork.Usual;
        if (_playing.PlayBeneath(input, BeneathTheFade) is { } other)
            throw new InvalidOperationException($"Play beneath the arrival's fade handed over to {other.GetType().Name}; nothing play leads to is followed while the screen comes up.");
        int dark = _levels - _faded / _updatesALevel;
        _faded++;
        if (_faded < _levels * _updatesALevel)
        {
            darkness.Show(dark);
            return this;
        }

        // The last level is seen through this update, and play is its own from the next, fully lit, its fade at no pace.
        darkness.SetPace(0, 0);
        darkness.ShowThenLeave(dark, 0);
        return _playing;
    }
}
