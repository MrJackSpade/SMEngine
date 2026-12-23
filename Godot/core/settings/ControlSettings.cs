using System.Globalization;
using Godot;

namespace Engine.Settings;

/// <summary>
/// How a game is controlled, as any game has it: the touch controls and where the player has put them, how the sticks
/// are read, whether rumbles are felt and whether a controller is heard while the game is not in front. The section of
/// the configuration named for it. A game with settings of the controls of its own keeps them in a record made from
/// this one, which is bound from the same section.
/// </summary>
public record ControlSettings
{
    /// <summary>The most a level is set to, and how far a step of it goes.</summary>
    public const int FullLevel = DisplaySettings.FullLevel, LevelStep = DisplaySettings.LevelStep;

    /// <summary>The widest a stick's diagonal is set to, in degrees.</summary>
    public const int WidestDiagonal = 90;

    /// <summary>
    /// TOUCH CONTROLS (#4814): the controls laid over play on a touch screen. The machine's; until the player sets it,
    /// they are laid over play where the game runs on Android and no controller is connected (<see cref="TouchControlsShown"/>).
    /// </summary>
    public bool? TouchControls { get; init; }

    /// <summary>How solid every touch control laid over play is, from none to as it is drawn, which it starts at (#5196).</summary>
    public int TouchOpacity { get; init => field = Math.Clamp(value, 0, FullLevel); } = FullLevel;

    /// <summary>
    /// Where the player put each touch control of each scheme, by its scheme's name and the control's
    /// (<c>SCHEME:control</c>): its place and its width, written <c>x y width</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> TouchPlaces { get; init; } = new Dictionary<string, string>();

    /// <summary>The input each of the touch screen's buttons is mapped to by the player, by the control it is for (#4814).</summary>
    public IReadOnlyDictionary<string, string> TouchMappings { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// DEADZONE (#4747): how far, of its whole reach, a controller's stick or trigger is pushed before what it is bound to
    /// is held, in hundredths. Godot's own for an action by default, 0.2.
    /// </summary>
    public int Deadzone { get; init => field = Math.Clamp(value, 0, FullLevel); } = (int)MathF.Round(Engine.Input.StickReading.Standard.Deadzone * FullLevel);

    /// <summary>
    /// DIAGONAL (#4747): how wide each of a stick's diagonals is, in degrees, from none to 90; by default as wide as each
    /// direction, an eighth of the round.
    /// </summary>
    public int Diagonal { get; init => field = Math.Clamp(value, 0, WidestDiagonal); } = (int)Engine.Input.StickReading.Standard.Diagonal;

    /// <summary>HAPTICS: the big explosions are felt, a rumble of the controller played on, or of a phone or handheld itself. On by default.</summary>
    public bool Haptics { get; init; } = true;

    /// <summary>BACKGROUND INPUT (#4720): the controller is read while the game's window is not in focus. Off by default.</summary>
    public bool BackgroundInput { get; init; }

    /// <summary>How solid the touch controls are, as a share of as they are drawn.</summary>
    public float TouchOpacityShare => TouchOpacity / (float)FullLevel;

    /// <summary>How the sticks are read, as <see cref="Deadzone"/> and <see cref="Diagonal"/> have it.</summary>
    public Engine.Input.StickReading StickReading => new(Deadzone / (float)FullLevel, Diagonal);

    /// <summary>
    /// Whether the controls are laid over play now: as <see cref="TouchControls"/> is set, or, while the player has not
    /// set it, on Android with no controller connected.
    /// </summary>
    public bool TouchControlsShown => TouchControls ?? (OS.HasFeature("android") && Engine.Input.Controllers.Read().Count == 0);

    /// <summary>These settings with the touch screen's button for <paramref name="control"/> mapped to <paramref name="action"/>.</summary>
    /// <param name="control">The control the button stands for.</param>
    /// <param name="action">The name of the input of CLASSIC it is to give.</param>
    public ControlSettings WithTouchMapping(string control, string action) =>
        this with { TouchMappings = new Dictionary<string, string>(TouchMappings) { [control] = action } };

    /// <summary>Where the player put <paramref name="control"/> of <paramref name="scheme"/>, and how wide, if they have.</summary>
    /// <exception cref="InvalidDataException">What is kept for it is not a place and a width.</exception>
    /// <param name="scheme">The touch scheme's name.</param>
    /// <param name="control">The control's name in it.</param>
    /// <returns>The place and the width; null where the player has not moved it.</returns>
    public (Vector2I At, int Width)? TouchPlaceOf(string scheme, string control)
    {
        string key = TouchPlaceKey(scheme, control);
        if (TouchPlaces.GetValueOrDefault(key) is not { } written)
            return null;
        string[] parts = written.Split(' ');
        if (parts.Length != 3 || !parts.All(part => int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)))
            throw new InvalidDataException($"The place of the touch control \"{key}\" is \"{written}\", which is not a place and a width.");
        int[] numbers = [.. parts.Select(part => int.Parse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture))];
        return (new Vector2I(numbers[0], numbers[1]), numbers[2]);
    }

    /// <summary>These settings with <paramref name="control"/> of <paramref name="scheme"/> put at <paramref name="at"/>, <paramref name="width"/> wide.</summary>
    /// <param name="scheme">The touch scheme's name.</param>
    /// <param name="control">The control's name in it.</param>
    /// <param name="at">Where its middle goes, from its corner of the display inward, in the display's pixels.</param>
    /// <param name="width">How wide it is, in the display's pixels.</param>
    public ControlSettings WithTouchPlace(string scheme, string control, Vector2I at, int width) =>
        this with { TouchPlaces = new Dictionary<string, string>(TouchPlaces) { [TouchPlaceKey(scheme, control)] = string.Create(CultureInfo.InvariantCulture, $"{at.X} {at.Y} {width}") } };

    /// <summary>These settings with <paramref name="control"/> of <paramref name="scheme"/> back where its scheme lays it.</summary>
    /// <param name="scheme">The touch scheme's name.</param>
    /// <param name="control">The control's name in it; one the player has not moved changes nothing.</param>
    public ControlSettings WithoutTouchPlace(string scheme, string control)
    {
        var places = new Dictionary<string, string>(TouchPlaces);
        places.Remove(TouchPlaceKey(scheme, control));
        return this with { TouchPlaces = places };
    }

    /// <summary>What a control's place is kept under among <see cref="TouchPlaces"/>, so that each scheme's are its own.</summary>
    /// <param name="scheme">The touch scheme's name.</param>
    /// <param name="control">The control's name in it.</param>
    private static string TouchPlaceKey(string scheme, string control) => $"{scheme}:{control}";
}
