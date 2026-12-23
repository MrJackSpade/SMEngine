using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// The things a cinematic shows, each a named actor with a picture and a way of moving, played by one loop: each
/// update every actor moves as its motion says and its picture plays on, and the cues its timeline gives are handed
/// to whoever plays the stage. Something a cue puts up after the actor playing plays later in the same update;
/// something put in ahead of it waits for the next.
/// </summary>
public sealed class Stage
{
    private readonly Node2D _layer;
    private readonly ContentLibrary _content;
    private readonly List<StageActor> _actors = [];

    /// <summary>A stage whose actors are shown under <paramref name="layer"/>, their pictures from <paramref name="content"/>.</summary>
    public Stage(Node2D layer, ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(content);
        _layer = layer;
        _content = content;
    }

    /// <summary>The actors on it, in the order they play.</summary>
    public IReadOnlyList<StageActor> Actors => _actors;

    /// <summary>
    /// Puts an actor on: <paramref name="role"/> names it, <paramref name="timeline"/> is its picture, and
    /// <paramref name="motion"/>, where it has one, is called each update before its picture plays. It is drawn in
    /// front of those already on, or behind them all where <paramref name="behind"/> says so, and plays after them.
    /// </summary>
    public StageActor Add(string role, FrameTimeline timeline, PixelPosition at, Action<StageActor>? motion = null, bool behind = false)
    {
        CinematicSprite sprite = CinematicSprite.Of(_content, timeline, at);
        sprite.Name = role;
        _layer.AddChild(sprite);
        if (behind && _actors.Count > 0)
            _layer.MoveChild(sprite, _actors.Min(actor => actor.Sprite.GetIndex()));
        var actor = new StageActor(role, sprite) { Motion = motion };
        _actors.Add(actor);
        return actor;
    }

    /// <summary>The one actor called <paramref name="role"/>.</summary>
    /// <exception cref="InvalidOperationException">None, or more than one, is called that.</exception>
    public StageActor Actor(string role) => _actors.Single(actor => actor.Role == role);

    /// <summary>Every actor called <paramref name="role"/>, in the order they play.</summary>
    public IEnumerable<StageActor> All(string role) => _actors.Where(actor => actor.Role == role);

    /// <summary>Takes an actor off.</summary>
    public void Remove(StageActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_actors.Remove(actor))
            actor.Sprite.QueueFree();
    }

    /// <summary>Takes every actor off.</summary>
    public void Clear()
    {
        foreach (StageActor actor in _actors)
            actor.Sprite.QueueFree();
        _actors.Clear();
    }

    /// <summary>
    /// Plays one update of every actor, in order: its motion, then its picture, each cue its timeline gives handed to
    /// <paramref name="onCue"/> with the actor it came from.
    /// </summary>
    public void Step(Action<StageActor, string>? onCue = null)
    {
        for (int index = 0; index < _actors.Count; index++)
        {
            StageActor actor = _actors[index];
            actor.Motion?.Invoke(actor);
            foreach (string cue in actor.Sprite.Step())
                onCue?.Invoke(actor, cue);

            // An actor taken off or put in ahead while this one played has moved the rest along.
            index = _actors.IndexOf(actor) is var now and >= 0 ? now : index - 1;
        }
    }
}

/// <summary>One thing a <see cref="Stage"/> shows.</summary>
/// <param name="role">What it is called on its stage.</param>
/// <param name="sprite">What shows it.</param>
public sealed class StageActor(string role, CinematicSprite sprite)
{
    /// <summary>What it is called on its stage.</summary>
    public string Role => role;

    /// <summary>What shows it: its place, its speed and its picture.</summary>
    public CinematicSprite Sprite => sprite;

    /// <summary>How it moves: called each update before its picture plays; null for one that only plays its picture and goes by its speed.</summary>
    public Action<StageActor>? Motion { get; set; }
}
