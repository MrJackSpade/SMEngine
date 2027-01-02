namespace Engine.Values;

/// <summary>How the game's conversations are shown: the box the words are typed in, where the one speaking is pictured, and how the words are typed.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ConversationStyleData
{
    /// <summary>The data file of the lettering the words are in.</summary>
    public string Font { get; set; } = "";

    /// <summary>How far across the standard screen the box begins.</summary>
    public int BoxX { get; set; }

    /// <summary>How far down the standard screen the box begins.</summary>
    public int BoxY { get; set; }

    /// <summary>How wide the box is.</summary>
    public int BoxWidth { get; set; }

    /// <summary>How tall the box is.</summary>
    public int BoxHeight { get; set; }

    /// <summary>The box's colour, as "#rrggbb" or "#rrggbbaa".</summary>
    public string BoxColour { get; set; } = "#000000";

    /// <summary>How far across the standard screen the portrait's top left corner is.</summary>
    public int PortraitX { get; set; }

    /// <summary>How far down the standard screen the portrait's top left corner is.</summary>
    public int PortraitY { get; set; }

    /// <summary>How far across the standard screen the words begin.</summary>
    public int WordsX { get; set; }

    /// <summary>How far down the standard screen the words begin.</summary>
    public int WordsY { get; set; }

    /// <summary>How far across the standard screen the answers to choose among begin; none for where the words begin.</summary>
    public int? AnswersX { get; set; }

    /// <summary>How far down the standard screen the answers to choose among begin; none for where the words begin.</summary>
    public int? AnswersY { get; set; }

    /// <summary>How many updates each letter takes, until the words say otherwise.</summary>
    public int UpdatesPerLetter { get; set; } = 2;

    /// <summary>The sound of typing; empty for none.</summary>
    public string LetterSound { get; set; } = "";

    /// <summary>How many letters each sound of typing is for.</summary>
    public int LettersPerSound { get; set; } = 1;

    /// <summary>How wide the words may be, in pixels: a line of them that is wider goes on under itself from the last space that fits. None for words parted into lines only where they are written so.</summary>
    public int? WordsWidth { get; set; }

    /// <summary>How those who speak are seated, for conversations whose lines say who says them (<c>said_by</c>); none for a game with no such.</summary>
    public ConversationSeatingData? Seating { get; set; }
}
