using Engine.Actors.Components;
using Engine.Configuration;
using Engine.Content;
using Engine.Input;
using Engine.Settings;
using Engine.Shared;
using Godot;

namespace Engine.Actors;

/// <summary>
/// Shows a player: the timeline for what they are doing, the way they face and where they aim
/// (<see cref="PlayerLooks"/>), on its child named "Picture", with the flicker after a hit. It is stepped once per
/// update, after the player has acted, and only shows; nothing in play reads it.
/// </summary>
/// <remarks>
/// As the look changes from one to another, the timeline passed through between them is played once where the
/// player's data has one. It is only shown; what the player is doing has already changed. A game's own visual made
/// from this one names its player's looks, colours the picture, shows a look by a count of play's in place of
/// playing it, and shows what else its player has.
/// </remarks>
public partial class PlayerVisual : Node2D
{
    /// <summary>How much of the player is drawn while they cannot be hurt again, with FLASHING off: half, as every other update shows them.</summary>
    private const float SeenThrough = 0.5f;

    /// <summary>What plays the timeline shown; null before the player is first shown.</summary>
    private TimelinePlayer? _player;

    /// <summary>The name of that timeline, by which a change of it is seen; empty to have the next begun afresh.</summary>
    private string _playing = "";

    /// <summary>The look last shown, by which a change from one to another is seen.</summary>
    private string _look = "";

    /// <summary>Whether what plays is the pictures between one look and the next, and not a look's own.</summary>
    private bool _passing;

    /// <summary>Whether the look is next shown from its first picture, held for what the picture showing had left (<see cref="ShowFirstPictureForTimeLeft"/>).</summary>
    private bool _firstPictureForTimeLeft;

    /// <summary>The step of the timeline the player was last shown in; null with none shown.</summary>
    public TimelineStep? Shown { get; protected set; }

    /// <summary>The look last shown; empty before any.</summary>
    protected string Look => _look;

    /// <summary>Whether what plays is the pictures between one look and the next.</summary>
    protected bool IsPassing => _passing;

    /// <summary>The name of the timeline shown; empty with none.</summary>
    protected string Playing => _playing;

    /// <summary>What plays the timeline shown; null before the player is first shown.</summary>
    protected TimelinePlayer? Played => _player;

    /// <summary>Shows <paramref name="player"/> as they are at the end of this update.</summary>
    /// <param name="player">The player, once the update has moved them.</param>
    public void Show(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        ActorVisual? picture = GetNodeOrNull<ActorVisual>("Picture");
        if (picture is null)
            return;
        // Held still, the player is shown as they were taken hold of: nothing of their pictures plays (#4595).
        if (player.State is HeldState { ShownStill: true } && Shown is not null)
            return;
        BeforeLook(player);

        string look = LookOf(player);
        string name = TimelineFor(player, look);
        if (_firstPictureForTimeLeft && _player is not null && name.Length > 0)
        {
            (_look, _passing, _playing) = (look, false, name);
            _player.ShowFirstStepForTimeLeft(player.Timelines.Get(name));
        }

        _firstPictureForTimeLeft = false;
        if (look != _look)
        {
            // A change of look may pass through a picture or two of its own before the new look's are shown.
            string? passing = PlayerLooks.Passing(player.Timelines, _look, look, player.Facing.Word(), HeldAs(player));
            _passing = passing is not null;
            _look = look;
            if (passing is not null)
                name = passing;
            _playing = "";
        }
        else if (_passing)
        {
            if (_player is { IsOver: false } && !CutsPassing(player, _playing))
                name = _playing;
            else
                _passing = false;
        }

        LookSettled(player);

        // A player not drawn on this update is gone for it; with FLASHING off, what was last drawn stays up through it (#5082).
        bool flashes = player.Flashing, onOddCount = player.Room.Clock.Updates % 2 != 0;
        bool missed = MissesUpdate(player, onOddCount);
        if (missed && !flashes && name == _playing && _player is not null)
            return;
        if (name.Length == 0 || (missed && flashes))
        {
            ShowNothing(picture);
            return;
        }

        if (name != _playing || _player is null)
        {
            FrameTimeline begun = player.Timelines.Get(name);
            _player = _player is { IsOver: false } before && before.StepIndex < begun.Steps.Count && GoesOnFrom(_playing, name)
                ? TimelinePlayer.Resuming(begun, before.StepIndex, 0)
                : new TimelinePlayer(begun, HeldLonger(player, asChangeBegins: true));
            _playing = name;
        }
        else if (CountedStep(player) is null)
        {
            _player.Step(HeldLonger(player, asChangeBegins: false));
            if (_passing && _player.IsOver)
            {
                // The passing pictures are done within this update: the look's own begin at once.
                _passing = false;
                _playing = TimelineFor(player, look);
                if (_playing.Length == 0)
                {
                    ShowNothing(picture);
                    return;
                }

                _player = new TimelinePlayer(player.Timelines.Get(_playing), HeldLonger(player, asChangeBegins: false));
            }
        }

        // A timeline's start is its first picture's first update, and is not stepped: so the step the next update
        // falls in is the one this update shows. A look shown by a count of play's shows the step that count is at.
        int step = CountedStep(player) ?? _player.StepIndex;
        Shown = _player.Timeline.Steps[step];
        picture.Show(Shown);
        Colour(player, picture);

        // After a hit the player flickers, hidden on the clock's odd updates and shown on its even ones.
        bool flickers = Flickers(player);
        Flicker(picture, flickers, flashes, onOddCount);
        AfterShown(player, picture, step, flickers, flashes, onOddCount);
    }

