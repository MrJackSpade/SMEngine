using System.Buffers.Binary;
using System.Globalization;
using Engine.Values;

namespace Engine.Content;

/// <summary>Plays a piece of music written as its notes (<see cref="MusicNotesData"/>) on its instruments, into the frames that are heard.</summary>
internal static class MusicNotes
{
    /// <summary>How many frames a second it is played at.</summary>
    internal const int Rate = 32000;

    /// <summary>The most seconds a piece may be long: it is played whole into its frames as it is laid, which the player waits on.</summary>
    internal const double Longest = 10;

    /// <summary>How loud the loudest moment of a piece is, of the most a sound can be.</summary>
    private const double Loudest = 0.5;

    /// <summary>How many times a second a wavering note goes up and down, and how long it is held before it does.</summary>
    private const double WaverHertz = 5.5, WaverAfter = 0.25;

    /// <summary>What a note falls to in its decay or its release, a fifth, as a power of e; and how many releases it is heard for once let go.</summary>
    internal const double FallPower = -1.6;
    private const double ReleasesHeard = 4;

    /// <summary>The semitones of the letters above the C below them, A first.</summary>
    private static readonly int[] Letters = [9, 11, 0, 2, 4, 5, 7];

    /// <summary>A sample an instrument plays: its frames, each from -1 to 1, how many of them a second sound A4, the frame it goes back to from its end, or null for one played once, and the seconds a note held takes to fall to a fifth of itself, 0 for one that does not.</summary>
    internal readonly record struct Sample(float[] Frames, int Rate, int? Loop, double Decay);

    /// <summary>The piece's frames, each its left and its right, 16 bits each, the lower byte first.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="sampleOf">Reads the sample of the instrument of a name; null where there is none.</param>
    /// <exception cref="WrongException">The piece cannot be played as it is written.</exception>
    internal static byte[] Play(MusicNotesData piece, Func<string, Sample?> sampleOf)
    {
        int frames = (int)(Math.Min(piece.Length, Longest) * Rate);
        if (frames <= 0 || piece.Length > Longest)
            throw new WrongException("length", $"is {piece.Length} seconds long, where a piece is longer than 0 and no longer than {Longest}.");
        Require("fade", piece.Fade, 0, Longest);
        Require("echo.after", piece.Echo?.After, 0.001, Longest);
        Require("echo.gain", piece.Echo?.Gain, 0, 1);
        if (piece.Echo?.Again is < 0 or >= 1)
            throw new WrongException("echo.again", $"has an echo with {piece.Echo.Again} of it echoed again, where that is from 0 to less than 1.");
        var samples = new Dictionary<string, Sample>();
        foreach ((string name, MusicVoiceData voice) in piece.Voices)
        {
            Require($"voices.{name}.attack", voice.Attack, 0, Longest);
            Require($"voices.{name}.decay", voice.Decay, 0, Longest);
            Require($"voices.{name}.release", voice.Release, 0, Longest);
            Require($"voices.{name}.waver", voice.Waver, 0, 1);
            samples[name] = sampleOf(voice.Instrument)
                ?? throw new WrongException($"voices.{name}.instrument", $"is played on \"{voice.Instrument}\", where there is no {ContentLibrary.InstrumentFolder}/{voice.Instrument}{ContentLibrary.WavEnding}.");
        }

        float[] mix = new float[frames * 2];
        for (int index = 0; index < piece.Notes.Count; index++)
        {
            MusicNoteData note = piece.Notes[index];
            string at = $"notes[{index}]";
            if (!piece.Voices.TryGetValue(note.Voice, out MusicVoiceData? voice))
                throw new WrongException($"{at}.voice", $"has a note of {note.Voice}, which is none of its voices.");
            Require($"{at}.gain", note.Gain, 0, 100);
            if (note.At < 0 || note.Lasts < 0 || note.Pan is < -1 or > 1)
                throw new WrongException($"{at}.{(note.At < 0 ? "at" : note.Lasts < 0 ? "lasts" : "pan")}", $"has a note at {note.At} that lasts {note.Lasts}, at {note.Pan} from side to side.");
            Play(note, SemitonesOf(note.Pitch, $"{at}.pitch"), voice, samples[note.Voice], mix);
        }

        if (piece.Echo is { } echo)
            AddEcho(echo, mix);
        double fade = (piece.Fade ?? 0) * Rate;
        float most = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            float loud = fade > 0 ? (float)Math.Min(1, (frames - 1 - frame) / fade) : 1;
            most = Math.Max(most, Math.Max(Math.Abs(mix[frame * 2] *= loud), Math.Abs(mix[frame * 2 + 1] *= loud)));
        }

