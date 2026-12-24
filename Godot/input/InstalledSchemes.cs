using Engine.Content;
using Engine.Core;
using Engine.Shared;

namespace Engine.Input;

/// <summary>
/// The control schemes there are to choose from (#5088): the game's own, for the player's buttons and for a touch screen,
/// and beside them each the mods laid over the assets give (<see cref="ControlScheme.Folder"/>). It keeps the one of a
/// mod's in use, with the state its code has, until another is chosen or other mods are laid. A game's own service made
/// from it says which schemes are its own, where the player's choice is kept, and which is gone by now
/// (<see cref="Play"/>, <see cref="Touch"/>).
/// </summary>
public abstract class InstalledSchemes : ISessionService
{
    /// <summary>The mods' schemes, by what each is for and its name, as the assets were laid when they were read.</summary>
    private List<(SchemeFor For, string Name, string Words)> _ofMods = [];

    /// <summary>The count of the assets' layings when the mods' schemes were last read; null before they first are.</summary>
    private int? _readAt;

    /// <summary>The intents the mods declare, and every intent there is with them, as the assets were laid when they were read.</summary>
    private (IReadOnlyList<DeclaredIntent> Declared, IReadOnlyList<GameAction> All) _intents = ([], []);

    /// <summary>The rules of the controls the mods give, as the assets were laid when they were read.</summary>
    private ControlRules _rules = ControlRules.None;

    /// <summary>The mod's scheme the player's buttons go by, and what play goes by of it; null while they go by one of the game's own.</summary>
    private (ScriptedScheme Scheme, ControlScheme Played)? _play;

    /// <summary>The mod's scheme the touch screen goes by; null while it goes by one of the game's own.</summary>
    private ScriptedTouchScheme? _touch;

    /// <summary>The scheme the player's buttons go by now.</summary>
    /// <param name="session">The game, by the player's choice and its content.</param>
    public abstract ControlScheme Play(GameSession session);

    /// <summary>The scheme the touch screen goes by now.</summary>
    /// <param name="session">The game, by the player's choice and its content.</param>
    public abstract TouchScheme Touch(GameSession session);

    /// <summary>The game's own schemes for <paramref name="what"/>, in the order they are stepped through: each by its name and the name of the words the player knows it by.</summary>
    /// <param name="what">The player's buttons or the touch screen.</param>
    protected abstract IReadOnlyList<(string Name, string Words)> Own(SchemeFor what);

    /// <summary>The one of the game's own for <paramref name="what"/> that is gone by where the one chosen is not there.</summary>
    /// <param name="what">The player's buttons or the touch screen.</param>
    protected abstract string Default(SchemeFor what);

    /// <summary>The name of the scheme for <paramref name="what"/> the player's settings hold, whether or not it is there.</summary>
    /// <param name="session">The game, whose player's settings are read.</param>
    /// <param name="what">The player's buttons or the touch screen.</param>
    protected abstract string Written(GameSession session, SchemeFor what);

    /// <summary>Keeps <paramref name="name"/> in the player's settings as the scheme for <paramref name="what"/>.</summary>
    /// <param name="session">The game, whose player's settings are changed.</param>
    /// <param name="what">The player's buttons or the touch screen.</param>
    /// <param name="name">The scheme's name.</param>
    protected abstract void Write(GameSession session, SchemeFor what, string name);

    /// <summary>The code of a mod's scheme, as the game has it run: of the kind its mods' code knows a scheme as.</summary>
    /// <param name="session">The game, for its content.</param>
    /// <param name="file">The file of code, by its path within the content.</param>
    protected abstract SchemeCode CodeOf(GameSession session, string file);

    /// <summary>The code of a rule of the controls that a mod gives, as the game has it run: of the kind its mods' code knows one as.</summary>
    /// <param name="session">The game, for its content.</param>
    /// <param name="file">The file of code, by its path within the content.</param>
    /// <param name="intents">Every intent there is, the mods' among them.</param>
    protected abstract ControlRuleCode RuleOf(GameSession session, string file, IReadOnlyList<GameAction> intents);

    /// <summary>The intents the mods that are on declare (<see cref="DeclaredIntents"/>).</summary>
    /// <param name="session">The game, by the mods laid over its content.</param>
    public IReadOnlyList<DeclaredIntent> Declared(GameSession session)
    {
        Read(session);
        return _intents.Declared;
    }

    /// <summary>Every intent there is: the engine's, the game's and those the mods that are on declare.</summary>
    /// <param name="session">The game, by the mods laid over its content.</param>
    public IReadOnlyList<GameAction> Intents(GameSession session)
    {
        Read(session);
        return _intents.All;
    }

    /// <summary>The rules of the controls the mods that are on give (<see cref="ControlRules"/>).</summary>
    /// <param name="session">The game, by the mods laid over its content.</param>
    public ControlRules Rules(GameSession session)
    {
        Read(session);
        return _rules;
    }

    /// <summary>What play goes by of a mod's scheme for the player's buttons: the scheme itself, unless the game lays its own over it.</summary>
    /// <param name="session">The game.</param>
    /// <param name="scheme">The mod's scheme.</param>
    protected virtual ControlScheme Played(GameSession session, ScriptedScheme scheme) => scheme;

