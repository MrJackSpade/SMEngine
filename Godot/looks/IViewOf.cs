using Engine.Actors;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.World;

namespace Engine.Looks;

/// <summary>
/// What a look sees of one of the game's things (#5311), which is gone with it: a look's code that kept it fails as it next asks
/// anything of it but whether it is gone (<see cref="Gone"/>), which each kind of thing a look sees answers, never failing.
/// </summary>
public interface IViewOf
{
    /// <summary>The thing seen.</summary>
    Godot.GodotObject Seen { get; }

    /// <summary>
    /// Whether the thing seen is gone, as a shot that has struck or left the room: a look that keeps it asks this to know when to
    /// stop drawing it, since asking anything else of it then fails. Offered to code for every kind of thing a look sees, as
    /// <c>gone</c>, by <c>ModApi</c>, through <see cref="ModThings.Gone"/>.
    /// </summary>
    [ForMods]
    bool Gone => !Godot.GodotObject.IsInstanceValid(Seen);
}