    /// <summary>Gives the pictures where they are loaded from. Called as the player enters a room.</summary>
    /// <param name="content">The content of the room entered, for every picture this has.</param>
    public void Bind(ContentLibrary content)
    {
        foreach (ActorVisual visual in GetChildren().OfType<ActorVisual>())
            visual.Bind(content);
    }

    /// <summary>
    /// Has the look, as the player is next shown, show its first picture at once, held for the updates the picture showing
    /// had left, with none passed through on the way.
    /// </summary>
    public void ShowFirstPictureForTimeLeft() => _firstPictureForTimeLeft = true;

    /// <summary>
    /// Shows <paramref name="visual"/> as it <paramref name="flickers"/> after a hit: gone on the clock's odd counts, or, with
    /// FLASHING off, there on them all and seen through (#4248).
    /// </summary>
    /// <param name="visual">The player's picture, or another of theirs that flickers with it.</param>
    /// <param name="flickers">Whether it is to flicker at all.</param>
    /// <param name="flashes">Whether FLASHING is on, and so it goes and comes.</param>
    /// <param name="onOddCount">Whether the clock's count is odd on this update.</param>
    protected static void Flicker(ActorVisual visual, bool flickers, bool flashes, bool onOddCount)
    {
        ArgumentNullException.ThrowIfNull(visual);
        visual.SetShown(!flickers || !flashes || !onOddCount);
        visual.SelfModulate = visual.SelfModulate with { A = flickers && !flashes ? SeenThrough : 1 };
    }

    /// <summary>Called each update the player is shown, before their look is found: what of the game's own is counted on whatever is shown.</summary>
    /// <param name="player">The player.</param>
    protected virtual void BeforeLook(Player player)
    {
    }

    /// <summary>The look <paramref name="player"/> is in. Plainly that of the states every player has (<see cref="PlayerLooks.Of"/>).</summary>
    /// <param name="player">The player.</param>
    protected virtual string LookOf(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return PlayerLooks.Of(player, player.State);
    }

    /// <summary>The name of the timeline that shows <paramref name="player"/> in <paramref name="look"/> now, or empty when their data has none. Plainly by the way they face and their aim.</summary>
    /// <param name="player">The player.</param>
    /// <param name="look">The look they are in.</param>
    protected virtual string TimelineFor(Player player, string look)
    {
        ArgumentNullException.ThrowIfNull(player);
        return PlayerLooks.TimelineFor(player.Timelines, look, player.Facing.Word(), player.Aim.Word(), []);
    }