    /// <summary>The schemes for <paramref name="what"/>, in the order they are stepped through, each with what the player knows it by.</summary>
    /// <param name="session">The game, for its mods and its words.</param>
    /// <param name="what">The player's buttons or the touch screen.</param>
    /// <returns>The game's own and then the mods'; one of a mod's whose words the game does not have is known by the words themselves.</returns>
    public IReadOnlyList<(string Name, string Words)> For(GameSession session, SchemeFor what)
    {
        Read(session);
        return [.. Own(what).Select(scheme => (scheme.Name, session.Text.Get(scheme.Words))),
            .. _ofMods.Where(scheme => scheme.For == what).Select(scheme => (scheme.Name, session.Text.Find(scheme.Words) ?? scheme.Words))];
    }

    /// <summary>The name of the scheme for <paramref name="what"/> the player has chosen and can play with: the game's own it falls to where the one chosen is not there.</summary>
    /// <param name="session">The game, by the player's settings and the mods laid.</param>
    /// <param name="what">The player's buttons or the touch screen.</param>
    public string Chosen(GameSession session, SchemeFor what)
    {
        Read(session);
        string written = Written(session, what);
        if (IsOwn(written))
            return written;
        return _ofMods.Any(scheme => scheme.For == what && scheme.Name == written) ? written : Default(what);
    }

    /// <summary>Chooses the scheme <paramref name="by"/> steps on from the one chosen, round again past either end.</summary>
    /// <param name="session">The game, whose player's settings are changed.</param>
    /// <param name="what">The player's buttons or the touch screen.</param>
    /// <param name="by">How many schemes on, less than nothing for back.</param>
    public void Step(GameSession session, SchemeFor what, int by)
    {
        ArgumentNullException.ThrowIfNull(session);
        string[] names = [.. For(session, what).Select(scheme => scheme.Name)];
        int at = Array.IndexOf(names, Chosen(session, what));
        Write(session, what, names[Choices.SteppedAt(at, by, names.Length)]);
    }

    /// <summary>Whether <paramref name="name"/> is one of the game's own schemes' names.</summary>
    /// <param name="name">A scheme's name.</param>
    protected bool IsOwn(string name) => OwnNames().Contains(name);

    /// <summary>What play goes by of the mod's scheme for the player's buttons named <paramref name="name"/>: the one in use, kept, or else made now.</summary>
    /// <param name="session">The game, for its content, the player's configuration and their buttons.</param>
    /// <param name="name">The scheme's name, one the mods laid give.</param>
    protected ControlScheme OfMod(GameSession session, string name)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_play is { } inUse && inUse.Scheme.Name == name)
            return inUse.Played;
        ControlSchemeData data = ScriptedScheme.Read(session.Content, name, OwnNames());
        var scheme = new ScriptedScheme(name, data, CodeOf(session, data.Code), session.Configuration);
        ControlScheme played = Played(session, scheme);
        _play = (scheme, played);
        return played;
    }

    /// <summary>The mod's scheme for a touch screen named <paramref name="name"/>: the one in use, kept, or else made now.</summary>
    /// <param name="session">The game, for its content and the player's configuration.</param>
    /// <param name="name">The scheme's name, one the mods laid give.</param>
    protected TouchScheme TouchOfMod(GameSession session, string name)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_touch?.Name == name)
            return _touch;
        ControlSchemeData data = ScriptedScheme.Read(session.Content, name, OwnNames());
        return _touch = new ScriptedTouchScheme(name, data, CodeOf(session, data.Code), session.Configuration);
    }

    /// <summary>Lets go of the mod's scheme in use for <paramref name="what"/>, as one of the game's own is gone by.</summary>
    /// <param name="what">The player's buttons or the touch screen.</param>
    protected void LeaveMods(SchemeFor what)
    {
        if (what == SchemeFor.Physical)
        {
            _play?.Scheme.LetGo();
            _play = null;
            return;
        }
        _touch?.LetGo();
        _touch = null;
    }

    /// <summary>The names of the game's own schemes, for either.</summary>
    private string[] OwnNames() => [.. Own(SchemeFor.Physical).Concat(Own(SchemeFor.Touch)).Select(scheme => scheme.Name).Distinct(StringComparer.Ordinal)];

    /// <summary>Reads which schemes the mods give, where others have been laid since it last did, and lets go of those in use, whose code is gone; and their intents and their rules of the controls with them.</summary>
    /// <param name="session">The game, by how often its assets have been laid.</param>
    private void Read(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_readAt == session.Content.Layings)
            return;
        _readAt = session.Content.Layings;
        _play?.Scheme.LetGo();
        _touch?.LetGo();
        (_play, _touch) = (null, null);
        _rules.LetGo();
        _rules = ControlRules.None;
        IReadOnlyList<DeclaredIntent> declared = DeclaredIntents.Read(session.Content, session.Definition.AllActions, session.Definition.Commands);
        _intents = (declared, [.. session.Definition.AllActions, .. declared.Select(each => each.Intent)]);
        _rules = ControlRules.Read(session.Content, file => RuleOf(session, file, _intents.All));
        string[] own = OwnNames();
        _ofMods = [.. NamesIn(session.Content).Select(name => (Data: ScriptedScheme.Read(session.Content, name, own), name)).Select(scheme => (scheme.Data.For, scheme.name, scheme.Data.Name))];
    }

    /// <summary>The names of the schemes <paramref name="content"/> has.</summary>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    private static IReadOnlyList<string> NamesIn(ContentLibrary content) => ScriptedScheme.NamesIn(content);
}
