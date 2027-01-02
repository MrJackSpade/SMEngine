namespace Engine.Values;

/// <summary>Who speaks in the game's conversations, and how they are shown as they do: each at a place of their own, under their name.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ConversationSeatingData
{
    /// <summary>The colour laid over play while a conversation is had, as "#rrggbbaa"; empty for none.</summary>
    public string ShadeColour { get; set; } = "";

    /// <summary>The data file of the lettering the name of the one speaking is in; empty for no names.</summary>
    public string NameFont { get; set; } = "";

    /// <summary>How far across the standard screen the name of the one speaking begins.</summary>
    public int NameX { get; set; }

    /// <summary>How far down the standard screen the name of the one speaking begins.</summary>
    public int NameY { get; set; }

    /// <summary>The tint of one seated who is not speaking, as "#rrggbb"; white leaves them as they are.</summary>
    public string ListenerTint { get; set; } = "#ffffff";

    /// <summary>How many updates one seated takes to come in to their place; 0 for at once.</summary>
    public int SeatedOver { get; set; }

    /// <summary>The places speakers are pictured at, each by its name.</summary>
    public Dictionary<string, ConversationSeatData> Seats { get; set; } = [];

    /// <summary>Those who speak in the game's conversations, each by the name a line is said by (<c>said_by</c>).</summary>
    public Dictionary<string, ConversationSpeakerData> Speakers { get; set; } = [];

    /// <summary>Whether the box reaches from side to side of the display, however wide that is; it is as wide as the style says when not given.</summary>
    public bool? BoxAcross { get; set; }

    /// <summary>How far across the standard screen the mark is that shows, by going on and off, that a line has all been said.</summary>
    public int MoreX { get; set; }

    /// <summary>How far down the standard screen that mark is.</summary>
    public int MoreY { get; set; }
}