        byte[] heard = new byte[mix.Length * sizeof(short)];
        double scale = most > 0 ? Loudest * short.MaxValue / most : 0;
        for (int value = 0; value < mix.Length; value++)
            BinaryPrimitives.WriteInt16LittleEndian(heard.AsSpan(value * sizeof(short)), (short)Math.Round(mix[value] * scale));
        return heard;
    }

    /// <summary>Refuses a value of the piece's that is given and is not from <paramref name="least"/> to <paramref name="most"/>.</summary>
    /// <exception cref="WrongException">It is not.</exception>
    private static void Require(string name, double? value, double least, double most)
    {
        if (value is { } given && !(given >= least && given <= most))
            throw new WrongException(name, $"has {given} as \"{name}\", which is from {least} to {most}.");
    }

    /// <summary>How many semitones above A4 the pitch named <paramref name="pitch"/> is (<see cref="MusicNoteData.Pitch"/>).</summary>
    /// <param name="pitch">The pitch's name.</param>
    /// <param name="at">Its place in the piece's file.</param>
    /// <exception cref="WrongException">It is no pitch's name.</exception>
    private static int SemitonesOf(string pitch, string at)
    {
        int letter = pitch.Length > 0 ? pitch[0] - 'A' : -1;
        int bend = pitch.Length > 1 ? pitch[1] switch { '#' => 1, 'b' => -1, _ => 0 } : 0;
        if (letter is < 0 or > 6 || !int.TryParse(pitch.AsSpan(bend == 0 ? 1 : 2), NumberStyles.None, CultureInfo.InvariantCulture, out int octave) || octave > 9)
            throw new WrongException(at, $"has a note of the pitch \"{pitch}\", where one is written as A4, F#5 or Bb2.");
        return Letters[letter] + bend + (octave - 4) * 12 - Letters[0];
    }

    /// <summary>Adds <paramref name="note"/>, <paramref name="semitones"/> above A4, to <paramref name="mix"/>.</summary>
    private static void Play(MusicNoteData note, int semitones, MusicVoiceData voice, Sample sample, float[] mix)
    {
        double step = Math.Pow(2, semitones / 12.0) * sample.Rate / Rate;
        double loudness = note.Gain ?? 1, across = ((note.Pan ?? 0) + 1) / 2, release = voice.Release ?? 0.12, waver = voice.Waver ?? 0;
        float left = (float)(loudness * Math.Sqrt(1 - across)), right = (float)(loudness * Math.Sqrt(across));
        int first = (int)Math.Min(note.At * Rate, mix.Length / 2);
        int count = (int)Math.Min((note.Lasts + ReleasesHeard * release) * Rate, mix.Length / 2 - first);
        double held = note.Lasts * Rate, attack = (voice.Attack ?? 0.004) * Rate, falls = Math.Exp(FallPower / Math.Max(1, release * Rate));
        double decay = voice.Decay ?? sample.Decay, holds = decay > 0 ? Math.Exp(FallPower / (decay * Rate)) : 1;
        double read = 0, loud = 1;
        for (int frame = 0; frame < count; frame++)
        {
            int whole = (int)read;
            if (sample.Loop is null && whole >= sample.Frames.Length)
                return;
            float share = (float)(read - whole);
            // A curve through the four frames about the place read.
            float a = At(sample, whole - 1), b = At(sample, whole), c = At(sample, whole + 1), d = At(sample, whole + 2);
            float value = b + 0.5f * share * (c - a + share * (2 * a - 5 * b + 4 * c - d + share * (3 * (b - c) + d - a)));
            loud *= frame >= held ? falls : holds;
            value *= (float)(frame < attack ? loud * frame / attack : loud);
            mix[(first + frame) * 2] += value * left;
            mix[(first + frame) * 2 + 1] += value * right;
            double seconds = (double)frame / Rate;
            read += waver == 0 || seconds < WaverAfter
                ? step
                : step * (1 + waver * Math.Sin(2 * Math.PI * WaverHertz * seconds) * Math.Min(3 * (seconds - WaverAfter), 1));
        }
    }

    /// <summary>What <paramref name="sample"/> is at <paramref name="frame"/>, which may lie before its start or past its end: silence, or on in its loop.</summary>
    private static float At(Sample sample, int frame)
    {
        if ((uint)frame < (uint)sample.Frames.Length)
            return sample.Frames[frame];
        return frame >= 0 && sample.Loop is { } loop ? sample.Frames[loop + (frame - loop) % (sample.Frames.Length - loop)] : 0;
    }

    /// <summary>Adds the echo of <paramref name="mix"/> to it, each side's heard on the other and duller each time.</summary>
    private static void AddEcho(MusicEchoData echo, float[] mix)
    {
        int after = (int)(echo.After * Rate);
        float loud = (float)echo.Gain, again = (float)(echo.Again ?? 0);
        float[] echoed = new float[mix.Length];
        float Sent(int value) => (uint)value < (uint)mix.Length ? loud * mix[value] + again * echoed[value] : 0;
        for (int value = after * 2; value < mix.Length; value++)
        {
            int from = (value ^ 1) - after * 2;
            // Of the five frames about the one it echoes, all played before it, as an echo comes no sooner than 32 frames after.
            echoed[value] = (Sent(from - 4) + Sent(from - 2) + Sent(from) + Sent(from + 2) + Sent(from + 4)) / 5;
        }

        for (int value = 0; value < mix.Length; value++)
            mix[value] += echoed[value];
    }

    /// <summary>A piece that cannot be played as it is written.</summary>
    /// <param name="at">The place in its file of the value that is wrong, names and indexes, as "notes[3].gain".</param>
    /// <param name="problem">What is wrong with it, read on after the file's name.</param>
    internal sealed class WrongException(string at, string problem) : Exception(problem)
    {
        /// <summary>The place in its file of the value that is wrong, names and indexes.</summary>
        public string At { get; } = at;
    }
}
