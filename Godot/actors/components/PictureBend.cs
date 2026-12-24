using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// A limb of a picture turned about its joint (<see cref="ActorVisual.Bend"/>): the part of the picture inside
/// <see cref="Limb"/> is cut out and drawn again turned by <see cref="Angle"/>, on the picture's own pixels. Places are
/// the visual's own, where the picture shows with its mirroring but before any tilt of its step, in pixels and measured to
/// pixels' edges: a pixel's middle is half a pixel in. Bends are told apart by their shape's array, not its corners, so a
/// limb's shape is best kept in one array and given again each time.
/// </summary>
/// <param name="Joint">Where the limb turns about.</param>
/// <param name="Limb">The corners of the shape the limb lies in, from the joint, in order round it.</param>
/// <param name="Angle">How far the limb is turned, in radians clockwise on the screen.</param>
/// <param name="From">The limb drawn in place of the one cut out, from another picture; none to draw the one cut out.</param>
/// <param name="Behind">Whether the limb is drawn behind the rest of the picture, showing only where that is clear, as a limb on the body's far side is.</param>
/// <param name="Leans">
/// Whether the limb leans rather than turns: each of its rows is slid across by whole pixels, as far as the turn would take
/// it, so a small lean keeps every pixel of it.
/// </param>
public readonly record struct PictureBend(Vector2 Joint, Vector2[] Limb, float Angle, PictureLimb? From = null, bool Behind = false, bool Leans = false);

/// <summary>
/// A limb taken from another picture to be drawn in a bent one (<see cref="PictureBend.From"/>). Its places are in that
/// picture's own pixels from its top-left corner, measured to pixels' edges. Its colours and surface are drawn; whatever
/// maps it has (what glows of it) are not.
/// </summary>
/// <param name="Picture">The picture it is taken from, by its path in the tree.</param>
/// <param name="Joint">Where in that picture it turns about, which is laid on the bent picture's joint.</param>
/// <param name="Limb">The corners of the shape the limb lies in there, in order round it.</param>
/// <param name="Mirrored">Whether it is mirrored left to right about its joint before it is turned.</param>
public sealed record PictureLimb(string Picture, Vector2 Joint, Vector2[] Limb, bool Mirrored);
