namespace Engine.Values;

/// <summary>A piece of music written as its notes, which the game plays on the game's instruments or the mod's own. Its times are in seconds, not in updates: sound goes on by its own clock, and a note's coming is far shorter than an update.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class MusicNotesData
{
    /// <summary>How long the piece is, in seconds, more than 0 and 10 at most. Whatever still sounds then is cut off.</summary>
    public double Length { get; set; }

    /// <summary>How long it fades for at its end, in seconds, 10 at most; 0, not at all, if left out. Leave it out of a piece that loops, which would fade before each time round.</summary>
    public double? Fade { get; set; }

    /// <summary>The echo of the whole piece; none if left out.</summary>
    public MusicEchoData? Echo { get; set; }

    /// <summary>What plays the notes, by the names the piece's notes call them: each an instrument and the way it is played, so one instrument may be several voices.</summary>
    public Dictionary<string, MusicVoiceData> Voices { get; set; } = [];

    /// <summary>The notes, in any order.</summary>
    public List<MusicNoteData> Notes { get; set; } = [];
}

/// <summary>The echo of a piece written as its notes: each side's is heard on the other, duller each time.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class MusicEchoData
{
    /// <summary>How long after what is played it is heard, in seconds, from 0.001 to 10.</summary>
    public double After { get; set; }

    /// <summary>How many times as loud as what is played it is, 1 at most.</summary>
    public double Gain { get; set; }

    /// <summary>How much of it is echoed again, less than 1; 0 if left out.</summary>
    public double? Again { get; set; }
}

/// <summary>One of the voices of a piece written as its notes: an instrument, and the way it is played.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class MusicVoiceData
{
    /// <summary>What it sounds as: one of the game's instruments or the mod's own, by its name. Its file is <c>instruments/</c>, the name, and <c>.wav</c>: one channel of 16 bits, which at its own rate sounds the A of 440 Hz, A4. It is held by its loop; one with none is played once.</summary>
    public string Instrument { get; set; } = "";

    /// <summary>How long a note takes to come, in seconds, 10 at most; 0.004 if left out.</summary>
    public double? Attack { get; set; }

    /// <summary>How long a note held takes to fall to a fifth of itself, in seconds, 10 at most, 0 for one as loud for as long as it is held; as [the instrument's own](#instrumentdata) if left out.</summary>
    public double? Decay { get; set; }

    /// <summary>How long a note takes to fall to a fifth of itself once let go, in seconds, 10 at most; 0.12 if left out.</summary>
    public double? Release { get; set; }

    /// <summary>How far the pitch of a note held for more than a moment wavers, as a share of it, 1 at most; 0, not at all, if left out.</summary>
    public double? Waver { get; set; }
}

/// <summary>A note of a piece written as its notes.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class MusicNoteData
{
    /// <summary>The voice that plays it, by the piece's name for it.</summary>
    public string Voice { get; set; } = "";

    /// <summary>Its pitch: its letter, <c>#</c> or <c>b</c> if it is sharp or flat, and its octave, as <c>A4</c> (440 Hz), <c>F#5</c> or <c>Bb2</c>.</summary>
    public string Pitch { get; set; } = "";

    /// <summary>When it begins, in seconds from the piece's start.</summary>
    public double At { get; set; }

    /// <summary>How long it is held, in seconds.</summary>
    public double Lasts { get; set; }

    /// <summary>How many times as loud it is as a note that leaves this out, 100 at most. It tells only how loud the notes are against each other: the whole piece is played so that its loudest moment is half of the most a sound can be, and a quieter piece is asked for with less gain as it is played.</summary>
    public double? Gain { get; set; }

    /// <summary>Which side it is heard on: -1 the left, 1 the right, and 0, the middle, if left out.</summary>
    public double? Pan { get; set; }
}
