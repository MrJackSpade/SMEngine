using Engine.Actors;
using Engine.Input;
using Engine.Shared;

namespace Engine.Tests.Core;

/// <summary>
/// The stand-in game's player: the engine's player as it plainly is (<see cref="Player"/>), with a data file of its own.
/// </summary>
public partial class StandInPlayer : Player
{
    /// <summary>The data file a stand-in player reads its values from, which every check's assets folder holds.</summary>
    public const string ValuesFile = "stand_in_player.json";

    /// <summary>A stand-in player, reading its values from <see cref="ValuesFile"/>.</summary>
    public StandInPlayer() => DataFile = ValuesFile;

    /// <summary>
    /// The values a stand-in player has unless a check says otherwise: the engine's own, with its three forms a
    /// standing, crouching and crawling body's halves of height.
    /// </summary>
    public static PlayerValues StandardValues() => new() { Forms = new() { [Standing] = 20, [Crouching] = 14, [Crawling] = 7 } };

    /// <inheritdoc/>
    /// <remarks>The stand-in game's names are two: running, and rolling.</remarks>
    public override bool IsSeenDoing(string doing) => doing switch
    {
        "running" => State is RunningState,
        "rolling" => State is CrawlingState { IsAirborne: false },
        _ => throw new ArgumentException($"\"{doing}\" is nothing a look may ask the stand-in is doing.", nameof(doing)),
    };

    /// <inheritdoc/>
    /// <remarks>It gathers no charge.</remarks>
    public override Engine.Actors.Components.ActorVisual? ChargeShown => null;
}
