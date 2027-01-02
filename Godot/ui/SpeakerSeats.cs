using Engine.Content;
using Engine.Values;
using Godot;

namespace Engine.Ui;

/// <summary>
/// Those who speak in a conversation, pictured at their places (<see cref="ConversationSeatData"/>): each comes in to
/// theirs as they first speak, and stays; the one speaking stands before the others and undimmed. The pictures are drawn
/// at the display's own resolution. It knows no words, and is told who speaks.
/// </summary>
public partial class SpeakerSeats : Control
{
    /// <summary>What is seated at each place taken, by the place's name.</summary>
    private readonly Dictionary<string, Seated> _taken = [];

    /// <summary>The places, and who the speakers are.</summary>
    private readonly ConversationSeatingData _style;

    /// <summary>What the pictures are loaded from.</summary>
    private readonly ContentLibrary _content;

    /// <summary>The tint of those listening.</summary>
    private readonly Color _listening;

    /// <summary>Places with no one at them.</summary>
    /// <param name="content">The library the pictures are loaded from.</param>
    /// <param name="style">The places, and who the speakers are.</param>
    public SpeakerSeats(ContentLibrary content, ConversationSeatingData style)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(style);
        (_content, _style, _listening) = (content, style, Color.FromHtml(style.ListenerTint));
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>The picture of the one speaking, by its path; empty for none.</summary>
    public string Speaking { get; private set; } = "";

    /// <summary>Who is seated, each by the place's name, with the path of their picture.</summary>
    public IReadOnlyDictionary<string, string> Taken => _taken.ToDictionary(seat => seat.Key, seat => seat.Value.Portrait, StringComparer.Ordinal);

    /// <summary>Has the one <paramref name="saidBy"/> names speak: seated if they are not, pictured as it says, and standing out from the others.</summary>
    /// <param name="saidBy">Their name among the style's speakers, and after a space the name of their picture; "neutral" where it gives none.</param>
    /// <returns>Who they are.</returns>
    /// <exception cref="InvalidOperationException">There is no such speaker, picture or place.</exception>
    public ConversationSpeakerData Speak(string saidBy)
    {
        ArgumentNullException.ThrowIfNull(saidBy);
        string[] named = saidBy.Split(' ', 2, StringSplitOptions.TrimEntries);
        if (!_style.Speakers.TryGetValue(named[0], out ConversationSpeakerData? speaker))
            throw new InvalidOperationException($"A line is said by \"{named[0]}\", who is none of the speakers of the style for conversations.");
        string picture = named.Length > 1 ? named[1] : "neutral";
        if (!speaker.Portraits.TryGetValue(picture, out string? portrait))
            throw new InvalidOperationException($"A line is said by \"{saidBy}\", and the speaker has no picture named \"{picture}\".");
        if (!_style.Seats.TryGetValue(speaker.Seat, out ConversationSeatData? place))
            throw new InvalidOperationException($"The speaker \"{named[0]}\" is seated at \"{speaker.Seat}\", which is no seat of the style for conversations.");

        if (_taken.TryGetValue(speaker.Seat, out Seated? seated) && seated.Speaker != named[0])
        {
            RemoveChild(seated.Picture);
            seated.Picture.Free();
            seated = null;
        }

        if (seated is null)
        {
            seated = new Seated(named[0], place, new TextureRect
            {
                Name = speaker.Seat, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = TextureFilterEnum.Linear, MouseFilter = MouseFilterEnum.Ignore, FlipH = place.Mirrored == true,
            });
            _taken[speaker.Seat] = seated;
            AddChild(seated.Picture);
        }

        if (seated.Portrait != portrait)
        {
            Texture2D texture = _content.LoadPicture(portrait);
            seated.Portrait = portrait;
            seated.Picture.Texture = texture;
            seated.Picture.Size = new Vector2((float)place.Height * texture.GetWidth() / texture.GetHeight(), place.Height);
        }

        foreach (Seated one in _taken.Values)
            one.Picture.Modulate = one == seated ? Colors.White : _listening;
        MoveChild(seated.Picture, -1);
        Speaking = portrait;
        Place();
        return speaker;
    }

    /// <summary>Plays one update: those coming in come further.</summary>
    public void Step()
    {
        foreach (Seated one in _taken.Values)
            one.Updates = Math.Min(one.Updates + 1, _style.SeatedOver);
        Place();
    }

    /// <summary>Puts each picture where it has come to, quickly at first and slower as it nears its place.</summary>
    private void Place()
    {
        // How far the display reaches past each side of the standard screen, the same on both.
        float beside = IsInsideTree() ? Math.Max(0, -ScreenLayer.WholeDisplayAround(this).Position.X) : 0;
        foreach (Seated one in _taken.Values)
        {
            float across = one.Place.X + Math.Clamp(one.Place.MovesOut ?? 0, -beside, beside);
            float left = _style.SeatedOver > 0 ? 1 - (float)one.Updates / _style.SeatedOver : 0;
            one.Picture.Position = new Vector2(across - one.Picture.Size.X / 2 + one.Place.ComesFrom * left * left * left, one.Place.Foot - one.Picture.Size.Y);
            one.Picture.SelfModulate = new Color(1, 1, 1, 1 - left * left);
        }
    }

    /// <summary>One seated.</summary>
    /// <param name="speaker">Their name among the style's speakers.</param>
    /// <param name="place">Their place.</param>
    /// <param name="picture">What shows them.</param>
    private sealed class Seated(string speaker, ConversationSeatData place, TextureRect picture)
    {
        /// <summary>Their name among the style's speakers.</summary>
        public string Speaker => speaker;

        /// <summary>Their place.</summary>
        public ConversationSeatData Place => place;

        /// <summary>What shows them.</summary>
        public TextureRect Picture => picture;

        /// <summary>The picture shown, by its path.</summary>
        public string Portrait { get; set; } = "";

        /// <summary>For how many updates they have been coming in.</summary>
        public int Updates { get; set; }
    }
}
