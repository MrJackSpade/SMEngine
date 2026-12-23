namespace Engine.World.Objects;

/// <summary>
/// How an item's collection is heard and how long its message holds: the sound asked for as it is collected, on its
/// channel (none when empty); the music played while its message shows (none when empty); and how many updates the
/// message stays up before it can be dismissed. The game says which (<see cref="Engine.Core.GameDefinition.AnnouncesItem"/>).
/// </summary>
/// <param name="Sound">The sound asked for as it is collected, by name; empty for none.</param>
/// <param name="SoundChannel">Whose sounds that one is asked for among, as "objects" for the room's objects'.</param>
/// <param name="Fanfare">The music played while its message shows, by name; empty for none.</param>
/// <param name="MessageHoldUpdates">How many updates the message stays up before it can be dismissed.</param>
public readonly record struct ItemAnnouncement(string Sound, string SoundChannel, string Fanfare, int MessageHoldUpdates)
{
    /// <summary>The item type's own: its sound, its fanfare and its message's hold.</summary>
    /// <param name="type">What was collected, as it lay: for one held in a shell, its type as a shell holds it.</param>
    public static ItemAnnouncement Of(ItemType type) => new(type.Sound, "objects", type.Fanfare, type.MessageHoldUpdates);

    /// <summary>
    /// Announces an item: its sound asked for, heard from <paramref name="from"/> (none for no one place), and
    /// <paramref name="message"/> (none when empty) asked to be shown with its fanfare and hold.
    /// </summary>
    public void Announce(Core.GameSession session, string message, Core.ISoundSource? from = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(message);
        if (Sound.Length > 0)
            session.Sounds.Request(Sound, channel: SoundChannel, from: from);
        if (message.Length > 0)
            session.RequestMessage(message, Fanfare, MessageHoldUpdates);
    }
}
