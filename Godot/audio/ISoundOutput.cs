using Godot;

namespace Engine.Audio;

/// <summary>
/// Where the <see cref="AudioDirector"/> plays what gameplay asked to hear: each channel one sound at a time, and the
/// music. The game plays them through Godot's players to the sound card (<see cref="SoundPlayers"/>); a recording mixes
/// them itself, an update's worth at a time (<see cref="MixedSoundOutput"/>).
/// </summary>
public interface ISoundOutput
{
    /// <summary>
    /// Plays <paramref name="sound"/> on <paramref name="channel"/> from its start, in place of what the channel was
    /// playing, at the sounds' volume, or the music's if it is <paramref name="music"/>, times <paramref name="gain"/>,
    /// from <paramref name="from"/> seconds into it, at <paramref name="pitch"/> times its own speed and pitch.
    /// </summary>
    /// <param name="channel">The channel's name, made the first time it is used.</param>
    /// <param name="sound">What is heard, as Godot plays it: one read from a file or one the game made itself.</param>
    /// <param name="music">Whether it is music, and goes by the music's volume.</param>
    /// <param name="gain">How many times as loud as it is it plays, beside the volume.</param>
    /// <param name="from">How far into it it begins, in seconds.</param>
    /// <param name="pitch">How many times its own speed and pitch it plays at; 1 for as it is.</param>
    void Play(string channel, AudioStream sound, bool music = false, float gain = 1, double from = 0, float pitch = 1);

    /// <summary>Has what <paramref name="channel"/> plays go on <paramref name="gain"/> times as loud as it is from now on, where it was played (<see cref="Play"/>) with another.</summary>
    /// <param name="channel">The channel's name.</param>
    /// <param name="gain">How many times as loud, beside the volume; 1 for as it is.</param>
    void SetGain(string channel, float gain);

    /// <summary>
    /// Places what <paramref name="channel"/> plays from now on between the left, at -1, and the right, at 1: at 0 it
    /// is heard as it is, and toward either side the other side's half is moved over to it, as Godot's
    /// <see cref="AudioEffectPanner"/> pans (<see cref="StereoPan"/>).
    /// </summary>
    /// <param name="channel">The channel's name, whose later sounds are placed so too.</param>
    /// <param name="pan">From -1, all the way left, to 1, all the way right.</param>
    void SetPan(string channel, float pan);

    /// <summary>Stops what <paramref name="channel"/> is playing, if anything. The other channels and the music go on.</summary>
    /// <param name="channel">The channel's name; one never used changes nothing.</param>
    void StopChannel(string channel);

    /// <summary>
    /// Plays <paramref name="music"/> from its start in place of the music playing, or plays none for null, and with it
    /// <paramref name="soundEffects"/>, the sound effects heard in it, or none for null: the music at the music's volume
    /// and its sound effects at the sounds'. Stopping a channel leaves both.
    /// </summary>
    /// <param name="music">The music; null for none.</param>
    /// <param name="soundEffects">The sound effects heard in it, begun with it; null for none.</param>
    void PlayMusic(AudioStream? music, AudioStream? soundEffects);

    /// <summary>How loud the music and the channels' sounds play from now on, each a share of full, from none to one.</summary>
    /// <param name="music">The music's share of full, and that of a channel playing music.</param>
    /// <param name="sounds">The sounds' share of full, and that of the sound effects in the music.</param>
    void SetVolumes(float music, float sounds);

    /// <summary>How loud play's own music (<see cref="PlayMusic"/>) is from now on, a share of the music's volume. Music on a channel is as loud as it was.</summary>
    void SetMusicGain(float gain);
}
