using Engine.Content;
using Godot;

namespace Engine.Tests.Content;

/// <summary>
/// Checks of the sounds a library loads: Ogg Vorbis files, one that says where it loops going on from there over and
/// over; and a sound with others numbered beside it played as all of them together, each looping on its own (an old
/// game's channels), one with none beside it played as itself; and a player's track of a form the game gives or WAV
/// file beside a sound played in its place, looping where the sound loops and the track gives a loop.
/// </summary>
public sealed class LayeredSoundChecks
{
    /// <summary>
    /// A sound of the fixtures folder: 100 frames of a tone at 48 kHz, as the asset extractor encodes a sound (#4081),
    /// <c>tone.ogg</c> played once and <c>tone-loops-from-40.ogg</c> saying in its comments that it loops from frame 40.
    /// </summary>
    /// <param name="name">The sound's file, with its ending.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Fixture(string name) =>
        File.ReadAllBytes(ProjectSettings.GlobalizePath($"res://engine_tests/content/fixtures/{name}"));

    /// <summary>A sound with two files numbered beside it is the three played together, each of them looping.</summary>
    [Check]
    public void ASoundWithLayersBesideItIsThemAllTogether()
    {
        using var assets = new TempAssets()
            .WithBytes("sounds/hum.ogg", Fixture("tone-loops-from-40.ogg"))
            .WithBytes("sounds/hum.1.ogg", Fixture("tone-loops-from-40.ogg"))
            .WithBytes("sounds/hum.2.ogg", Fixture("tone-loops-from-40.ogg"));

        AudioStream sound = assets.Library.LoadSound("sounds/hum.ogg");

        Expect.True(sound is AudioStreamSynchronized);
        var together = (AudioStreamSynchronized)sound;
        Expect.Equal(3, together.StreamCount);
        for (int layer = 0; layer < 3; layer++)
            Expect.True(together.GetSyncStream(layer) is AudioStreamOggVorbis { Loop: true });
    }

    /// <summary>A sound given as a list of files, wherever they are, is those played together in the list's order, each looping or not as its own file says.</summary>
    [Check]
    public void ASoundGivenAsAListOfLayersIsThemAllTogether()
    {
        using var assets = new TempAssets()
            .WithBytes("sounds/hum.ogg", Fixture("tone-loops-from-40.ogg"))
            .WithBytes("sounds/hum.1.ogg", Fixture("tone-loops-from-40.ogg"))
            .WithBytes("sounds/caves/hum.0.ogg", Fixture("tone.ogg"))
            .With("sounds/caves/hum.layers.json", """{ "layers": ["sounds/caves/hum.0.ogg", "sounds/hum.1.ogg"] }""");

        AudioStream sound = assets.Library.LoadSound("sounds/caves/hum.ogg");

        Expect.True(sound is AudioStreamSynchronized);
        var together = (AudioStreamSynchronized)sound;
        Expect.Equal(2, together.StreamCount);
        Expect.True(together.GetSyncStream(0) is AudioStreamOggVorbis { Loop: false });
        Expect.True(together.GetSyncStream(1) is AudioStreamOggVorbis { Loop: true });
    }

    /// <summary>A list of one file is that file's sound itself, and not one of a single layer.</summary>
    [Check]
    public void ASoundListedAsOneLayerIsThatLayer()
    {
        using var assets = new TempAssets()
            .WithBytes("sounds/beep.ogg", Fixture("tone.ogg"))
            .With("sounds/caves/beep.layers.json", """{ "layers": ["sounds/beep.ogg"] }""");

        Expect.True(assets.Library.LoadSound("sounds/caves/beep.ogg") is AudioStreamOggVorbis);
    }

    /// <summary>A sound with a file and a list of layers both throws, as neither is known to be meant.</summary>
    [Check]
    public void ASoundThatIsBothAFileAndAListIsAnError()
    {
        using var assets = new TempAssets()
            .WithBytes("sounds/beep.ogg", Fixture("tone.ogg"))
            .With("sounds/beep.layers.json", """{ "layers": ["sounds/beep.ogg"] }""");

        Expect.Throws<ContentException>(() => assets.Library.LoadSound("sounds/beep.ogg"));
    }

    /// <summary>A sound with nothing numbered beside it is its own file's.</summary>
    [Check]
    public void ASoundWithNoLayersBesideItIsItself()
    {
        using var assets = new TempAssets().WithBytes("sounds/beep.ogg", Fixture("tone.ogg"));

        AudioStream sound = assets.Library.LoadSound("sounds/beep.ogg");

        Expect.True(sound is AudioStreamOggVorbis);
    }

