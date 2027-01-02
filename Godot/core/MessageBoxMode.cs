using Engine.Input;
using Engine.Ui;

namespace Engine.Core;

/// <summary>
/// A message being shown. The mode it was asked for in is kept beneath it and does not run. The game names how its
/// messages are shown (<see cref="GameDefinition.MessageBoxFile"/>): each is seen through a window that opens and
/// closes, as its <see cref="MessageBoxStyle"/> says: something of the game's own where it has it
/// (<see cref="GameDefinition.ShowsMessage"/>), and otherwise a box, its message written out where the game writes it
/// (<see cref="GameDefinition.WritesMessage"/>) or a picture of it. The answer is given to whoever asked as
/// the mode beneath comes back.
/// </summary>
/// <remarks>
/// A message goes through these, an update at a time: nothing showing for the style's updates before
/// opening; the window opening from nothing by the style's step, the first update of it showing nothing, until it
/// is fully open; for a message that is held, its hold; then waiting. A plain message waits until any action at all
/// is held, a new press or not. A question looks at the player's presses only every so many updates, and a press
/// is new if it was not held at the look before (at first, on the update the message was asked for): confirm
/// answers with the choice showing, cancel answers no whatever shows, and otherwise one of the style's move actions
/// shows the other choice, whose sound is heard on the next update, which looks at nothing. The pointer (#4627) closes a
/// plain message pressed or asking to go back; on a question, from its first look on and on any update, it marks the
/// answer it moves onto as a move action shows it, gives the one it presses, and asking to go back answers no. The window then closes
/// from fully open, beginning on the update the message was dismissed, to nothing; and after the style's updates
/// after closing, the mode beneath comes back. A question that names what follows a yes (<see cref="AfterYes"/>)
/// and is answered yes sounds its sound on the update its window shows nothing, waits, and brings up its second
/// message the same way before the mode beneath comes back.
/// </remarks>
public partial class MessageBoxMode : GameMode
{
    /// <summary>The mode it is laid over and hands back to.</summary>
    private GameMode _returnsTo;

    /// <summary>The message asked for, by name.</summary>
    private readonly string _message;

    /// <summary>Who is given a question's answer, as the mode beneath comes back; null for a plain message.</summary>
    private readonly Action<bool>? _answered;

    /// <summary>The message showing now: the one asked for, or the one that follows a yes to it.</summary>
    private string _shown;

    /// <summary>Whether the message showing now asks yes or no.</summary>
    private bool _asks;

    /// <summary>How many updates the message showing now stays up before it can be dismissed.</summary>
    private int _hold;

    /// <summary>What shows the message; null until it takes control.</summary>
    private MessageBox? _box;

    /// <summary>How the game's messages are shown; null until it takes control.</summary>
    private MessageBoxStyle? _style;

    /// <summary>For a question, whether the choice showing is yes, which it begins at.</summary>
    private bool _yes = true;

    /// <summary>The message and the answer chosen that the box shows now; null before it shows any.</summary>
    private (string Message, bool? Answer)? _showing;

    /// <summary>A plain message, named <paramref name="message"/> in the game's words, laid over <paramref name="returnsTo"/>.</summary>
    /// <param name="returnsTo">The mode kept beneath it, which it hands back to.</param>
    /// <param name="message">The message's name.</param>
    public MessageBoxMode(GameMode returnsTo, string message)
    {
        ArgumentNullException.ThrowIfNull(returnsTo);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        _returnsTo = returnsTo;
        _message = message;
        _shown = message;
    }

    /// <summary>A message that asks yes or no, giving the answer to <paramref name="answered"/> as it is dismissed.</summary>
    /// <param name="returnsTo">The mode kept beneath it, which it hands back to.</param>
    /// <param name="message">The message's name.</param>
    /// <param name="answered">Given true for yes and false for no, just before the mode beneath comes back.</param>
    public MessageBoxMode(GameMode returnsTo, string message, Action<bool> answered) : this(returnsTo, message)
    {
        ArgumentNullException.ThrowIfNull(answered);
        _answered = answered;
        _asks = true;
    }

    /// <summary>Music played while the message shows, by name; the music there was comes back after. Empty for none.</summary>
    public string Fanfare { get; init; } = "";

    /// <summary>How many updates the message stays up before it can be dismissed.</summary>
    public int HoldUpdates { get; init; }

