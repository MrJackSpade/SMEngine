using Engine.Configuration;
using Engine.Core;
using Engine.Shared;
using Engine.World.Objects;

namespace Engine.Tests.Core;

/// <summary>
/// The engine's stand-in game for its own checks: it starts in a <see cref="StandInMode"/>, and answers the engine
/// plainly, as <see cref="GameDefinition"/> does, but for what a check sets.
/// </summary>
public partial class StandInDefinition : GameDefinition
{
    /// <summary>The parts of looks' shaders it offers beside the engine's, for a check to give.</summary>
    public Dictionary<string, string> Pieces { get; } = [];

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, string> LookPieces => Pieces;

    /// <summary>How many updates the first mode runs before handing over.</summary>
    public int UpdatesBeforeHandOver { get; set; } = 3;

    /// <summary>Whether the game is shown finely: not, unless a check has it so.</summary>
    public bool Finely { get; set; }

    /// <inheritdoc/>
    public override bool ShowsFinely => Finely;

    /// <summary>Whether rumbles are felt: on unless a check turns it off.</summary>
    public bool Rumbles { get; set; } = true;

    /// <inheritdoc/>
    public override bool FeelsRumbles(GameSession session) => Rumbles;

    /// <summary>Whether sounds are heard by place: on unless a check turns it off.</summary>
    public bool Stereo { get; set; } = true;

    /// <inheritdoc/>
    public override bool PlacesSounds(GameSession session) => Stereo;

    /// <summary>Every file of a mod is only look or sound to the stand-in's game, which has no play a mod could change.</summary>
    /// <param name="path">The file's path in its mod, not looked at.</param>
    public override bool IsLookOrSound(string path) => true;

    /// <summary>The stand-in's conditions of the display, each with whether it holds now, which a check sets: one, "lit", which holds at first.</summary>
    public Dictionary<string, bool> Display { get; } = new(StringComparer.Ordinal) { ["lit"] = true };

    /// <summary>A condition of the display holds as <see cref="Display"/> says.</summary>
    /// <param name="session">Not asked: the check has set the answer.</param>
    /// <param name="condition">The condition's name.</param>
    /// <exception cref="ArgumentException">The stand-in's display has no such condition.</exception>
    public override bool DisplayShows(GameSession session, string condition) =>
        Display.TryGetValue(condition, out bool holds) ? holds : throw new ArgumentException($"\"{condition}\" is no condition of the stand-in's display.");

    /// <summary>Whether a station's message that its work is done is shown; a check may have it not.</summary>
    public bool DoneMessagesShow { get; set; } = true;

    /// <inheritdoc/>
    public override bool ShowsDoneMessage(GameSession session, string message) => DoneMessagesShow;

    /// <summary>How its stations that save ease their saves; a check may have them.</summary>
    public Engine.World.Objects.SaveEase SaveEase { get; set; }

    /// <inheritdoc/>
    public override Engine.World.Objects.SaveEase SaveEaseOf(GameSession session) => SaveEase;

    /// <summary>The language the stand-in game's words are in.</summary>
    public string Words { get; set; } = "english";

    /// <inheritdoc/>
    public override string Language(IConfiguration configuration) => Words;

    /// <summary>Whether the first mode is laid over another stand-in mode, which it keeps.</summary>
    public bool FirstLaidOverAnother { get; set; }

    /// <summary>The rumbles the first mode asks for, by the number of its update that asks, from one.</summary>
    public IReadOnlyDictionary<int, Engine.Input.Rumble> RumblesAsked { get; set; } = new Dictionary<int, Engine.Input.Rumble>();

    /// <inheritdoc/>
    public override GameMode CreateFirstMode() => new StandInMode
    {
        Name = "First", UpdatesBeforeHandOver = UpdatesBeforeHandOver, LaidOver = FirstLaidOverAnother ? new StandInMode { Name = "Beneath" } : null,
        RumblesAsked = RumblesAsked,
    };

    /// <summary>Makes the stand-in game's player: a <see cref="StandInPlayer"/>, unless a check gives one of its own.</summary>
    public Func<StandInPlayer> MakesPlayer { get; set; } = static () => new StandInPlayer { Name = "Player" };

    /// <inheritdoc/>
    public override Engine.Actors.Player CreatePlayer() => MakesPlayer();

    /// <summary>The number the stand-in game's random sequence starts from.</summary>
    public uint RandomSeed { get; set; } = 1;

    /// <inheritdoc/>
    public override Engine.Shared.IRandomSequence CreateRandomSequence() => new PlainRandomSequence(RandomSeed);

    /// <inheritdoc/>
    public override GameMode CreateModeForNewGame(GameSession session) => new PlayingMode("a", "Start");
}
