using Engine.Content;

namespace Engine.World;

/// <summary>
/// A change to a room's terrain that plays out: named patches of the room's layout applied one after another, each
/// standing for its own number of updates before the next, the last one staying. A wall that crumbles through several
/// pictures before it is gone is one of these. A room plays it (<see cref="Room.Play"/>), stepping it once an update
/// until it is over. A step may take a patch back, with or without applying one: a change set off in one part of an
/// update that is to show at the terrain's own turn, a wall put up or taken down then, is a sequence of one such
/// step.
/// </summary>
/// <remarks>
/// <code>
/// { "delay": 1, "steps": [ { "patch": "wall_cracked", "updates": 4, "sound": "crumble" }, { "patch": "wall_gone" } ] }
/// { "steps": [ { "reverts": "door_held", "patch": "door_walled" } ] }
/// </code>
/// "delay" is how many updates pass before the first step; a step names a "patch" to apply, a patch it "reverts",
/// which is taken back first, or both; its "sound" is asked for as it is played; the last step needs no "updates".
/// </remarks>
public sealed class PatchSequence
{
    /// <summary>The steps in turn: the patch each applies, the one it takes back first, how many updates it stands and its sound, each name empty for none.</summary>
    private readonly IReadOnlyList<(string Patch, string Reverts, int Updates, string Sound)> _steps;

    /// <summary>The wait it begins with, kept for one played again (<see cref="FromStart"/>).</summary>
    private readonly int _delay;

    /// <summary>Which step is played next; past the last once it is over.</summary>
    private int _next;

    /// <summary>How many updates are left until the next step is played, the one it is played on among them; at zero it is played at once.</summary>
    private int _wait;

    /// <summary>A change ready to be played from its start.</summary>
    /// <param name="steps">Its steps in turn, as <see cref="_steps"/> holds them, already checked.</param>
    /// <param name="delay">The update its first step is played on, counted from one; zero plays it on the first too.</param>
    private PatchSequence(IReadOnlyList<(string Patch, string Reverts, int Updates, string Sound)> steps, int delay)
    {
        _steps = steps;
        _delay = delay;
        _wait = delay;
    }

    /// <summary>The same change, ready to be played from its start: for one played more than once, or kept until it is wanted.</summary>
    public PatchSequence FromStart() => new(_steps, _delay);

    /// <summary>
    /// A change of one step that applies <paramref name="patch"/> at the terrain's own turn of the update it is played
    /// on, after the player has moved: for what sets a change off in an earlier part of the update, and is to show it
    /// only once the player has moved.
    /// </summary>
    /// <param name="patch">The patch, by its name in the room's layout.</param>
    public static PatchSequence Applying(string patch)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patch);
        return new PatchSequence([(patch, "", 0, "")], 0);
    }

    /// <summary>A change of one step that takes <paramref name="patch"/> back at the terrain's own turn of the update it is played on, as <see cref="Applying"/> applies one.</summary>
    /// <param name="patch">The patch, by its name in the room's layout.</param>
    public static PatchSequence Reverting(string patch)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patch);
        return new PatchSequence([("", patch, 0, "")], 0);
    }

    /// <summary>Whether every patch has been applied.</summary>
    public bool IsOver => _next >= _steps.Count;

    /// <summary>The change <paramref name="data"/> writes.</summary>
    /// <param name="data">The change as a data file writes it; a delay left out is none.</param>
    /// <exception cref="InvalidDataException">The change has no steps, a step but the last stands for no updates or names no patch, or it begins before it is played.</exception>
    public static PatchSequence From(PatchSequenceData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Steps.Count == 0)
            throw new InvalidDataException("A change to the terrain has no steps.");
        var steps = new List<(string, string, int, string)>();
        for (int index = 0; index < data.Steps.Count; index++)
        {
            PatchStepData step = data.Steps[index];
            int updates = step.Updates ?? 0;
            if (updates <= 0 && index < data.Steps.Count - 1)
                throw new InvalidDataException($"Step {index} of a change to the terrain stands for no updates, and is not the last step.");
            string patch = step.Patch ?? "", reverts = step.Reverts ?? "";
            if (patch.Length == 0 && reverts.Length == 0)
                throw new InvalidDataException($"Step {index} of a change to the terrain names no patch to apply and none to take back.");
            steps.Add((patch, reverts, updates, step.Sound ?? ""));
        }

        int delay = data.Delay ?? 0;
        if (delay < 0)
            throw new InvalidDataException("A change to the terrain begins before it is played.");
        return new PatchSequence(steps, delay);
    }

    /// <summary>Plays one update: plays the next step when the one before it has stood its time, taking back the patch it reverts and then applying its own.</summary>
    /// <param name="room">The room that plays it, whose terrain is changed and whose session is asked for the step's sound.</param>
    internal void Step(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (IsOver)
            return;
        if (_wait > 0 && --_wait > 0)
            return;
        (string patch, string reverts, int updates, string sound) = _steps[_next++];
        if (reverts.Length > 0)
            room.Terrain.RevertPatch(reverts);
        if (patch.Length > 0)
            room.Terrain.ApplyPatch(patch);
        if (sound.Length > 0)
            room.Session.Sounds.Request(sound);
        _wait = updates;
    }
}