    /// <summary>For a question, what follows a yes before the mode beneath comes back; null for nothing.</summary>
    public MessageAfterYes? AfterYes { get; init; }

    /// <summary>
    /// What the player held on the update the message was asked for. A question shown through a window takes a
    /// press as new against it at its first look.
    /// </summary>
    public GameInput HeldBefore { get; init; } = GameInput.None;

    /// <summary>
    /// Whether this message opens as another hands back, with play still covered: it then asks for no silence of
    /// its own, whatever its style says.
    /// </summary>
    public bool FollowsAnother { get; init; }

    /// <summary>Whether this message cut off the sounds playing as it opened.</summary>
    public bool CutSoundsOff { get; private set; }

    /// <summary>What it is doing now; none until it takes control.</summary>
    private Engine.Actors.Components.StateMachine<MessageBoxMode>? _phase;

    /// <summary>What the player wants on the update being played.</summary>
    private GameInput _input = GameInput.None;

    /// <summary>The mode in control after the update being played: this one, until its last update says another.</summary>
    private GameMode? _handsTo;

    /// <summary>How far open the window shows now, from its middle, in pixels; 0 for shut.</summary>
    private int _radius;

    /// <summary>The answer a question was given, true for yes; no until one is.</summary>
    private bool _answer;

    /// <summary>The actions a question looks at that were held at its last look, against which a press is new.</summary>
    private HashSet<GameAction> _heldAtLastLook = [];

    /// <summary>What <see cref="SoundWorkAtClose"/> says of the update just played.</summary>
    private ClosingSoundWork _closing = ClosingSoundWork.Usual;

    /// <summary>
    /// A message holds what it covers still, and the clock with it: its updates are not counted, the one that hands
    /// back among them.
    /// </summary>
    public override bool CountsOnClock => false;

    /// <summary>
    /// A message shown through a window does the sounds' work itself while it covers play: the music gets no turn
    /// as its updates open.
    /// </summary>
    public override bool GivesMusicItsTurn => false;

    /// <summary>
    /// What closes the update just played. Shown through a window, an update gives the music a turn and the sounds
    /// one, unless it is one of the pauses' updates, which do as the style says, or the update that shows a
    /// question's choice moved, which gives neither.
    /// </summary>
    public override ClosingSoundWork SoundWorkAtClose => _closing;

    /// <inheritdoc/>
    public override GameMode? Keeps => _returnsTo;

    /// <inheritdoc/>
    protected override void Enter()
    {
        _box = new MessageBox { Name = "MessageBox" };
        AddChild(_box);
        _hold = HoldUpdates;
        string file = Session.Definition.MessageBoxFile;
        if (file.Length == 0)
            throw new InvalidOperationException("The game's definition names no file that says how its messages are shown.");
        _style = MessageBoxStyle.Read(Session.Content, file);
        _heldAtLastLook = HeldOf(HeldBefore, _style);
        _phase = new Engine.Actors.Components.StateMachine<MessageBoxMode>(this, OpeningFromShut(_style.BeforeOpening));

        // What play asked to hear on the update that asked for the message was asked for first. A style may leave the
        // sounds playing under a message and have only its fanfare stop them.
        bool silences = (_style.SilencesSounds && !FollowsAnother)
            || (_style.FanfareSilencesSounds && Fanfare.Length > 0);
        CutSoundsOff = silences && Session.Definition.MessagesCutSoundsOff(Session);
        if (CutSoundsOff)
            Session.Sounds.StopAll();
        ShowMessage();
        if (Fanfare.Length > 0)
            Session.Sounds.RequestFanfare(Fanfare);
    }

    /// <summary>Shows the message as it now stands, of the answer chosen, as far open as the window is.</summary>
    private void ShowMessage()
    {
        MessageBox box = _box ?? throw NotShown();
        MessageBoxStyle style = _style ?? throw NotShown();
        (string Message, bool? Answer) showing = (_shown, _asks ? _yes : null);
        if (_showing?.Message != showing.Message)
        {
            box.Show(Session.Definition.ShowsMessage(Session, _shown, _asks, style)
                ?? new BoxedMessage(_shown, _asks, Session.Definition.WritesMessage(Session, _shown, style.Lettering), style, Session.Content, Session.Text));
            box.Shown?.Holds(_hold);
        }

        ShownMessage shown = box.Shown ?? throw NotShown();
        if (_showing != showing && showing.Answer is { } yes)
            shown.Choose(yes);
        _showing = showing;
        shown.Open(style.CentreY, _radius, style.FullRadius);
    }

