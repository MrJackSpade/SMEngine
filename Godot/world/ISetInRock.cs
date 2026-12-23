namespace Engine.World;

/// <summary>
/// A thing set in the room's rock: a door's cap, a carved block that wakes (#4402). A shake that throws the room's
/// tiles throws it with them, as it is part of the wall it stands in, so a great blast shakes the doors and the carved
/// blocks as it
/// shakes the rock about them; and an enemy set in rock takes no shake of its own while the rock is thrown, which
/// cancelled the rock's across. Where the rock is shown shifted (<see cref="Terrain.ShownShift"/>, a wall that rattles) it is
/// shown shifted with it. Presentation alone: where it is in play does not move.
/// </summary>
public interface ISetInRock
{
}
