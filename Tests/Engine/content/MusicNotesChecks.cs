using Engine.Content;
using Godot;

namespace Engine.Tests.Content;

/// <summary>Music written as its notes, and played on instruments the game has as WAV files.</summary>
public sealed class MusicNotesChecks
{
    /// <summary>How many frames one wave of the instrument of these checks is, whose own rate sounds it as A4.</summary>
    private const int Wave = 32;

    /// <summary>A piece of one instrument, the wave, held or not, and the notes and settings given.</summary>
    private static TempAssets Piece(string notes, string settings = "\"length\": 1", string instrument = "\"attack\": 0, \"release\": 0.01", bool held = true) => new TempAssets()
        .WithBytes("instruments/wave.wav", Instrument(held))
        .With("music/tune.notes.json", $$"""{ {{settings}}, "voices": { "wave": { "instrument": "wave", {{instrument}} } }, "notes": [{{notes}}] }""");

    /// <summary>A WAV file of ten sine waves, as many frames a second as sound them at 440 Hz, looping from a frame of it, its second wave's first, where it is held.</summary>
    private static byte[] Instrument(bool held, int from = Wave, int loop = 0)
    {
        const int frames = Wave * 10;
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write("RIFF"u8);
        writer.Write(4 + 24 + (held ? 68 : 0) + 8 + frames * 2);
        writer.Write("WAVEfmt "u8);
        foreach (int word in (int[])[16, 1 | 1 << 16, 440 * Wave, 440 * Wave * 2, 2 | 16 << 16])
            writer.Write(word);
        if (held)
        {
            writer.Write("smpl"u8);
            foreach (int word in (int[])[60, 0, 0, 0, 69, 0, 0, 0, 1, 0, 0, loop, from, frames - 1, 0, 0])
                writer.Write(word);
        }

        writer.Write("data"u8);
        writer.Write(frames * 2);
        for (int frame = 0; frame < frames; frame++)
            writer.Write((short)(16000 * Math.Sin(2 * Math.PI * frame / Wave)));
        writer.Flush();
        return file.ToArray();
    }

    /// <summary>What is heard of the piece, on one side.</summary>
    private static short[] Heard(TempAssets assets, int side = 0)
    {
        byte[] data = ((AudioStreamWav)assets.Library.LoadMusic("music/tune.ogg", loops: false)).Data;
        return [.. Enumerable.Range(0, data.Length / 4).Select(frame => BitConverter.ToInt16(data, frame * 4 + side * 2))];
    }

    /// <summary>How many waves a second are heard from one second to another.</summary>
    private static double Hertz(short[] heard, double from, double to)
    {
        int waves = 0;
        for (int frame = (int)(from * 32000) + 1; frame < (int)(to * 32000); frame++)
            waves += heard[frame - 1] < 0 && heard[frame] >= 0 ? 1 : 0;
        return waves / (to - from);
    }

    /// <summary>The loudest that is heard from one second to another.</summary>
    private static int Loudest(short[] heard, double from, double to) => heard[(int)(from * 32000)..(int)(to * 32000)].Max(value => Math.Abs((int)value));

    /// <summary>A piece written for each set of graphics is played from the set's own notes, though every set is read through what one library keeps.</summary>
    [Check]
    public void EachSetOfGraphicsHasItsOwnNotesPlayed()
    {
        const string Notes = """{ "length": LONG, "voices": { "a": { "instrument": "wave" } }, "notes": [ { "voice": "a", "pitch": "A4", "at": 0, "lasts": 0.1 } ] }""";
        using TempAssets assets = new TempAssets().WithBytes("instruments/wave.wav", Instrument(held: true))
            .With("music/cave/tune.notes.json", Notes.Replace("LONG", "0.2")).With("music/sea/tune.notes.json", Notes.Replace("LONG", "0.4"));
        int Frames(string graphics) => ((AudioStreamWav)assets.Library.DrawnWith(graphics).LoadMusic("music/{graphics}/tune.ogg", loops: false)).Data.Length / 4;
        Expect.Equal((6400, 12800), (Frames("cave"), Frames("sea")));
    }

