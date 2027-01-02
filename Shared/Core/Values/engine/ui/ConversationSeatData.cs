namespace Engine.Values;

/// <summary>A place a speaker of a conversation is pictured at, standing on its foot.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ConversationSeatData
{
    /// <summary>How far across the standard screen the middle of the picture is.</summary>
    public int X { get; set; }

    /// <summary>How far down the standard screen the foot of the picture is.</summary>
    public int Foot { get; set; }

    /// <summary>How tall the picture is drawn, in the game's pixels, whatever size its file is; it is as wide as its own shape has it.</summary>
    public int Height { get; set; }

    /// <summary>How far across from the place a speaker begins to come in from, in pixels: less than nothing for from the left.</summary>
    public int ComesFrom { get; set; }

    /// <summary>
    /// How much further across it is, at most, on a display wider than the standard screen, in pixels: less than nothing
    /// for to the left. It goes no further than the display does; nowhere when not given.
    /// </summary>
    public int? MovesOut { get; set; }

    /// <summary>Whether the picture is drawn turned about, left for right.</summary>
    public bool? Mirrored { get; set; }
}