    /// <summary>How <paramref name="player"/> holds their weapon as their look changes, by which the pictures between may be their own: their aim's word, or, aiming level with the attack held, "firing"; empty at rest.</summary>
    /// <param name="player">The player.</param>
    protected virtual string HeldAs(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Aim != Aim.Forward ? player.Aim.Word() : player.IsShotHeld(player.Input) ? "firing" : "";
    }

    /// <summary>Called each update the player is shown, once the look shown is settled (<see cref="Look"/>, <see cref="IsPassing"/>).</summary>
    /// <param name="player">The player.</param>
    protected virtual void LookSettled(Player player)
    {
    }

    /// <summary>Whether <paramref name="player"/> is not drawn on this update, as one drawn on every other update is not on the rest. Plainly never.</summary>
    /// <param name="player">The player.</param>
    /// <param name="onOddCount">Whether the clock's count is odd on this update.</param>
    protected virtual bool MissesUpdate(Player player, bool onOddCount) => false;

    /// <summary>How many updates longer than its own a picture is held that begins now: plainly as play holds the player's timed changes (<see cref="Player.PictureHold"/>).</summary>
    /// <param name="player">The player.</param>
    /// <param name="asChangeBegins">Whether the picture is the first of its timeline, and not one that follows another.</param>
    protected virtual int HeldLonger(Player player, bool asChangeBegins)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.PictureHold(asChangeBegins);
    }

    /// <summary>
    /// The step of the timeline shown that a count of play's has <paramref name="player"/> at, where the look is shown by such a
    /// count and not played by itself: a stride play counts, a distance rolled. Null, plainly, for a look that plays.
    /// </summary>
    /// <param name="player">The player.</param>
    protected virtual int? CountedStep(Player player) => null;

    /// <summary>Whether <paramref name="player"/> does something the pictures passed through hide, so that they give way at once to their look's own. Plainly nothing does.</summary>
    /// <param name="player">The player.</param>
    /// <param name="passing">The name of the timeline passed through.</param>
    protected virtual bool CutsPassing(Player player, string passing) => false;

    /// <summary>
    /// Whether the timeline <paramref name="to"/> is the one movement <paramref name="from"/> is, shown another way, as with
    /// another aim, so that it is taken up at the step the other had come to and not from its first. Plainly none is.
    /// </summary>
    /// <param name="from">The name of the timeline showing; empty as a look begins.</param>
    /// <param name="to">The name of the one that takes its place.</param>
    protected virtual bool GoesOnFrom(string from, string to) => false;

    /// <summary>Colours <paramref name="picture"/>, which has just been given the player's step. Plainly not at all.</summary>
    /// <param name="player">The player.</param>
    /// <param name="picture">Their picture.</param>
    protected virtual void Colour(Player player, ActorVisual picture)
    {
    }

    /// <summary>Whether <paramref name="player"/> flickers on this update: plainly while they cannot be hurt again after a hit, but not while they are thrown back.</summary>
    /// <param name="player">The player.</param>
    protected virtual bool Flickers(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.IsInvincible && player.State is not KnockedBackState && player.Thrown is null;
    }

    /// <summary>Called once the player's picture is shown on an update: what else the game's player has is shown by it.</summary>
    /// <param name="player">The player.</param>
    /// <param name="picture">Their picture, as it is now shown.</param>
    /// <param name="step">Which of the timeline's steps they are shown in, from 0.</param>
    /// <param name="flickers">Whether the picture flickers on this update.</param>
    /// <param name="flashes">Whether FLASHING is on.</param>
    /// <param name="onOddCount">Whether the clock's count is odd on this update.</param>
    protected virtual void AfterShown(Player player, ActorVisual picture, int step, bool flickers, bool flashes, bool onOddCount)
    {
    }

    /// <summary>Called as nothing of the player is shown on an update: what else the game's player has is taken away with their picture.</summary>
    protected virtual void OnNothingShown()
    {
    }

    /// <summary>Shows nothing of the player on this update.</summary>
    /// <param name="picture">Their picture.</param>
    private void ShowNothing(ActorVisual picture)
    {
        Shown = null;
        picture.Show("");
        OnNothingShown();
    }
}
