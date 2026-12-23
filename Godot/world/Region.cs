using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>How a region node's rectangle is worked out and drawn: its size, from where the node stands in the room.</summary>
internal static class Region
{
    /// <summary>The rectangle of the room a region node of <paramref name="size"/> covers, its top-left where the node stands.</summary>
    /// <param name="node">The node, placed directly in the room, so that its own position is one of the room's.</param>
    /// <param name="size">How far it reaches across and down, in pixels.</param>
    public static PixelRect Of(Node2D node, Vector2I size) => Of(node.Position, size);

    /// <summary>The rectangle of the room a region of <paramref name="size"/> covers, its top-left at <paramref name="at"/>.</summary>
    /// <param name="at">The place in the room, in pixels, taken to the nearest whole one.</param>
    /// <param name="size">How far it reaches across and down, in pixels.</param>
    public static PixelRect Of(Vector2 at, Vector2I size) => new((int)MathF.Round(at.X), (int)MathF.Round(at.Y), size.X, size.Y);

    /// <summary>The size of one screen of a room in the editor, where no game is running: the screen of the project's game definition.</summary>
    public static Vector2I ScreenInEditor()
    {
        int screen = ResourceLoader.Load<Core.GameDefinition>(ProjectSettings.GetSetting(Core.GameLoop.GameDefinitionSetting).AsString()).ScreenSize;
        return new Vector2I(screen, screen);
    }

    /// <summary>Draws a region's outline in the editor.</summary>
    /// <param name="node">The region's node, called from its own drawing; outside the editor it draws nothing.</param>
    /// <param name="size">How far the region reaches across and down, in pixels.</param>
    /// <param name="colour">The colour of the outline, which tells one kind of region from another.</param>
    public static void DrawInEditor(Node2D node, Vector2I size, Color colour)
    {
        if (Godot.Engine.IsEditorHint())
            node.DrawRect(new Rect2(Vector2.Zero, size), colour, filled: false);
    }
}
