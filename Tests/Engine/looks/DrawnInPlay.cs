using Engine.Looks;
using Godot;

namespace Engine.Tests.Looks;

/// <summary>A look of the game's own made in play, of the look name "drawn_in_play", which counts the frames it draws.</summary>
public partial class DrawnInPlay : Node2D, IDrawnLook
{
    /// <summary>The look's name, after <c>load_</c>.</summary>
    public const string LookName = "drawn_in_play";

    /// <summary>How many frames it has drawn.</summary>
    public int Drawn { get; private set; }

    /// <summary>The room whose looks it joined as it came into it; none while it is in none.</summary>
    private Engine.World.Room? _room;

    /// <summary>It joins the looks of the room it comes into.</summary>
    public override void _EnterTree()
    {
        _room = Engine.World.Room.Of(this);
        _room?.JoinLook(this);
    }

    /// <summary>It leaves the room's looks as it goes out of the room.</summary>
    public override void _ExitTree()
    {
        _room?.LeaveLook(this);
        _room = null;
    }

    /// <inheritdoc/>
    public int Rank => ILook.GamesOwn;

    /// <inheritdoc/>
    public bool IsShown => true;

    /// <inheritdoc/>
    public LookFunction? Gives(string name) => null;

    /// <inheritdoc/>
    public void DrawLook(in LookFrame frame) => Drawn++;

    /// <inheritdoc/>
    public void SettleLook(bool shown)
    {
    }
}
