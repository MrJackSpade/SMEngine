using Engine.Configuration;
using Engine.Core;
using Engine.Input;
using System.Globalization;
using Godot;
using Engine.Shared;

namespace Engine.Ui;

/// <summary>
/// The controls of the touch scheme chosen as they stand on the display: where the scheme lays them, and over that where the
/// player moved each and how large they made it (#5084, <see cref="TouchPlaces"/>). Play's controls are laid out by it
/// (<see cref="TouchOverlay"/>), and those of the screen they are moved on (<see cref="TouchLayoutScreen"/>), for the game's
/// own schemes and a mod's alike.
/// </summary>
public sealed partial class TouchLayout
{
    /// <summary>One control laid out: what its scheme says of it, the control, its size until the player changes it, and the player's change of it as it was read.</summary>
    /// <param name="place">Where the scheme puts it, and its name and shape.</param>
    /// <param name="control">The control made for that, still of the size the scheme has it.</param>
    private sealed class Laid(TouchPlace place, TouchControl control)
    {
        /// <summary>What the scheme says of it: where it stands until the player moves it, its name and its shape.</summary>
        public TouchPlace Place { get; } = place;

        /// <summary>The control itself, placed and sized as the player has it.</summary>
        public TouchControl Control { get; } = control;

        /// <summary>How large the scheme has it, which gives the shape it keeps at any size.</summary>
        public Vector2 Natural { get; } = control.Size;

        /// <summary>
        /// Where the player has its middle, from its corner of the display inward, and how wide, as last read from the settings;
        /// null where they have not changed it. The layout is out of date once the settings say otherwise.
        /// </summary>
        public (Vector2I At, int Width)? Read { get; set; }
    }

    /// <summary>The pixels left about the smallest letters a control may be made to hold, on each side.</summary>
    private const int LettersGap = 2;

    /// <summary>The game, whose settings hold the player's changes and whose text gives the words on the controls.</summary>
    private readonly GameSession _session;

    /// <summary>The control schemes there are, whose touch scheme is laid out.</summary>
    private readonly InstalledSchemes _schemes;

    /// <summary>The display's size in pixels as they were laid out, which every control is kept whole on.</summary>
    private readonly Vector2I _display;

    /// <summary>The language the controls' words were written in.</summary>
    private readonly string _language;

    /// <summary>How many pixels at the display's top are the HUD's, which controls placed from a top corner stand under.</summary>
    private readonly int _strip;

    /// <summary>The lettering the controls' words are in.</summary>
    private readonly TouchLook _look;

    /// <summary>The controls laid out, in the order their scheme lists them.</summary>
    private readonly List<Laid> _laid = [];

