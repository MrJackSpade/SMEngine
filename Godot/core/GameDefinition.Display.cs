using Engine.Configuration;
using Engine.Ui;
using Engine.Actors;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Engine.Core;

public abstract partial class GameDefinition
{
    /// <summary>
    /// Whether the game is shown finely: a thing whose place has a part of a pixel is drawn there, between the pixels
    /// of the standard screen, on a window that shows each of them as several of its own; the room scrolls so too; and
    /// where the screen is drawn more often than play is updated, what is in the room is drawn between its places of
    /// the last two updates. Tiles keep to whole pixels of the room, and the HUD and the screens to whole pixels of
    /// the display. Plainly not: everything is shown at the whole pixel its place lies in, once an update. It is
    /// presentation alone: play is updated as often, and to the same places, either way, and reads nothing shown.
    /// </summary>
    public virtual bool ShowsFinely => false;

    /// <summary>
    /// Whether play goes by all the display shows, not the camera's view alone (<see cref="GameSession.PlayView"/>):
    /// asked each time the view of play is, so it holds from the very update it changes.
    /// </summary>
    public virtual bool PlaysByDisplay(GameSession session) => false;

    /// <summary>
    /// Whether the rumbles gameplay asks for are felt (<see cref="SoundRequests.RequestRumble"/>): asked each update, as one
    /// starts. One that starts while they are not is not felt at all. Plainly as the player's HAPTICS has it.
    /// </summary>
    public virtual bool FeelsRumbles(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new Settings.StandardSettings(session.Configuration).Haptics;
    }

    /// <summary>
    /// Whether a sound made by something in the room is heard from its side of the display (<see cref="Audio.AudioDirector"/>),
    /// or every sound as it is: asked each update. Plainly as the player's STEREO has it.
    /// </summary>
    public virtual bool PlacesSounds(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return new Settings.StandardSettings(session.Configuration).Stereo;
    }

    /// <summary>
    /// Whether the file at <paramref name="path"/> in a mod, by its place in the assets tree, is only look or sound: a mod
    /// of nothing else is laid over the assets even while play is held to the game's own (<see cref="HoldsPlayToItsOwn"/>,
    /// #4860). Plainly no file is: a game that holds play to its own says which are.
    /// </summary>
    public virtual bool IsLookOrSound(string path) => false;

    /// <summary>
    /// Whether the display is as the condition named <paramref name="condition"/> asks, as the player has it now: what a look
    /// is shown by (#5311). Plainly the conditions every game has (<see cref="Looks.DisplayConditions"/>: its lighting, its
    /// effects in depth, SOFT FLASHES); a game answers those of its own names (its motion, its HUD) and leaves the rest to this.
    /// </summary>
    /// <param name="session">The session shown, whose configuration holds the player's choices.</param>
    /// <param name="condition">The condition, by its name.</param>
    /// <exception cref="ArgumentException">The game has no such condition.</exception>
    public virtual bool DisplayShows(GameSession session, string condition)
    {
        ArgumentNullException.ThrowIfNull(session);
        return condition switch
        {
            Looks.DisplayConditions.Lighting => session.Light.Shows(World.Look.Lighting),
            Looks.DisplayConditions.Effects3D => session.Light.Shows(World.Look.InDepth),
            Looks.DisplayConditions.SoftFlashes => new Settings.StandardSettings(session.Configuration).SoftFlashes,
            _ => throw new ArgumentException($"\"{condition}\" is no condition of the display a look may ask of."),
        };
    }

    /// <summary>
    /// Whether play is held to the game's own now: the mods that change play are not laid over the assets while it is
    /// (#4860). Asked as the session begins, before its first mode, and whenever the mods are laid again.
    /// </summary>
    public virtual bool HoldsPlayToItsOwn(GameSession session) => false;

    /// <summary>
    /// Whether the rooms leave out what they have beyond the cartridge the game is made after (<see cref="World.ConditionKind.PlayIsHeld"/>):
    /// wherever play is held to the game's own, unless the game says otherwise, as a recording made on a cartridge a mod changed
    /// does, whose rooms are that cartridge's though its play is the mod's.
    /// </summary>
    public virtual bool HoldsRoomsToTheCartridge(GameSession session) => HoldsPlayToItsOwn(session);

    /// <summary>
    /// Switches between filling the screen and a window, as the player asks by F11 or Alt+Enter on a computer (#4920):
    /// <see cref="DisplayWindow"/> then answers the other, kept for the next start. Plainly the player's FULL SCREEN is
    /// switched and kept.
    /// </summary>
    public virtual void SwitchFullScreen(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var settings = new Settings.StandardSettings(session.Configuration);
        settings.FullScreen = !settings.FullScreen;
        session.Options.Save();
    }

    /// <summary>
    /// The renderer the game is drawn with, as <paramref name="configuration"/> chooses it: one of
    /// <see cref="Renderer.Offered"/>, or none for the machine's own (<see cref="Renderer.ForMachine"/>). Asked by the
    /// game's own start alone, where the renderer is chosen in the game (<see cref="Renderer.AreChosen"/>): as it starts,
    /// when it starts again with a renderer that has changed, and each update, the game being drawn with one chosen
    /// then from its next start. Plainly the player's RENDERER.
    /// </summary>
    public virtual Renderer? ChosenRenderer(IConfiguration configuration) => new Settings.StandardSettings(configuration).ChosenRenderer;

    /// <summary>The filter the game's picture is shown through, or none to show it as it is: asked each update.</summary>
    public virtual PictureFilter? FiltersPicture(GameSession session) => null;

    /// <summary>
    /// The picture shown over the game's picture as it is, after its filter (<see cref="GamePicture.Over"/>), or none:
    /// asked each update. Plainly, the picture of its own that the HUD of the play under way is drawn in, where it has one
    /// (<see cref="Ui.GameHud.OwnPicture"/>).
    /// </summary>
    public virtual Texture2D? ShownOverPicture(GameSession session) => session.HudOfPlay?.OwnPicture;

    /// <summary>
    /// Called as Godot's rendering context was lost, with everything in it, drawing the session's picture, just before
    /// the program starts again (#4934): the game keeps what it needs so as not to draw the same again.
    /// </summary>
    public virtual void ContextLost(GameSession session)
    {
    }
}