    /// <summary>The failure of a message played before it has taken control.</summary>
    private static InvalidOperationException NotShown() => new("The message has not been shown.");

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        (_returnsTo as IStepsCovered)?.StepCovered();
        _closing = new ClosingSoundWork(MusicTurn: true, SoundTurns: 1);
        (_box?.Shown as Ui.IStepsWhileShown)?.Step();
        (_input, _handsTo) = (input, this);
        (_phase ?? throw NotShown()).Step();
        return _handsTo;
    }

    /// <summary>
    /// Has the message lie over <paramref name="mode"/> and hand control back to it, in place of the mode it was made
    /// over: for a mode that is itself laid over that one and is not done, as a pause is over play while it darkens
    /// the picture. That mode then takes back for the one beneath it (<see cref="GameMode.TakeBack"/>) and plays what
    /// of it goes on beneath the message.
    /// </summary>
    /// <param name="mode">The mode it hands back to from now on, and keeps on screen beneath it.</param>
    public void HandBackTo(GameMode mode)
    {
        ArgumentNullException.ThrowIfNull(mode);
        _returnsTo = mode;
    }

    /// <summary>Turns from the question answered yes to the message that follows it, sounding its sound.</summary>
    /// <param name="after">The message that follows, its hold and its sound.</param>
    private void Follow(MessageAfterYes after)
    {
        if (after.Sound.Length > 0)
            Session.Sounds.Request(after.Sound, channel: "menu");
        (_shown, _asks, _hold) = (after.Message, false, after.HoldUpdates);
    }

    /// <summary>A pause of nothing: what each of its updates does of the sounds' work and of what lies beneath.</summary>
    /// <param name="updates">An entry for each of its updates; none for a pause that gives the music a turn and the sounds one on each.</param>
    private sealed class PauseRun(IReadOnlyList<MessagePauseUpdate> updates)
    {
        /// <summary>How many of its updates have been played.</summary>
        private int _at;

        /// <summary>
        /// One update of the pause does what its entry says of the sounds' work, and opens the update of what lies
        /// beneath if it says so.
        /// </summary>
        /// <param name="owner">The message paused.</param>
        public void Play(MessageBoxMode owner)
        {
            if (_at >= updates.Count)
                return;
            MessagePauseUpdate update = updates[_at++];
            owner._closing = new ClosingSoundWork(update.MusicTurn, update.SoundTurns);
            if (update.OpensRoom)
                (owner._returnsTo as IStepsBeneath)?.StepBeneath();
        }
    }

    /// <summary>Nothing shows yet, for the updates before its window begins to open.</summary>
    /// <param name="updates">How many updates show nothing.</param>
    /// <param name="pause">What each of them does.</param>
    private sealed class BeforeOpening(int updates, IReadOnlyList<MessagePauseUpdate> pause) : Engine.Actors.Components.State<MessageBoxMode>
    {
        private readonly PauseRun _pause = new(pause);
        private int _wait = updates;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner)
        {
            _pause.Play(owner);
            return --_wait == 0 ? new Opening() : this;
        }
    }

    /// <summary>Its window is opening, a step an update.</summary>
    private sealed class Opening : Engine.Actors.Components.State<MessageBoxMode>
    {
        /// <summary>How far open it shows on the next update of its opening.</summary>
        private int _nextRadius;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner)
        {
            MessageBoxStyle style = owner._style ?? throw NotShown();
            owner._radius = _nextRadius;
            owner.ShowMessage();
            if (owner._radius < style.FullRadius)
            {
                _nextRadius += style.RadiusStep;
                return this;
            }

            return owner._hold > 0 ? new Held(owner._hold, style.FirstReadUpdates) : new Waiting(style.FirstReadUpdates);
        }
    }

    /// <summary>It stands fully open and cannot be dismissed yet.</summary>
    /// <param name="updates">How many updates it is held.</param>
    /// <param name="thenWaits">How many updates pass before a question first looks at the buttons.</param>
    private sealed class Held(int updates, int thenWaits) : Engine.Actors.Components.State<MessageBoxMode>
    {
        private int _wait = updates;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner) => --_wait == 0 ? new Waiting(thenWaits) : this;
    }

    /// <summary>It stands fully open for the player to dismiss or answer.</summary>
    /// <param name="updates">How many updates pass before a question first looks at the buttons.</param>
    private sealed class Waiting(int updates) : Engine.Actors.Components.State<MessageBoxMode>
    {
        /// <summary>The updates left before a question's next look.</summary>
        private int _wait = updates;

        /// <summary>Whether the choice showing has just moved, whose sound the next update asks for.</summary>
        private bool _choiceMoved;

        /// <summary>Whether the buttons have first been looked at, from which on the pointer answers too (#4627).</summary>
        private bool _looked;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner)
        {
            MessageBoxStyle style = owner._style ?? throw NotShown();
            GameInput input = owner._input;
            if (!owner._asks)
            {
                if (input.AnyHeld || input.Pointer.Pressed || input.Pointer.Back)
                    return owner.BeginClosing(style);
                if (style.WaitingTurnsOnlyWhileHeld)
                    owner._closing = ClosingSoundWork.None;
                return this;
            }
            if (_choiceMoved)
            {
                // The update that shows the moved choice asks for its sound and gives neither music nor sounds a turn.
                _choiceMoved = false;
                if (style.MoveSound.Length > 0)
                    owner.Session.Sounds.Request(style.MoveSound, channel: "menu");
                owner._closing = ClosingSoundWork.None;
                return this;
            }

            // Once the buttons have been looked at, the pointer marks the answer it moves onto, a press on one
            // gives it, and asking to go back answers no, on any update (#4627).
            if (_looked && AskedOfPointer(owner, input.Pointer, style) is { } given)
                return given;
            if (_wait > 0)
            {
                _wait--;
                return this;
            }

            _wait = style.UpdatesBetweenReads;
            _looked = true;
            HashSet<GameAction> held = HeldOf(input, style);
            var pressed = new HashSet<GameAction>(held.Where(action => !owner._heldAtLastLook.Contains(action)));
            owner._heldAtLastLook = held;
            if (pressed.Contains(GameAction.Confirm))
            {
                owner._answer = owner._yes;
                return owner.BeginClosing(style);
            }

            if (pressed.Contains(GameAction.Cancel))
            {
                owner._answer = false;
                return owner.BeginClosing(style);
            }

            if (style.MoveActions.Any(pressed.Contains))
            {
                owner._yes = !owner._yes;
                _choiceMoved = true;
                owner.ShowMessage();
            }

            return this;
        }

        /// <summary>
        /// What the pointer asks of the question this update: an answer it moved onto marked, as the buttons move the
        /// choice; an answer it pressed given; going back answered no. Says what the message does after it, or none
        /// where it asked nothing.
        /// </summary>
        /// <param name="owner">The message.</param>
        /// <param name="pointer">The pointer on this update.</param>
        /// <param name="style">How the game's messages are shown.</param>
        private Engine.Actors.Components.State<MessageBoxMode>? AskedOfPointer(MessageBoxMode owner, Pointer pointer, MessageBoxStyle style)
        {
            if (pointer.Back)
            {
                owner._answer = false;
                return owner.BeginClosing(style);
            }

            // A pointer at rest asks nothing.
            if (!pointer.Moved && !pointer.Pressed)
                return null;
            ShownMessage shown = (owner._box ?? throw NotShown()).Shown ?? throw NotShown();
            (int? pointed, bool taken) = pointer.Asks(shown.AnswerAt(pointer) is { } yes ? (yes ? 0 : 1) : null);
            if (pointed is not { } answer)
                return null;
            if (taken)
            {
                owner._answer = owner._yes = answer == 0;
                // A tap flashes what it takes (#4838).
                if (pointer.Tapped && shown.AnswerArea(owner._answer) is { } area)
                    TapFlash.Over(shown, area);
                return owner.BeginClosing(style);
            }

            if (answer == 0 == owner._yes)
                return null;
            owner._yes = answer == 0;
            _choiceMoved = true;
            owner.ShowMessage();
            return this;
        }
    }

    /// <summary>Its window is closing, a step an update; once it has shown nothing, what follows begins.</summary>
    /// <param name="from">How far open it shows on the first update of its closing.</param>
    private sealed class Closing(int from) : Engine.Actors.Components.State<MessageBoxMode>
    {
        /// <summary>How far open it shows on the next update of its closing.</summary>
        private int _nextRadius = from;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner)
        {
            MessageBoxStyle style = owner._style ?? throw NotShown();
            owner._radius = _nextRadius;
            owner.ShowMessage();
            _nextRadius -= style.RadiusStep;
            if (_nextRadius >= 0)
                return this;
            if (owner._asks && owner._answer && owner.AfterYes is { } after)
            {
                owner.Follow(after);
                return after.WaitUpdates > 0 ? new BeforeFollowing(after.WaitUpdates) : owner.OpeningFromShut(after.BeforeOpeningUpdates);
            }

            return new AfterClosing(style.AfterClosing);
        }
    }

    /// <summary>A question answered yes has closed, and the message that follows it has yet to begin.</summary>
    /// <param name="updates">How many updates pass first.</param>
    private sealed class BeforeFollowing(int updates) : Engine.Actors.Components.State<MessageBoxMode>
    {
        private int _wait = updates;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner) => --_wait == 0
            ? owner.OpeningFromShut(owner.AfterYes?.BeforeOpeningUpdates ?? throw new InvalidOperationException("Nothing follows this question."))
            : this;
    }

    /// <summary>Its window has closed, and the mode beneath has yet to come back.</summary>
    /// <param name="pause">What each update before it comes back does.</param>
    private sealed class AfterClosing(IReadOnlyList<MessagePauseUpdate> pause) : Engine.Actors.Components.State<MessageBoxMode>
    {
        private readonly PauseRun _pause = new(pause);
        private int _wait = pause.Count;

        /// <inheritdoc/>
        public override Engine.Actors.Components.State<MessageBoxMode> Step(MessageBoxMode owner)
        {
            _pause.Play(owner);
            if (--_wait > 0)
                return this;
            owner._handsTo = owner.Finish(owner._input);
            return this;
        }
    }

    /// <summary>The actions a question looks at that <paramref name="input"/> holds.</summary>
    /// <param name="input">What the player wants on one update.</param>
    /// <param name="style">How the game's messages are shown, which names the actions that move the choice.</param>
    private static HashSet<GameAction> HeldOf(GameInput input, MessageBoxStyle style) =>
        [.. style.MoveActions.Append(GameAction.Confirm).Append(GameAction.Cancel).Where(input.IsHeld)];

    /// <summary>What a message does from a shut window, with a pause of nothing, an entry an update, before it begins to open.</summary>
    /// <param name="pause">What each update of the pause does; none to begin opening at once.</param>
    private Engine.Actors.Components.State<MessageBoxMode> OpeningFromShut(IReadOnlyList<MessagePauseUpdate> pause)
    {
        _radius = 0;
        return pause.Count > 0 ? new BeforeOpening(pause.Count, pause) : new Opening();
    }

    /// <summary>
    /// What a message does from a shut window, with so many updates of nothing before it begins to open, each giving
    /// the music a turn and the sounds one.
    /// </summary>
    /// <param name="updatesBefore">How many updates show nothing first; 0 to begin opening at once.</param>
    private Engine.Actors.Components.State<MessageBoxMode> OpeningFromShut(int updatesBefore)
    {
        _radius = 0;
        return updatesBefore > 0 ? new BeforeOpening(updatesBefore, []) : new Opening();
    }

    /// <summary>Begins closing the window; its first closing update is this one.</summary>
    /// <param name="style">How the game's messages are shown.</param>
    /// <returns>What the message does after that update.</returns>
    private Engine.Actors.Components.State<MessageBoxMode> BeginClosing(MessageBoxStyle style)
    {
        RestoreMusic();
        return new Closing(style.FullRadius).Step(this);
    }

    /// <summary>Says the message's fanfare has had its time: a flow that has not brought the music back by its own count does so.</summary>
    private void RestoreMusic()
    {
        if (Fanfare.Length > 0)
            Session.Sounds.EndFanfare();
    }

    /// <summary>
    /// Gives the answer to whoever asked, and control back to the mode beneath, which does within this update
    /// whatever of its own it had left undone and says what is in control next.
    /// </summary>
    /// <param name="input">What the player wants on this update, which the mode beneath takes back control on.</param>
    private GameMode Finish(GameInput input)
    {
        _answered?.Invoke(_answer);
        return _returnsTo.TakeBack(input);
    }
}