    /// <summary>A file with no loop in its comments does not loop, and is its hundred frames long.</summary>
    [Check]
    public void ASoundThatSaysNothingOfALoopIsPlayedOnce()
    {
        using var assets = new TempAssets().WithBytes("sounds/beep.ogg", Fixture("tone.ogg"));

        var sound = (AudioStreamOggVorbis)assets.Library.LoadSound("sounds/beep.ogg");

        Expect.False(sound.Loop);
        Expect.Equal(100, (int)Math.Round(sound.GetLength() * 48000));
    }

    /// <summary>A file that says it loops from frame 40 loops, going back to that frame exactly.</summary>
    [Check]
    public void ASoundThatSaysWhereItLoopsGoesBackToThatFrame()
    {
        using var assets = new TempAssets().WithBytes("sounds/hum.ogg", Fixture("tone-loops-from-40.ogg"));

        var sound = (AudioStreamOggVorbis)assets.Library.LoadSound("sounds/hum.ogg");

        Expect.True(sound.Loop);
        // Godot's player goes back to the frame the offset's seconds make, rounded down.
        Expect.Equal(40L, (long)(sound.LoopOffset * 48000));
    }

    /// <summary>A file's headers tell its frames a second and the frame it loops from, or that it has none.</summary>
    [Check]
    public void TheHeadersGiveTheRateAndTheLoop()
    {
        OggVorbisHeaders looping = OggVorbisHeaders.Read(Fixture("tone-loops-from-40.ogg"));
        OggVorbisHeaders once = OggVorbisHeaders.Read(Fixture("tone.ogg"));

        Expect.Equal(48000, looping.SampleRate);
        Expect.Equal(40L, looping.LoopStart);
        Expect.Equal(null, once.LoopStart);
    }

    /// <summary>Music the game says loops does, from its first frame, though its file says nothing of it.</summary>
    [Check]
    public void MusicThatLoopsWithNoLoopInItsFileLoopsFromItsStart()
    {
        using var assets = new TempAssets().WithBytes("music/theme.ogg", Fixture("tone.ogg"));

        var sound = (AudioStreamOggVorbis)assets.Library.LoadMusic("music/theme.ogg", loops: true);

        Expect.True(sound.Loop);
        Expect.Equal(0.0, sound.LoopOffset);
    }

    /// <summary>Music the game says loops goes back to the frame its file gives, where it gives one.</summary>
    [Check]
    public void MusicThatLoopsGoesBackToTheFrameItsFileGives()
    {
        using var assets = new TempAssets().WithBytes("music/theme.ogg", Fixture("tone-loops-from-40.ogg"));

        var sound = (AudioStreamOggVorbis)assets.Library.LoadMusic("music/theme.ogg", loops: true);

        Expect.True(sound.Loop);
        Expect.Equal(40L, (long)(sound.LoopOffset * 48000));
    }

    /// <summary>Music the game says is played once does not loop, though its file gives a loop.</summary>
    [Check]
    public void MusicPlayedOnceIsPlayedOnceWhateverItsFileSays()
    {
        using var assets = new TempAssets().WithBytes("music/fanfare.ogg", Fixture("tone-loops-from-40.ogg"));

        var sound = (AudioStreamOggVorbis)assets.Library.LoadMusic("music/fanfare.ogg", loops: false);

        Expect.False(sound.Loop);
    }

    [Check]
    public void APlayersTrackOfAFormTheGameGivesIsFoundBesideTheMusicAndReadByThatForm()
    {
        using var assets = new TempAssets()
            .WithBytes("music/hum.ogg", [0])
            .WithBytes("music/hum.raw", [1, 2, 3])
            .WithBytes("music/theme.ogg", [0]);
        byte[] read = [];
        assets.Library.PlayersTrackForms = [new PlayersTrackForm(".raw", (_, bytes, _) => { read = bytes; return new AudioStreamWav(); })];

        Expect.True(assets.Library.HasPlayersTrack("music/hum.ogg"));
        Expect.False(assets.Library.HasPlayersTrack("music/theme.ogg"));
        assets.Library.LoadMusic("music/hum.ogg", loops: true);
        Expect.Equal(3, read.Length);
    }

