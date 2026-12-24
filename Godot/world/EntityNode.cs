using Engine.Collision;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>What every entity's node does the same way: where it starts, how it is shown, and how its colliders are found and sized.</summary>
public static class EntityNode
{
    /// <summary>The exact place a node placed in a scene starts at: its Godot position, on whole pixels.</summary>
    /// <param name="node">The node, whose position is from its parent's own place.</param>
    public static PixelPosition PlaceOf(Node2D node) =>
        PixelPosition.FromWhole((int)MathF.Round(node.Position.X), (int)MathF.Round(node.Position.Y));

    /// <summary>
    /// Where an entity starts: the exact place it was given in code, or, when it was given none, where its node was
    /// placed in its scene.
    /// </summary>
    /// <param name="node">The entity's node.</param>
    /// <param name="given">The place given in code; the room's own top left corner stands for none.</param>
    public static PixelPosition StartingPlace(Node2D node, PixelPosition given) => given == default ? PlaceOf(node) : given;

    /// <summary>
    /// Whether things are shown finely: between pixels, where their places have parts of one, and between updates, where
    /// the screen is drawn more often than play is updated. It is what the running game's definition says
    /// (<see cref="Core.GameDefinition.ShowsFinely"/>), set as its loop starts, and plainly not: a thing is shown at the
    /// whole pixel its place lies in, once an update. It changes what is drawn alone; nothing of play reads it.
    /// </summary>
    public static bool ShownFinely { get; set; }

    /// <summary>Puts a node where an exact place says, for drawing.</summary>
    /// <param name="node">What is moved, by its place within its parent.</param>
    /// <param name="place">The place, of which the whole pixels are shown, and its part of a pixel too where things are shown finely (<see cref="ShownFinely"/>).</param>
    public static void Show(Node2D node, PixelPosition place) =>
        node.Position = ShownFinely ? new Vector2(place.X.ToDisplay(), place.Y.ToDisplay()) : place.ToDisplay();

    /// <summary>
    /// The children of <paramref name="node"/> that are <typeparamref name="T"/>, in order, read one at a time: asked for
    /// all at once, Godot makes an array of them, every child made anew for C#, each time (#4439). Nothing may be added
    /// to the node or taken from it while they are read.
    /// </summary>
    /// <typeparam name="T">The class or interface looked for; a child of another is passed over.</typeparam>
    /// <param name="node">The node, whose own children alone are looked at.</param>
    public static IEnumerable<T> ChildrenOf<T>(Node node)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(node);
        int count = node.GetChildCount();
        for (int index = 0; index < count; index++)
        {
            if (node.GetChild(index) is T child)
                yield return child;
        }
    }

    /// <summary>
    /// Every collider under <paramref name="node"/>, in tree order. Its children are read one at a time: asked for all
    /// at once, Godot makes an array of them each time, and enemies ask several times an update (#4439).
    /// </summary>
    /// <param name="node">The node; those under a child that owns colliders of its own are that child's, and passed over.</param>
    public static IEnumerable<Collider> CollidersOf(Node node)
    {
        int count = node.GetChildCount();
        for (int index = 0; index < count; index++)
        {
            Node child = node.GetChild(index);
            if (child is Collider collider)
                yield return collider;
            if (child is ICollisionOwner)
                continue;
            foreach (Collider deeper in CollidersOf(child))
                yield return deeper;
        }
    }

    /// <summary>The first enabled-or-not collider of <paramref name="role"/> under <paramref name="node"/>, or null.</summary>
    /// <param name="node">The entity's node; what lies under another owner of colliders within it is not looked at.</param>
    /// <param name="role">What the collider is for.</param>
    public static Collider? ColliderOf(Node node, ColliderRole role) => CollidersOf(node).FirstOrDefault(collider => collider.Role == role);

    /// <summary>
    /// Gives <paramref name="node"/> a collider for each of <paramref name="colliders"/> it has none of the name of, of the
    /// role whose name it has: for a thing whose colliders are its data's to say and not its scene's.
    /// </summary>
    /// <param name="node">The thing's node.</param>
    /// <param name="colliders">Each collider's box, by its name; null for none. They are not sized here (<see cref="SizeColliders"/>).</param>
    /// <exception cref="InvalidDataException">A name is no role's.</exception>
    public static void AddColliders(Node node, IReadOnlyDictionary<string, Box>? colliders)
    {
        ArgumentNullException.ThrowIfNull(node);
        foreach (string name in (colliders?.Keys ?? []).Where(name => node.GetNodeOrNull(name) is null))
        {
            if (!Enum.TryParse(name, out ColliderRole role))
                throw new InvalidDataException($"The collider \"{name}\" is none of {string.Join(", ", Enum.GetNames<ColliderRole>())}.");
            node.AddChild(new Collider { Name = name, Role = role });
        }
    }

    /// <summary>
    /// Sizes the colliders of <paramref name="node"/> as <paramref name="colliders"/> gives them, each by its name; leaves
    /// them as the scene sizes them when it gives none.
    /// </summary>
    /// <param name="node">The thing's node.</param>
    /// <param name="colliders">Each collider's box, from the thing's own place, by its name; null for none.</param>
    /// <exception cref="InvalidDataException">It names a collider the scene does not have, or gives one a negative size.</exception>
    public static void SizeColliders(Node node, IReadOnlyDictionary<string, Box>? colliders)
    {
        if (colliders is null)
            return;
        var byName = CollidersOf(node).ToDictionary(collider => collider.Name.ToString(), StringComparer.Ordinal);
        foreach ((string name, Box box) in colliders)
        {
            if (!byName.TryGetValue(name, out Collider? collider))
                throw new InvalidDataException($"The collider \"{name}\" is not one the scene has; it has: {string.Join(", ", byName.Keys)}.");
            if (box.Width < 0 || box.Height < 0)
                throw new InvalidDataException($"The collider \"{name}\" has a negative size.");
            collider.Rect = new PixelRect(box.Left, box.Top, box.Width, box.Height);
        }
    }
}
