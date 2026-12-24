using Engine.Audio;
using Engine.Core;
using Engine.Shared;
using Engine.Tests.Content;
using Engine.Tests.Core;
using Godot;

namespace Engine.Tests.Audio;

/// <summary>Checks of where the director has each channel heard from: toward what made its sound, across the display.</summary>
public sealed class AudioDirectorChecks
{
    /// <summary>
    /// A channel is panned by where its sound's maker is across the display, all the way at an edge and no further past it, and
    /// follows the maker as it moves; a sound with no maker is heard in the middle.
    /// </summary>
    [Check]
    public void AChannelIsHeardFromWhereItsSoundsMakerStandsAcrossTheDisplay()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        var output = new HeardPans();
        var director = new AudioDirector(game.Session, output);
        PixelRect shown = game.Session.Shown.RectOf(game.Session.Camera);
        var maker = new Maker { Position = PixelPosition.FromWhole(shown.Right, shown.Top) };

        game.Session.Sounds.Request("beep", channel: "enemies", from: maker);
        game.Session.Sounds.Request("beep", channel: "room");
        director.Step();
        Expect.Equal(1f, output.Pans["enemies"]);
        Expect.Equal(0f, output.Pans["room"]);

        // It is followed as it moves, a quarter of the way across being halfway to the left.
        maker.Position = PixelPosition.FromWhole(shown.Left + shown.Width / 4, shown.Top);
        director.Step();
        Expect.Equal(-0.5f, output.Pans["enemies"]);

        // Far past the edge it is all the way to that side, no further.
        maker.Position = PixelPosition.FromWhole(shown.Left - shown.Width * 3, shown.Top);
        director.Step();
        Expect.Equal(-1f, output.Pans["enemies"]);

