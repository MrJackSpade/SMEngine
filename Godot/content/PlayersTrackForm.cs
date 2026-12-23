using Godot;

namespace Engine.Content;

/// <summary>
/// A form a player's own track for a piece of music may be in, beside the game's file and named as it is with another
/// ending (<see cref="ContentLibrary.LoadMusic"/>): the ending, and what reads a file of it. A WAV file is read by the
/// library itself; a game whose players have tracks in another form gives that form
/// (<see cref="Core.GameDefinition.PlayersTrackForms"/>).
/// </summary>
/// <param name="Ending">The ending of a track's file, its dot with it.</param>
/// <param name="Read">
/// Reads a track: given the file's path among the assets, for what it says of a fault, its bytes, and whether the game
/// has the piece loop.
/// </param>
public sealed record PlayersTrackForm(string Ending, Func<string, byte[], bool, AudioStream> Read);