    /// <summary>Lays out the controls of the touch scheme <paramref name="session"/>'s player has chosen, on a display whose top <paramref name="strip"/> pixels are the HUD's.</summary>
    /// <param name="session">The game, whose settings name the scheme and hold the player's changes of its controls.</param>
    /// <param name="schemes">The control schemes there are, which say the touch scheme chosen.</param>
    /// <param name="strip">How far down the display a control placed from a top corner is counted from.</param>
    /// <param name="look">The lettering the controls' words are in.</param>
    public TouchLayout(GameSession session, InstalledSchemes schemes, int strip, TouchLook look)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _schemes = schemes ?? throw new ArgumentNullException(nameof(schemes));
        _look = look ?? throw new ArgumentNullException(nameof(look));
        Scheme = schemes.Touch(session);
        _display = session.Shown.Size;
        _language = session.Definition.Language(session.Configuration);
        _strip = strip;
        foreach (TouchPlace place in Scheme.Screen)
        {
            TouchControl control = Made(place, WordsOf(place));
            control.Name = place.Name;
            var laid = new Laid(place, control);
            _laid.Add(laid);
            Stand(laid);
        }
    }

    /// <summary>The scheme whose controls they are.</summary>
    public TouchScheme Scheme { get; }

    /// <summary>The controls, in the order their scheme lays them.</summary>
    public IEnumerable<TouchControl> Controls => _laid.Select(laid => laid.Control);

    /// <summary>Whether the scheme, the display, the language and the player's changes are still those it was laid out by.</summary>
    public bool IsCurrent =>
        Scheme == _schemes.Touch(_session) && _display == _session.Shown.Size && _language == _session.Definition.Language(_session.Configuration)
        && _laid.TrueForAll(laid => laid.Read == PlaceOf(laid));

    /// <summary>Moves <paramref name="control"/> so that its middle is at <paramref name="middle"/>, or as near as leaves it whole on the display.</summary>
    /// <param name="control">The control moved; the change is not kept until <see cref="Keep"/>.</param>
    /// <param name="middle">Where its middle is asked to be, in the display's pixels.</param>
    public void Move(TouchControl control, Vector2 middle)
    {
        ArgumentNullException.ThrowIfNull(control);
        Vector2 half = control.Size / 2;
        control.Position = (middle.Clamp(half, (_display - half).Max(half)) - half).Round();
    }

    /// <summary>
    /// Makes <paramref name="control"/> as large as reaches from <paramref name="anchor"/>, the corner of it that stays, to
    /// <paramref name="corner"/>, the one across from it, the way <paramref name="toward"/> says each way (-1 or 1). It keeps its
    /// shape, is never too small for the words on it, and stays whole on the display.
    /// </summary>
    /// <param name="control">The control resized; the change is not kept until <see cref="Keep"/>.</param>
    /// <param name="anchor">Where the corner that stays is, in the display's pixels.</param>
    /// <param name="toward">Which way the control lies from that corner: 1 right or down, -1 left or up.</param>
    /// <param name="corner">Where the corner across from it is pulled to, in the display's pixels.</param>
    public void Resize(TouchControl control, Vector2 anchor, Vector2 toward, Vector2 corner)
    {
        Laid laid = Of(control);
        float ratio = laid.Natural.X / laid.Natural.Y;
        Vector2 asked = (corner - anchor) * toward;
        var room = new Vector2(toward.X > 0 ? _display.X - anchor.X : anchor.X, toward.Y > 0 ? _display.Y - anchor.Y : anchor.Y);
        float width = Math.Max(Least(laid), Math.Min(Math.Max(asked.X, asked.Y * ratio), Math.Min(room.X, room.Y * ratio)));
        control.Size = Shaped(laid, width);
        Move(control, anchor + toward * control.Size / 2);
    }

    /// <summary>Keeps where <paramref name="control"/> now stands and how large it is, as the player's change of it.</summary>
    /// <param name="control">The control moved or resized, whose place and width are written to the settings under its scheme's name and its own.</param>
    public void Keep(TouchControl control)
    {
        Laid laid = Of(control);
        (Vector2 from, Vector2 inward) = From(laid.Place.Corner);
        var at = (Vector2I)((control.Position + control.Size / 2 - from) * inward).Round();
        TouchPlaces = new Dictionary<string, string>(TouchPlaces) { [KeyOf(Scheme.Name, laid.Place.Name)] = string.Create(CultureInfo.InvariantCulture, $"{at.X} {at.Y} {Mathf.RoundToInt(control.Size.X)}") };
        Stand(laid);
    }

    /// <summary>Puts every control back where its scheme lays it, as large as that has it: the player's changes of this scheme's are gone, and another's stay.</summary>
    public void Reset()
    {
        var places = new Dictionary<string, string>(TouchPlaces);
        foreach (Laid laid in _laid)
            places.Remove(KeyOf(Scheme.Name, laid.Place.Name));
        TouchPlaces = places;
        foreach (Laid laid in _laid)
            Stand(laid);
    }

    /// <summary>Where the player put <paramref name="laid"/>'s control, and how wide, if they have.</summary>
    /// <param name="laid">The control asked about, looked up in the settings by its scheme's name and its own.</param>
    private (Vector2I At, int Width)? PlaceOf(Laid laid) => PlaceOf(TouchPlaces, Scheme.Name, laid.Place.Name);

    /// <summary>What its settings are read from: the configuration of the game whose controls they are.</summary>
    private IConfiguration Configuration => _session.Configuration;

    /// <summary>
    /// Where the player put each touch control of each scheme, by its scheme's name and the control's
    /// (<c>SCHEME:control</c>): its place and its width, written <c>x y width</c>.
    /// </summary>
    [Configuration("Touch:Places", Key = "ControlSettings:TouchPlaces", Order = 30)]
    private partial IReadOnlyDictionary<string, string> TouchPlaces { get; set; }

    /// <summary>What a control's place is kept under among the places, so that each scheme's are its own.</summary>
    /// <param name="scheme">The touch scheme's name.</param>
    /// <param name="control">The control's name in it.</param>
    private static string KeyOf(string scheme, string control) => $"{scheme}:{control}";

    /// <summary>Where <paramref name="places"/> have <paramref name="control"/> of <paramref name="scheme"/>, and how wide, if they do.</summary>
    /// <exception cref="InvalidDataException">What is kept for it is not a place and a width.</exception>
    /// <param name="places">The places the player has put controls, as they are kept.</param>
    /// <param name="scheme">The touch scheme's name.</param>
    /// <param name="control">The control's name in it.</param>
    /// <returns>The place and the width; null where the player has not moved it.</returns>
    public static (Vector2I At, int Width)? PlaceOf(IReadOnlyDictionary<string, string> places, string scheme, string control)
    {
        string key = KeyOf(scheme, control);
        if (places.GetValueOrDefault(key) is not { } written)
            return null;
        string[] parts = written.Split(' ');
        if (parts.Length != 3 || !parts.All(part => int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)))
            throw new InvalidDataException($"The place of the touch control \"{key}\" is \"{written}\", which is not a place and a width.");
        int[] numbers = [.. parts.Select(part => int.Parse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture))];
        return (new Vector2I(numbers[0], numbers[1]), numbers[2]);
    }

    /// <summary>Puts a control where it stands: as the player has it, kept whole on the display, or as its scheme lays it.</summary>
    /// <param name="laid">The control placed and sized, whose change of the player's is read again.</param>
    private void Stand(Laid laid)
    {
        (Vector2 from, Vector2 inward) = From(laid.Place.Corner);
        laid.Read = PlaceOf(laid);
        if (laid.Read is { } moved)
        {
            laid.Control.Size = Shaped(laid, moved.Width);
            Move(laid.Control, from + moved.At * inward);
            return;
        }

        laid.Control.Size = laid.Natural;
        laid.Control.Position = (from + laid.Place.At * inward - laid.Control.Size / 2).Round();
    }

    /// <summary>What is known of a control laid out here: its place in the scheme and its natural size.</summary>
    /// <param name="control">One of <see cref="Controls"/>; any other is an error.</param>
    private Laid Of(TouchControl control) => _laid.Find(laid => laid.Control == control) ?? throw new ArgumentException($"{control?.Name} is none of the controls laid out.", nameof(control));

    /// <summary>The words written on a control: the game's own by the name the scheme gives, in the player's language, or what the scheme gives itself where that names none.</summary>
    /// <param name="place">What the scheme says of the control.</param>
    private string WordsOf(TouchPlace place) => _session.Text.Find(place.Words) ?? place.Words;

    /// <summary>The narrowest a control is made: where its words, or a letter for one with none, still have <see cref="LettersGap"/> pixels about them, and never wider than its scheme has it.</summary>
    /// <param name="laid">The control, whose words and natural shape say how narrow it may be.</param>
    private float Least(Laid laid)
    {
        int letters = Math.Max(1, WordsOf(laid.Place).Length);
        var around = (Vector2)_look.SizeOf(new string(' ', letters)) + 2 * LettersGap * Vector2.One;
        return Math.Min(laid.Natural.X, Math.Max(around.X, around.Y * laid.Natural.X / laid.Natural.Y));
    }

    /// <summary>A control's size at <paramref name="width"/>, in the shape its scheme gives it: whole and even each way, so that its middle and its edges are on whole pixels.</summary>
    /// <param name="laid">The control, whose natural size gives the shape.</param>
    /// <param name="width">How wide it is to be, taken to the nearest even number of pixels.</param>
    private static Vector2 Shaped(Laid laid, float width)
    {
        float even = Even(width);
        return new Vector2(even, Even(even * laid.Natural.Y / laid.Natural.X));

        static float Even(float length) => 2 * Mathf.Round(length / 2);
    }

    /// <summary>The control <paramref name="place"/> says, with <paramref name="words"/> on it, as large as its scheme has it.</summary>
    /// <param name="place">What the scheme says of it, whose shape chooses the kind of control made.</param>
    /// <param name="words">What is written on a button, which a long one is widened for; a pad and a stick have none.</param>
    private TouchControl Made(TouchPlace place, string words) => place.Shape switch
    {
        TouchShape.Pad => new TouchPad(place.Size),
        TouchShape.Stick => new TouchStick(place.Name, place.Size, place.Rings ?? []),
        TouchShape.Long => new TouchButton(place.Name, words, TouchButton.LongSize(_look, words, place.Size), round: false, _look),
        _ => new TouchButton(place.Name, words, new Vector2(place.Size, place.Size), round: true, _look),
    };

    /// <summary>The place on the display's edge a control of <paramref name="corner"/> is placed from, and which way inward is from there, each way -1 or 1.</summary>
    /// <param name="corner">The corner the scheme places it from, or the middle of the bottom edge; the top ones lie under the HUD's strip.</param>
    private (Vector2 From, Vector2 Inward) From(ScreenCorner corner) => corner switch
    {
        ScreenCorner.TopLeft => (new Vector2(0, _strip), new Vector2(1, 1)),
        ScreenCorner.TopRight => (new Vector2(_display.X, _strip), new Vector2(-1, 1)),
        ScreenCorner.BottomLeft => (new Vector2(0, _display.Y), new Vector2(1, -1)),
        ScreenCorner.BottomRight => (new Vector2(_display.X, _display.Y), new Vector2(-1, -1)),
        _ => (new Vector2(_display.X / 2, _display.Y), new Vector2(1, -1)),
    };
}