        // A sound of no one place on the channel takes its place, heard as it is.
        game.Session.Sounds.Request("beep", channel: "enemies");
        director.Step();
        Expect.Equal(0f, output.Pans["enemies"]);
    }

    /// <summary>A hundred sounds made on one channel and then stopped, with one on another, leave two to be taken: the other's sound, and that channel's stop.</summary>
    [Check]
    public void SoundsMadeWithNothingToTakeThemKeepOnlyTheLastForEachChannel()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        AudioStream beep = game.Session.Content.LoadSound("sounds/beep.ogg");
        for (int i = 0; i < 100; i++)
            game.Session.Sounds.PlayMade("buzz", beep);
        game.Session.Sounds.PlayMade("cry", beep, gain: 2);
        game.Session.Sounds.StopMade("buzz");

        var made = game.Session.Sounds.TakeMade();
        Expect.Equal(2, made.Count);
        Expect.Equal(("cry", 2f), (made[0].Channel, made[0].Gain));
        Expect.Equal("buzz", made[1].Channel);
        Expect.True(made[1].Sound is null);
    }

    /// <summary>A channel's gain changed after its sound is made reaches the output; one changed before a sound is made on it does not, and none is left to be taken.</summary>
    [Check]
    public void AMadeChannelsGainChangeIsHeardAndASoundPlayedAfterItKeepsItsOwn()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        AudioStream beep = game.Session.Content.LoadSound("sounds/beep.ogg");
        var output = new HeardPans();
        var director = new AudioDirector(game.Session, output);
        game.Session.Sounds.PlayMade("theme", beep, gain: 2);
        game.Session.Sounds.ChangeMadeGain("theme", 0.5f);
        game.Session.Sounds.ChangeMadeGain("cry", 3);
        game.Session.Sounds.PlayMade("cry", beep, gain: 4);
        director.Step();
        Expect.Equal(0.5f, output.Gains["theme"]);
        Expect.False(output.Gains.ContainsKey("cry"));
        Expect.Equal(0, game.Session.Sounds.TakeMadeGains().Count);
    }

    /// <summary>A sound the game made is heard at the pitch it was asked at, and one read from a file at its own.</summary>
    [Check]
    public void AMadeSoundIsHeardAtThePitchItWasAskedAtAndAFileSoundAtItsOwn()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        AudioStream beep = game.Session.Content.LoadSound("sounds/beep.ogg");
        var output = new HeardPans();
        var director = new AudioDirector(game.Session, output);
        game.Session.Sounds.PlayMade("chime", beep, pitch: 1.5f);
        game.Session.Sounds.Request("beep", channel: "enemies");
        director.Step();
        Expect.Equal(1.5f, output.Pitches["chime"]);
        Expect.Equal(1f, output.Pitches["enemies"]);
    }

    /// <summary>A piece played over the music turns it down, and it comes back as the piece ends.</summary>
    [Check]
    public void APiecePlayedOverTheMusicTurnsItDownUntilThePieceEnds()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 96000, loopStart: 0));
        var output = new HeardPans();
        var director = new AudioDirector(game.Session, output);
        game.Session.Sounds.PlayOverMusic("over", game.Session.Content.LoadMusic("music/piece.ogg", loops: false));
        int updates = (int)Math.Ceiling(game.Session.Content.LoadMusic("music/piece.ogg", loops: false).GetLength() * 60);
        var gains = new List<float>();
        for (int update = 0; update < updates + 5; update++)
        {
            director.Step();
            gains.Add(output.MusicGain);
            game.Step(1);
        }

        Expect.Equal(1f, gains[0]);
        Expect.Equal(0.2f, gains.Min());
        Expect.True(gains[updates - 5] is > 0.5f and < 1, $"it comes back as the piece ends: {gains[updates - 5]}");
        Expect.Equal(1f, gains[^1]);
    }

    /// <summary>A piece played in place of another over the music leaves it as quiet as it was.</summary>
    [Check]
    public void APieceInPlaceOfAnotherLeavesTheMusicQuiet()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 96000, loopStart: 0));
        void Play() => game.Session.Sounds.PlayOverMusic("over", game.Session.Content.LoadMusic("music/piece.ogg", loops: false));
        Play();
        game.Step(30);
        Play();
        Expect.Equal(0.2f, game.Session.Sounds.MusicGain);
        game.Step(1);
        Expect.Equal(0.2f, game.Session.Sounds.MusicGain);
    }

    /// <summary>The music never leaps, though a piece too short for it to come back under is played in place of a long one.</summary>
    [Check]
    public void AShortPieceInPlaceOfALongOneBringsTheMusicBackBySteps()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/long.wav", LayeredSoundChecks.Wav(frames: 96000, loopStart: 0));
        game.Assets.WithBytes("music/short.wav", LayeredSoundChecks.Wav(frames: 9600, loopStart: 0));
        void Play(string piece) => game.Session.Sounds.PlayOverMusic("over", game.Session.Content.LoadMusic($"music/{piece}.ogg", loops: false));
        Play("long");
        game.Step(30);
        Play("short");
        float before = game.Session.Sounds.MusicGain;
        Expect.Equal(0.2f, before);
        for (int update = 0; update < 70; update++)
        {
            game.Step(1);
            float gain = game.Session.Sounds.MusicGain;
            Expect.True(gain >= before && gain - before < 0.02f, $"update {update}: from {before} to {gain}");
            before = gain;
        }

        Expect.Equal(1f, before);
    }

    /// <summary>A piece of half a second has the music down as far as a longer one, and it is back a while after.</summary>
    [Check]
    public void AShortPieceTurnsTheMusicDownAsFar()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 24000, loopStart: 0));
        AudioStream piece = game.Session.Content.LoadMusic("music/piece.ogg", loops: false);
        Expect.True(piece.GetLength() is > 0.4 and < 0.8, $"it is short: {piece.GetLength()}");
        game.Session.Sounds.PlayOverMusic("over", piece);
        float least = 1;
        for (int update = 0; update < 100; update++)
        {
            game.Step(1);
            least = Math.Min(least, game.Session.Sounds.MusicGain);
        }

        Expect.Equal(0.2f, least);
        Expect.Equal(1f, game.Session.Sounds.MusicGain);
    }

    /// <summary>One piece is heard over the music at a time, and only it is stopped by its own maker, not the one before it, the music then coming back little by little.</summary>
    [Check]
    public void APiecePlayedOverTheMusicGivesWayToAnotherAndIsStoppedAsItself()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 96000, loopStart: 0));
        SoundRequests sounds = game.Session.Sounds;
        AudioStream Play(string channel)
        {
            AudioStream piece = game.Session.Content.LoadMusic("music/piece.ogg", loops: false);
            sounds.PlayOverMusic(channel, piece, 0.5f);
            return piece;
        }

        AudioStream first = Play("first");
        game.Step(1);
        Expect.Equal(0.5f, sounds.TakeMade().Single(made => made.Channel == "first").Gain);
        AudioStream second = Play("second");
        Expect.True(sounds.TakeMade().Single(made => made.Channel == "first").Sound is null, "the first stops as the second is heard");
        for (int update = 0; update < 30; update++)
            game.Step(1);

        sounds.StopOverMusic(first);
        game.Step(1);
        Expect.Equal(0, sounds.TakeMade().Count(made => made.Sound is null));
        Expect.Equal(0.2f, sounds.MusicGain);

        sounds.StopOverMusic(second);
        Expect.True(sounds.TakeMade().Single(made => made.Channel == "second").Sound is null, "it stops as it is asked to");
        game.Step(1);
        Expect.True(sounds.MusicGain is > 0.2f and < 0.3f, $"the music comes back little by little: {sounds.MusicGain}");

        sounds.RequestMusic("fanfare");
        game.Step(5);
        Expect.Equal(1f, sounds.MusicGain);

        AudioStream before = Play("second");
        Play("second");
        sounds.TakeMade();
        sounds.StopOverMusic(before);
        Expect.Equal(0, sounds.TakeMade().Count);
    }

    /// <summary>A piece whose updates are over, which a session run ahead of the sound still hears, is stopped by its maker and by music that changes.</summary>
    [Check]
    public void APiecePlayedOverTheMusicIsStoppedThoughItsUpdatesAreOver()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 24000, loopStart: 0));
        SoundRequests sounds = game.Session.Sounds;
        AudioStream Over()
        {
            AudioStream piece = game.Session.Content.LoadMusic("music/piece.ogg", loops: false);
            sounds.PlayOverMusic("over", piece);
            game.Step(100);
            sounds.TakeMade();
            Expect.Equal(1f, sounds.MusicGain);
            return piece;
        }

        sounds.StopOverMusic(Over());
        Expect.True(sounds.TakeMade().Single().Sound is null, "its maker stops it");
        Over();
        sounds.RequestMusic("fanfare");
        game.Step(5);
        Expect.True(sounds.TakeMade().Single().Sound is null, "music that changes stops it");
    }

    /// <summary>A gain that is below nothing or no number is refused as it is asked for, not handed to the players.</summary>
    [Check]
    public void AGainThatIsNoneIsRefused()
    {
        using var game = new StandInGame();
        using var beep = new AudioStreamWav();
        foreach (float gain in (float[])[-0.5f, float.NaN, float.PositiveInfinity])
            Expect.Throws<ArgumentOutOfRangeException>(() => game.Session.Sounds.PlayMade("cry", beep, gain: gain));
    }

    /// <summary>As the music changes, a piece played over it stops, and the new music is as loud as it is.</summary>
    [Check]
    public void MusicThatChangesEndsAPiecePlayedOverIt()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 96000, loopStart: 0));
        game.Session.Sounds.PlayOverMusic("over", game.Session.Content.LoadMusic("music/piece.ogg", loops: false));
        for (int update = 0; update < 30; update++)
            game.Step(1);
        Expect.Equal(0.2f, game.Session.Sounds.MusicGain);
        game.Session.Sounds.TakeMade();

        game.Session.Sounds.RequestMusic("fanfare");
        for (int update = 0; update < 5; update++)
            game.Step(1);
        Expect.Equal(1f, game.Session.Sounds.MusicGain);
        var made = game.Session.Sounds.TakeMade();
        Expect.Equal(("over", true), (made[0].Channel, made[0].Sound is null));
    }

    /// <summary>With the game's stereo off a maker at the display's edge is heard in the middle, and from the edge as soon as it is on.</summary>
    [Check]
    public void WithoutStereoEveryChannelIsHeardAsItIs()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        var output = new HeardPans();
        var director = new AudioDirector(game.Session, output);
        PixelRect shown = game.Session.Shown.RectOf(game.Session.Camera);
        var maker = new Maker { Position = PixelPosition.FromWhole(shown.Right, shown.Top) };
        var definition = (StandInDefinition)game.Session.Definition;

        definition.Stereo = false;
        game.Session.Sounds.Request("beep", channel: "enemies", from: maker);
        director.Step();
        Expect.Equal(0f, output.Pans["enemies"]);

        definition.Stereo = true;
        director.Step();
        Expect.Equal(1f, output.Pans["enemies"]);
    }

    /// <summary>Played through Godot itself, a channel has a bus of its own that sends to the main one and is panned, and that is gone once the director is.</summary>
    [Check]
    public void EachChannelOfThePlayersIsPannedOnABusOfItsOwnRemovedWithTheDirector()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("sounds/beep.ogg", LayeredSoundChecks.Fixture("tone.ogg"));
        var director = new AudioDirector(game.Session);
        TestRunner.Stage.AddChild(director);
        PixelRect shown = game.Session.Shown.RectOf(game.Session.Camera);
        var maker = new Maker { Position = PixelPosition.FromWhole(shown.Right, shown.Top) };

        game.Session.Sounds.Request("beep", channel: "enemies", from: maker);
        director.Step();
        string bus = director.GetNode<AudioStreamPlayer>("Channel0").Bus;
        int index = AudioServer.GetBusIndex(bus);
        Expect.True(index > 0);
        Expect.Equal(AudioServer.GetBusName(0), AudioServer.GetBusSend(index).ToString());
        Expect.Equal(1f, ((AudioEffectPanner)AudioServer.GetBusEffect(index, 0)).Pan);

        director.GetParent().RemoveChild(director);
        director.Free();
        Expect.Equal(-1, AudioServer.GetBusIndex(bus));
    }

    /// <summary>Music that begins as an update closes, as under a message, stops the piece over the old music at once and is heard whole.</summary>
    [Check]
    public void MusicThatBeginsAsAnUpdateClosesIsNotTurnedDown()
    {
        using var game = new StandInGame();
        game.Assets.WithBytes("music/piece.wav", LayeredSoundChecks.Wav(frames: 96000, loopStart: 0));
        SoundRequests sounds = game.Session.Sounds;
        sounds.PlayOverMusic("over", game.Session.Content.LoadMusic("music/piece.ogg", loops: false));
        game.Step(30);
        sounds.TakeMade();
        Expect.Equal(0.2f, sounds.MusicGain);
        sounds.RequestMusic("boss", 1);
        sounds.CloseUpdate(new ClosingSoundWork(MusicTurn: true, SoundTurns: 1));
        Expect.Equal("boss", sounds.Music);
        Expect.Equal(1f, sounds.MusicGain);
        Expect.True(sounds.TakeMade().Single().Sound is null, "the piece is stopped");
    }

    /// <summary>Godot's own player of the music is as loud as the player's volume and the piece over it have it, whichever of them changes.</summary>
    [Check]
    public void TheMusicsPlayerIsAsLoudAsItsVolumeAndThePieceOverItHaveIt()
    {
        var parent = new Node();
        TestRunner.Stage.AddChild(parent);
        using (var players = new SoundPlayers(parent))
        {
            void Loud(float expected, string player = "Music")
            {
                float loud = parent.GetNode<AudioStreamPlayer>(player).VolumeLinear;
                Expect.True(Math.Abs(loud - expected) < 0.001f, $"{player} is {expected} loud: {loud}");
            }

            players.SetMusicGain(0.5f);
            players.PlayMusic(null, null);
            Loud(0.5f);
            players.SetVolumes(0.8f, 1);
            Loud(0.4f);
            players.SetMusicGain(0.2f);
            Loud(0.16f);
            players.SetMusicGain(1);
            Loud(0.8f);
            Loud(1, "MusicSoundEffects");
        }

        TestRunner.Stage.RemoveChild(parent);
        parent.Free();
    }

    /// <summary>Something a sound is made by, standing wherever the check puts it.</summary>
    private sealed class Maker : ISoundSource
    {
        /// <inheritdoc/>
        public PixelPosition Position { get; set; }
    }

    /// <summary>An output that plays nothing and keeps the pan each channel was last given.</summary>
    private sealed class HeardPans : ISoundOutput
    {
        /// <summary>Each channel's pan, as last given.</summary>
        public Dictionary<string, float> Pans { get; } = [];

        /// <inheritdoc/>
        public void Play(string channel, AudioStream sound, bool music = false, float gain = 1, double from = 0, float pitch = 1) =>
            Pitches[channel] = pitch;

        /// <summary>Each channel's pitch, as last played.</summary>
        public Dictionary<string, float> Pitches { get; } = [];

        /// <inheritdoc/>
        public void SetGain(string channel, float gain) => Gains[channel] = gain;

        /// <summary>Each channel's gain, as last changed.</summary>
        public Dictionary<string, float> Gains { get; } = [];

        /// <inheritdoc/>
        public void SetPan(string channel, float pan) => Pans[channel] = pan;

        /// <inheritdoc/>
        public void StopChannel(string channel)
        {
        }

        /// <inheritdoc/>
        public void PlayMusic(AudioStream? music, AudioStream? soundEffects)
        {
        }

        /// <inheritdoc/>
        public void SetVolumes(float music, float sounds)
        {
        }

        /// <inheritdoc/>
        public void SetMusicGain(float gain) => MusicGain = gain;

        /// <summary>How loud play's own music is, as last set.</summary>
        public float MusicGain { get; private set; } = 1;
    }
}
