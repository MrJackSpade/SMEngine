using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Collision;

/// <summary>
/// Where a thing's parts are in each of its poses: the animation moves collider nodes and turns them on and off, and
/// this is what it moves them to. Taking a pose puts every collider the pose names where it has it and switches off
/// every other collider that any of the poses names; colliders no pose names are left alone.
/// </summary>
/// <remarks>
/// <code>
/// "poses": { "open": { "colliders": { "Mouth": { "left": 0, "top": -112, "width": 32, "height": 32 } } },
///            "closed": { "colliders": { } } }
/// </code>
/// A pose may also say how each part answers a hit ("shots") and what it does at a touch ("touches"), by the part's
/// name. A pose may hold more yet; whoever owns the poses reads the rest.
/// </remarks>
public sealed class ColliderPoses
{
    /// <summary>For each pose, by its name, where it has each collider it names, about the thing's place.</summary>
    private readonly Dictionary<string, IReadOnlyDictionary<string, PixelRect>> _poses = new(StringComparer.Ordinal);

    /// <summary>Every collider any of the poses names, by its node's name.</summary>
    private readonly Dictionary<string, Collider> _posed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (IReadOnlyDictionary<string, string>? Shots, IReadOnlyDictionary<string, string>? Touches)> _answers = new(StringComparer.Ordinal);

    /// <summary>The name of the thing the colliders are of, which an error names.</summary>
    private readonly string _owner;

    /// <summary>Poses of a thing, none of them written yet (<see cref="From"/>).</summary>
    /// <param name="owner">The thing's name.</param>
    private ColliderPoses(string owner) => _owner = owner;

    /// <summary>The pose taken last; empty before any.</summary>
    public string Current { get; private set; } = "";

    /// <summary>The poses <paramref name="poses"/> writes, each by its name, of the colliders of <paramref name="owner"/>.</summary>
    /// <typeparam name="TPose">The owner's own class of pose, whose colliders alone are read here.</typeparam>
    /// <param name="poses">The poses as the owner's data file writes them, by their names.</param>
    /// <param name="owner">The thing whose colliders they place, found among its children by their names.</param>
    /// <exception cref="InvalidDataException">A pose names a collider the scene does not have, or gives one a negative size.</exception>
    public static ColliderPoses From<TPose>(IReadOnlyDictionary<string, TPose> poses, Node owner)
        where TPose : ColliderPoseData
    {
        ArgumentNullException.ThrowIfNull(poses);
        ArgumentNullException.ThrowIfNull(owner);
        var byName = World.EntityNode.CollidersOf(owner).ToDictionary(collider => collider.Name.ToString(), StringComparer.Ordinal);
        var made = new ColliderPoses(owner.Name);
        foreach ((string name, TPose pose) in poses)
        {
            var rects = new Dictionary<string, PixelRect>(StringComparer.Ordinal);
            foreach ((string part, Box box) in pose.Colliders)
            {
                if (!byName.TryGetValue(part, out Collider? collider))
                    throw new InvalidDataException($"The pose \"{name}\" names the collider \"{part}\", which the scene does not have; it has: {string.Join(", ", byName.Keys)}.");
                if (box.Width < 0 || box.Height < 0)
                    throw new InvalidDataException($"The pose \"{name}\" gives the collider \"{part}\" a negative size.");
                rects[part] = new PixelRect(box.Left, box.Top, box.Width, box.Height);
                made._posed[part] = collider;
            }

            made._poses[name] = rects;
            made._answers[name] = (pose.Shots, pose.Touches);
        }

        return made;
    }

    /// <summary>Every name the poses give a part's answer to a hit.</summary>
    public IEnumerable<string> ShotAnswers => _answers.Values.SelectMany(answers => answers.Shots?.Values ?? []).Distinct(StringComparer.Ordinal);

    /// <summary>The name of the answer the part named <paramref name="part"/> gives a hit in the pose taken; empty where the pose says none.</summary>
    public string ShotAnswer(string part) =>
        _answers.TryGetValue(Current, out var answers) && answers.Shots is { } shots && shots.TryGetValue(part, out string? answer) ? answer : "";

    /// <summary>What the part named <paramref name="part"/> does at a touch in the pose taken, in its owner's words; empty where the pose says nothing.</summary>
    public string TouchAnswer(string part) =>
        _answers.TryGetValue(Current, out var answers) && answers.Touches is { } touches && touches.TryGetValue(part, out string? answer) ? answer : "";

    /// <summary>Switches off every collider any pose names: the thing has no pose yet, or is in none.</summary>
    public void TakeNone()
    {
        Current = "";
        foreach (Collider collider in _posed.Values)
            collider.Enabled = false;
    }

    /// <summary>
    /// Takes the pose named <paramref name="name"/>, with every collider it names moved by <paramref name="shift"/>
    /// from where the pose has it.
    /// </summary>
    /// <param name="name">The pose's name, as the data gives it.</param>
    /// <param name="shift">How far across and down, in pixels; nowhere when not given.</param>
    /// <exception cref="InvalidOperationException">There is no pose of that name.</exception>
    public void Take(string name, Vector2I shift = default)
    {
        if (!_poses.TryGetValue(name, out IReadOnlyDictionary<string, PixelRect>? rects))
            throw new InvalidOperationException($"The data of \"{_owner}\" gives it no pose named \"{name}\".");
        Current = name;
        foreach ((string part, Collider collider) in _posed)
        {
            collider.Enabled = rects.TryGetValue(part, out PixelRect rect);
            if (collider.Enabled)
                collider.Rect = new PixelRect(rect.Left + shift.X, rect.Top + shift.Y, rect.Width, rect.Height);
        }
    }
}