    /// <summary>
    /// A WAV file of <paramref name="frames"/> silent 16-bit stereo frames at 44100 Hz, with a loop marker from
    /// <paramref name="loopStart"/> to its last frame where one is given.
    /// </summary>
    /// <param name="frames">How many frames, four bytes each.</param>
    /// <param name="loopStart">The frame the marker loops from; null for no marker.</param>
    internal static byte[] Wav(int frames, int? loopStart)
    {
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(44100);
        writer.Write(44100 * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        if (loopStart is { } start)
        {
            writer.Write("smpl"u8);
            writer.Write(36 + 24);
            for (int field = 0; field < 7; field++)
                writer.Write(0);
            writer.Write(1);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(start);
            writer.Write(frames - 1);
            writer.Write(0);
            writer.Write(0);
        }

        writer.Write("data"u8);
        writer.Write(frames * 4);
        writer.Write(new byte[frames * 4]);
        writer.Flush();
        byte[] bytes = file.ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        return bytes;
    }

    /// <summary>A WAV file beside music that loops is played in its place, in its own format, looping from the frame its marker gives.</summary>
    [Check]
    public void AWavFileWithALoopMarkerBesideMusicThatLoopsLoopsFromItsMarker()
    {
        using var assets = new TempAssets()
            .WithBytes("music/hum.ogg", Fixture("tone.ogg"))
            .WithBytes("music/hum.wav", Wav(frames: 300, loopStart: 120));

        var sound = (AudioStreamWav)assets.Library.LoadMusic("music/hum.ogg", loops: true);

        Expect.Equal(AudioStreamWav.LoopModeEnum.Forward, sound.LoopMode);
        Expect.Equal(120, sound.LoopBegin);
        Expect.Equal(AudioStreamWav.FormatEnum.Format16Bits, sound.Format);
        Expect.True(sound.Stereo);
        Expect.Equal(44100, sound.MixRate);
        Expect.Equal(1200, sound.Data.Length);
    }

    /// <summary>A WAV file with no marker beside music that loops does so from its first frame to its last.</summary>
    [Check]
    public void AWavFileWithNoLoopMarkerBesideMusicThatLoopsLoopsWhole()
    {
        using var assets = new TempAssets()
            .WithBytes("music/hum.ogg", Fixture("tone.ogg"))
            .WithBytes("music/hum.wav", Wav(frames: 300, loopStart: null));

        var sound = (AudioStreamWav)assets.Library.LoadMusic("music/hum.ogg", loops: true);

        Expect.Equal(AudioStreamWav.LoopModeEnum.Forward, sound.LoopMode);
        Expect.Equal(0, sound.LoopBegin);
        Expect.Equal(300, sound.LoopEnd);
    }

    /// <summary>A WAV file with a loop marker beside music played once does not loop.</summary>
    [Check]
    public void AWavFileForMusicPlayedOnceIsPlayedOnceWhateverItsMarkerSays()
    {
        using var assets = new TempAssets()
            .WithBytes("music/fanfare.ogg", Fixture("tone-loops-from-40.ogg"))
            .WithBytes("music/fanfare.wav", Wav(frames: 300, loopStart: 120));

        var sound = (AudioStreamWav)assets.Library.LoadMusic("music/fanfare.ogg", loops: false);

        Expect.Equal(AudioStreamWav.LoopModeEnum.Disabled, sound.LoopMode);
    }

    /// <summary>Music with a player's track of both kinds throws, as neither is known to be meant.</summary>
    [Check]
    public void MusicWithMoreThanOnePlayersTrackBesideItIsAnError()
    {
        using var assets = new TempAssets()
            .WithBytes("music/hum.ogg", Fixture("tone.ogg"))
            .WithBytes("music/hum.raw", [1, 2, 3])
            .WithBytes("music/hum.wav", Wav(frames: 300, loopStart: null));
        assets.Library.PlayersTrackForms = [new PlayersTrackForm(".raw", (_, _, _) => new AudioStreamWav())];

        Expect.Throws<ContentException>(() => assets.Library.LoadMusic("music/hum.ogg", loops: true));
    }

    /// <summary>A file named as an Ogg Vorbis sound that holds something else throws as it is loaded.</summary>
    [Check]
    public void AFileThatIsNoOggVorbisSoundIsAnError()
    {
        using var assets = new TempAssets().WithBytes("sounds/beep.ogg", "RIFF...."u8.ToArray());

        Expect.Throws<ContentException>(() => assets.Library.LoadSound("sounds/beep.ogg"));
    }
}