    /// <summary>Checks that the piece cannot be played, and is told of with <paramref name="told"/>.</summary>
    private static void Told(TempAssets assets, string told)
    {
        string message = "nothing";
        try
        {
            assets.Library.LoadMusic("music/tune.ogg", loops: false);
        }
        catch (ContentException error)
        {
            message = error.Message;
        }

        Expect.True(message.Contains(told, StringComparison.Ordinal), $"it tells \"{told}\", not \"{message}\"");
    }

    /// <summary>Each note is heard at its pitch, when it is, for as long as it lasts, held by its instrument's loop far past the sample's end.</summary>
    [Check]
    public void NotesAreHeardAtTheirPitchesAndTimes()
    {
        using TempAssets assets = Piece("""{ "voice": "wave", "pitch": "A4", "at": 0.1, "lasts": 0.3 }, { "voice": "wave", "pitch": "F#5", "at": 0.6, "lasts": 0.3 }""");
        short[] heard = Heard(assets);
        Expect.Equal(32000, heard.Length);
        Expect.Equal(0, Loudest(heard, 0, 0.1));
        Expect.True(Hertz(heard, 0.1, 0.4) is > 435 and < 445, $"A4 is heard as {Hertz(heard, 0.1, 0.4)}");
        Expect.True(Loudest(heard, 0.45, 0.6) < 20, "it is let go");
        Expect.True(Hertz(heard, 0.6, 0.9) is > 734 and < 746, $"F#5 is heard as {Hertz(heard, 0.6, 0.9)}");
        Expect.True(Loudest(heard, 0, 1) is > 16370 and < 16395, "the loudest of it is half of what there is");
    }

    /// <summary>A sample with no loop is heard once, however long its note.</summary>
    [Check]
    public void AnInstrumentWithNoLoopIsPlayedOnce()
    {
        using TempAssets once = Piece("""{ "voice": "wave", "pitch": "A4", "at": 0, "lasts": 0.5 }""", held: false);
        Expect.True(Loudest(Heard(once), 0, 0.02) > 10000, "it is heard");
        Expect.Equal(0, Loudest(Heard(once), 0.03, 1));
    }

    /// <summary>A note at the left is heard there alone, and its echo on the right, later.</summary>
    [Check]
    public void ANoteIsHeardWhereItIsAndItsEchoAcrossFromIt()
    {
        using TempAssets assets = Piece("""{ "voice": "wave", "pitch": "A4", "at": 0, "lasts": 0.05, "pan": -1 }""", "\"length\": 1, \"echo\": { \"after\": 0.3, \"gain\": 0.5 }");
        short[] left = Heard(assets), right = Heard(assets, side: 1);
        Expect.True(Loudest(left, 0, 0.05) > 16000, "it is heard at the left");
        Expect.Equal(0, Loudest(right, 0, 0.29));
        Expect.True(Loudest(right, 0.3, 0.35) is > 6000 and < 8300, $"its echo is half as loud, and duller: {Loudest(right, 0.3, 0.35)}");
        Expect.Equal(0, Loudest(left, 0.5, 1));
    }

    /// <summary>A note held by a loop of a single wave is in tune: the loop is all its frames, its marker's last among them.</summary>
    [Check]
    public void ANoteHeldByAShortLoopIsInTune()
    {
        using TempAssets assets = Piece("""{ "voice": "wave", "pitch": "A4", "at": 0, "lasts": 1 }""").WithBytes("instruments/wave.wav", Instrument(held: true, from: Wave * 9));
        double heard = Hertz(Heard(assets), 0.1, 0.9);
        Expect.True(heard is > 437 and < 443, $"A4 is heard as {heard}");
    }

