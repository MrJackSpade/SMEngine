using Engine.Configuration;
using Engine.Actors;
using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Engine.Core;

public sealed partial class GameSession
{
    /// <summary>Asks for a message to be shown. The mode in control shows it.</summary>
    /// <param name="message">The message, by name.</param>
    /// <param name="fanfare">Music played while it shows, by name, after which the music there was comes back; empty for none.</param>
    /// <param name="holdUpdates">How many updates it stays up before it can be dismissed.</param>
    public void RequestMessage(string message, string fanfare = "", int holdUpdates = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(fanfare);
        ArgumentOutOfRangeException.ThrowIfNegative(holdUpdates);
        _messages.Enqueue((message, fanfare, holdUpdates));
    }

    /// <summary>
    /// Asks for <paramref name="message"/> to be shown as a notice: play goes on under it, and it goes on its own after
    /// a while, as its room is left, or as it is put away (<see cref="DismissNotice"/>). A notice still up gives way to
    /// it.
    /// </summary>
    /// <param name="message">The message, by name.</param>
    public void RequestNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        NoticeAsked = new NoticeRequest(message, Shows: true);
    }

    /// <summary>Asks for the notice of <paramref name="message"/> to be put away, if it is the one up.</summary>
    /// <param name="message">The message, by the name it was asked for by.</param>
    public void DismissNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        NoticeAsked = new NoticeRequest(message, Shows: false);
    }

    /// <summary>What has been asked of the notice and not yet taken, or null when nothing has.</summary>
    public NoticeRequest? NoticeAsked { get; private set; }

    /// <summary>Takes what has been asked of the notice (<see cref="NoticeAsked"/>).</summary>
    public NoticeRequest? TakeNotice()
    {
        NoticeRequest? asked = NoticeAsked;
        NoticeAsked = null;
        return asked;
    }

    /// <summary>Whether a message or a question has been asked for and not yet shown.</summary>
    public bool HasMessageWaiting => _messages.Count > 0 || _question is not null;

    /// <summary>Who asked for the pause that waits to be taken; null when none was asked for.</summary>
    private PauseAsker? _pauseAskedBy;

    /// <summary>What whoever asked for the pause left to be done as it ends; null for nothing.</summary>
    private Action? _whenPauseOver;

    /// <summary>
    /// Asks for the game to be paused, on its pause screen, as soon as no message is waiting to be shown, and says
    /// who asks (<paramref name="by"/>), which the game's pause is told. <paramref name="whenOver"/> is done as that
    /// pause ends, before play shows again: a station that holds the player through the pause it asks for lets them
    /// go so.
    /// </summary>
    /// <param name="by">Who asks; a later asking takes an earlier one's place.</param>
    /// <param name="whenOver">What is done as the pause ends; null for nothing.</param>
    public void RequestPause(PauseAsker by, Action? whenOver = null)
    {
        _pauseAskedBy = by;
        _whenPauseOver = whenOver;
    }

    /// <summary>
    /// Says a pause has ended, before play shows again: what whoever asked for it left to be done then is done. The
    /// mode that was the pause says so, whoever asked for it.
    /// </summary>
    public void EndPause()
    {
        Action? whenOver = _whenPauseOver;
        _whenPauseOver = null;
        whenOver?.Invoke();
    }

    /// <summary>Whether a pause has been asked for and waits to be taken: it opens before play goes on.</summary>
    public bool PauseIsAsked => _pauseAskedBy is not null;

    /// <summary>Who asked for a pause, or null when none was asked for; asking takes the request.</summary>
    public PauseAsker? TakePauseRequest()
    {
        PauseAsker? by = _pauseAskedBy;
        _pauseAskedBy = null;
        return by;
    }

    /// <summary>
    /// Asks for a message that is answered yes or no to be shown. The mode in control shows it and gives the answer to
    /// <paramref name="answered"/>, after what <paramref name="afterYes"/> says follows a yes, if anything does.
    /// </summary>
    /// <param name="message">The message, by name; one asked while another still waits is an error.</param>
    /// <param name="answered">Given true for yes and false for no.</param>
    /// <param name="afterYes">The message that follows a yes, and its sound; null for none.</param>
    public void RequestQuestion(string message, Action<bool> answered, MessageAfterYes? afterYes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(answered);
        if (_question is not null)
            throw new InvalidOperationException($"The question \"{message}\" was asked while \"{_question.Value.Message}\" was still waiting to be shown.");
        _question = (message, answered, afterYes);
    }

    /// <summary>The conversation asked for and not yet begun, by its data file; null for none.</summary>
    private string? _conversation;

    /// <summary>
    /// Asks for a conversation to be had (<see cref="ConversationMode"/>). Play gives it control once the update that
    /// asked has been played and no message is waiting.
    /// </summary>
    /// <param name="file">The conversation's data file, by its path in the assets tree; one asked while another still waits is an error.</param>
    public void RequestConversation(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        if (_conversation is not null)
            throw new InvalidOperationException($"The conversation \"{file}\" was asked for while \"{_conversation}\" was still waiting to begin.");
        _conversation = file;
    }

    /// <summary>The conversations had to their end since the session began, each by the save slot it was had in and its data file. A game begun again keeps them.</summary>
    private readonly HashSet<(int Slot, string File)> _conversationsHad = [];

    /// <summary>Whether the conversation in <paramref name="file"/> has been had to its end in the slot being played, since the session began.</summary>
    /// <param name="file">The conversation's data file, by its path in the assets tree.</param>
    public bool HasHad(string file) => _conversationsHad.Contains((Slot, file));

    /// <summary>Remembers, until the session ends, that the conversation in <paramref name="file"/> has been had to its end.</summary>
    /// <param name="file">The conversation's data file, by its path in the assets tree.</param>
    internal void RememberHad(string file) => _conversationsHad.Add((Slot, file));

    /// <summary>Takes the conversation waiting to begin, or null when none is.</summary>
    public string? TakeConversation()
    {
        string? file = _conversation;
        _conversation = null;
        return file;
    }

    /// <summary>Asks for the game to be saved, to resume in <paramref name="room"/> at <paramref name="entryPoint"/>.</summary>
    /// <param name="room">The room's file, by its path in the assets tree; empty for the room being played.</param>
    /// <param name="entryPoint">The name of the entry point there.</param>
    public void RequestSave(string room, string entryPoint) => SaveRequested = (room, entryPoint);
}
