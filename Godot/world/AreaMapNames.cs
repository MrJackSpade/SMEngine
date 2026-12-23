namespace Engine.World;

/// <summary>
/// The names a game's maps are put together by, where a world is laid out anew (<see cref="AreaMaps"/>): how its
/// files and words are named, which the maps' making reads and writes.
/// </summary>
/// <param name="AreaWords">What the words of a label that names the area a way leads to begin with: these, then the area's name.</param>
/// <param name="DoorPictures">The folder of the pictures of a half of a door, each named for its colour and lying as in a floor or ceiling; upright in a side wall it is shown with its rows made columns.</param>
/// <param name="ObjectivePicture">The picture of the X that marks a cell of an objective's room.</param>
/// <param name="CapFiles">What the name of a door cap's data file begins with, before its colour and its way.</param>
/// <param name="OpenDoor">The colour, among the doors' pictures, of a door anything opens.</param>
public sealed record AreaMapNames(
    string AreaWords = "map_", string DoorPictures = "areas/doors/", string ObjectivePicture = "areas/objective.png", string CapFiles = "door_cap_", string OpenDoor = "blue");