    /// <summary>A piece fades at its end, and one that loops is heard from its start again.</summary>
    [Check]
    public void APieceFadesAtItsEndAndLoopsAsItIsAsked()
    {
        using TempAssets assets = Piece("""{ "voice": "wave", "pitch": "A4", "at": 0, "lasts": 1 }""", "\"length\": 1, \"fade\": 0.5");
        short[] heard = Heard(assets);
        Expect.True(Loudest(heard, 0.74, 0.76) is > 7500 and < 8900, $"it is half gone midway: {Loudest(heard, 0.74, 0.76)}");
        Expect.True(Loudest(heard, 0.998, 1) < 100, "it is gone at its end");
        var looping = (AudioStreamWav)assets.Library.LoadMusic("music/tune.ogg", loops: true);
        Expect.Equal(AudioStreamWav.LoopModeEnum.Forward, looping.LoopMode);
        Expect.Equal(32000, looping.LoopEnd);
    }

    /// <summary>A note held falls as its instrument has it, to a fifth in the instrument's decay, and as its voice has it where that says.</summary>
    [Check]
    public void AHeldNoteFallsAsItsInstrumentOrItsVoiceHasIt()
    {
        const string note = """{ "voice": "wave", "pitch": "A4", "at": 0, "lasts": 1 }""";
        double Left(string instrument)
        {
            using TempAssets assets = Piece(note, instrument: instrument).With("instruments/wave.json", """{ "decay": 0.5 }""");
            short[] heard = Heard(assets);
            return (double)Loudest(heard, 0.5, 0.51) / Loudest(heard, 0, 0.01);
        }

        Expect.True(Left("\"attack\": 0") is > 0.18 and < 0.22, $"half a second on, a fifth is left: {Left("\"attack\": 0")}");
        Expect.True(Left("\"attack\": 0, \"decay\": 0") > 0.98, "its voice holds it as loud as it is");
        using TempAssets wrong = Piece(note).With("instruments/wave.json", """{ "decay": -1 }""");
        Told(wrong, "as \"decay\"");
    }

    /// <summary>What cannot be played as it is written is told, naming the file.</summary>
    [Check]
    public void APieceThatCannotBePlayedIsAnError()
    {
        const string note = """{ "voice": "wave", "pitch": "A4", "at": 0, "lasts": 1 }""";
        foreach ((string notes, string settings, string told) in ((string, string, string)[])[
            (note.Replace("wave", "horn"), "\"length\": 1", "none of its voices"),
            (note.Replace("A4", "H4"), "\"length\": 1", "\"H4\""), (note.Replace("A4", "A"), "\"length\": 1", "\"A\""),
            (note, "\"length\": 0", "0 seconds long"), (note, "\"length\": 10.5", "10.5 seconds long"), (note, "\"length\": 1, \"echo\": { \"after\": 0.1, \"gain\": 1, \"again\": 1 }", "less than 1"),
            (note.Replace("\"at\"", "\"pan\": 2, \"at\""), "\"length\": 1", "at 2 from side to side")])
        {
            using TempAssets assets = Piece(notes, settings);
            Told(assets, told);
        }

        foreach ((string value, string settings, string instrument, string gain) in ((string, string, string, string)[])[
            ("fade", "\"fade\": -1", "", "1"),
            ("echo.after", "\"echo\": { \"after\": 100000, \"gain\": 1 }", "", "1"), ("echo.gain", "\"echo\": { \"after\": 0.1, \"gain\": -1 }", "", "1"),
            ("voices.wave.attack", "", "\"attack\": -1", "1"),
            ("voices.wave.decay", "", "\"decay\": -1", "1"), ("voices.wave.release", "", "\"release\": -1", "1"), ("voices.wave.waver", "", "\"waver\": -1", "1"), ("notes[0].gain", "", "", "-1")])
        {
            using TempAssets assets = Piece(note.Replace("\"lasts\": 1", $"\"lasts\": 1, \"gain\": {gain}"), settings.Length == 0 ? "\"length\": 1" : $"\"length\": 1, {settings}", instrument.Length == 0 ? "\"attack\": 0" : instrument);
            Told(assets, $"as \"{value}\"");
        }

        using TempAssets endless = Piece(note).WithBytes("instruments/wave.wav", Instrument(held: true, from: Wave * 10));
        Told(endless, "loops from frame");
        foreach (int loop in (int[])[1, 2])
        {
            using TempAssets turning = Piece(note).WithBytes("instruments/wave.wav", Instrument(held: true, loop: loop));
            Told(turning, "back and forth");
        }
    }
}
