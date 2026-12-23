using System.Runtime.CompilerServices;
using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>A room's rules for a display larger than the camera's view, set by a check as it goes.</summary>
public sealed class StandInShownRules : IShownRules
{
    public bool HidesBelowViewRest { get; set; }

    public bool AcrossFromMiddleRow { get; set; }

    public bool AgainstLeft { get; set; }

    public bool AgainstRight { get; set; }

    public bool AgainstBottom { get; set; }

    public HashSet<Vector2I> Priority { get; } = [];

    public HashSet<Vector2I> Closed { get; } = [];

    public HashSet<Vector2I> Shown { get; } = [];

    public HashSet<Vector2I> FromTop { get; } = [];

    public bool HasPriority(Vector2I screen) => Priority.Contains(screen);

    public bool IsClosedToDisplay(Vector2I screen) => Closed.Contains(screen);

    public bool IsShownToDisplay(Vector2I screen) => Shown.Contains(screen);

    public bool IsShownFromTop(Vector2I screen) => FromTop.Contains(screen);
}

/// <summary>
/// Gives a shown view its room with stand-in rules, and changes them after: what a check says of a room in a word,
/// where a game gives a room its rules whole.
/// </summary>
public static class StandInShownRulesOf
{
    private static readonly ConditionalWeakTable<ShownView, StandInShownRules> Given = new();

    /// <summary>The rules the view's room was last entered with.</summary>
    private static StandInShownRules Rules(ShownView shown) =>
        Given.TryGetValue(shown, out StandInShownRules? rules) ? rules : throw new InvalidOperationException("The view has entered no room with stand-in rules.");

    /// <summary>Takes up a room with rules that say these things, and nothing of any screen.</summary>
    public static void EnterRoom(this ShownView shown, IScrollCells cells, int columns, int rows, bool viewOnly, bool hidesBelowViewRest, bool againstRight, bool againstBottom, IEnumerable<Vector2I> priority)
    {
        var rules = new StandInShownRules { HidesBelowViewRest = hidesBelowViewRest, AgainstRight = againstRight, AgainstBottom = againstBottom };
        rules.Priority.UnionWith(priority);
        Given.AddOrUpdate(shown, rules);
        shown.EnterRoom(cells, columns, rows, viewOnly, rules);
    }

    public static void CloseToDisplay(this ShownView shown, Vector2I screen) => Rules(shown).Closed.Add(screen);

    public static void OpenToDisplay(this ShownView shown, Vector2I screen) => Rules(shown).Closed.Remove(screen);

    public static void ShowToDisplay(this ShownView shown, Vector2I screen) => Rules(shown).Shown.Add(screen);

    public static void ShowFromTop(this ShownView shown, Vector2I screen) => Rules(shown).FromTop.Add(screen);

    public static void ReadAcrossFromMiddleRow(this ShownView shown) => Rules(shown).AcrossFromMiddleRow = true;

    public static void ReadAgainstLeft(this ShownView shown) => Rules(shown).AgainstLeft = true;
}
