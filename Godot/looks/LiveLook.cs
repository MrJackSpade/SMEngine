using Engine.Content;
using Engine.Core;
using Engine.Mods;
using Engine.Ui;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// A mod's look shown in a room, with the HUD (#5311) or with a message (#5468): its pens, at their depths among the room's pictures, and its code, where it has any,
/// which is asked to <c>step</c> once for each update of the look clock, after the update has been played and never within
/// it, and to <c>draw</c> once for each frame shown, however many updates the frame played. It sees the game, and cannot touch it: all it is given is
/// a look's, its chance is its own, and its clock is the look clock.
/// </summary>
[ModKind("look", ForLooks = true)]
[ModStandIn]
public sealed partial class LiveLook : Node2D, ISteppedLook, IDrawnLook, IToldLook
{
    /// <summary>The session it is shown in.</summary>
    private readonly GameSession _session;

    /// <summary>What its data file gives.</summary>
    private readonly LookData _data;

    /// <summary>Its pens, by the names its data gives them.</summary>
    private readonly Dictionary<string, LookPen> _pens = new(StringComparer.Ordinal);

    /// <summary>Its passes made here, by the names its data gives them, in its data's order.</summary>
    private readonly Dictionary<string, LookPass> _passes = new(StringComparer.Ordinal);

    /// <summary>The bits it has thrown, by their kind, each kind's made as the first of it is thrown.</summary>
    private readonly Dictionary<string, LookBits> _bits = new(StringComparer.Ordinal);

    /// <summary>The pictures its code made of its own, kept until it goes.</summary>
    private readonly List<LookPicture> _pictures = [];

    /// <summary>Its own chance, begun from where it is shown and its data file's path.</summary>
    private readonly LookChance _chance;

    /// <summary>The room it is shown in, as it sees it: one room for a look of rooms, and for a look of the HUD whichever is in play.</summary>
    private SeenRoom? _seen;

    /// <summary>For a look of the HUD, where it is shown; none for a look of rooms.</summary>
    private readonly HudStage? _stage;

    /// <summary>For a look of a message, the looks of the message it is one of; none for any other.</summary>
    private readonly MessageLooks? _message;

    /// <summary>The room it was made in, by its file's path; for a look of a page of words, the page's name.</summary>
    private readonly string _room;

    /// <summary>Its own folder within the assets tree, ending in "/".</summary>
    private readonly string _folder;

    /// <summary>Its code, opened; none where its data names none, and once it has left the tree.</summary>
    private ModPart? _code;

    /// <summary>The updates of the look clock since its passes were last drawn.</summary>
    private int _stepsUndrawn;

    /// <summary>The call of a function it gives that its code is in now (<see cref="DrawBase"/>); none while it is in none.</summary>
    private LookCall? _call;

    /// <summary>Its conditions of the display, each with whether it must hold, as its data gives them.</summary>
    private readonly (string Condition, bool Holds)[] _display;

    /// <summary>A look with no pens made and its code not opened yet (<see cref="Fill"/>).</summary>
    /// <param name="session">The session it is shown in.</param>
    /// <param name="file">Its data file, by its path within the assets tree.</param>
    /// <param name="data">What that file gives.</param>
    /// <param name="seen">The room it is shown in as looks see it; null for a page's.</param>
    /// <param name="room">The room's file, by its path; for a look of a page of words, the page's name.</param>
    /// <param name="stage">For a look of the HUD, where it is shown; null for a look of rooms.</param>
    /// <param name="message">For a look of a message, the looks of the message it is one of; null for any other.</param>
    private LiveLook(GameSession session, string file, LookData data, SeenRoom? seen, string room, HudStage? stage = null, MessageLooks? message = null)
    {
        _stage = stage;
        _message = message;
        _session = session;
        _data = data;
        _seen = seen;
        _room = room;
        File = file;
        _folder = LookFile.FolderOf(file);
        _chance = new LookChance(room, file);
        Rank = session.Content.RankOf(file);
        _display = [.. (data.Display ?? []).Select(condition => (condition.Key, condition.Value))];
        Name = file.Replace('/', '_').Replace('.', '_');
    }

    /// <summary>How high its mod lies among those laid: 0 for the highest, whose look's function is called where several give one.</summary>
    public int Rank { get; }

    /// <summary>The look whose data file is at <paramref name="file"/> as it is shown in <paramref name="room"/>, which a look sees as <paramref name="seen"/>.</summary>
    /// <param name="room">The room, which it is not put in here.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <param name="data">What that file gives.</param>
    /// <param name="seen">The room as all its looks see it.</param>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    internal static LiveLook Of(Room room, string file, LookData data, SeenRoom seen) => Filled(new LiveLook(room.Session, file, data, seen, room.Scene), file);

    /// <summary>The look of the HUD whose data file is at <paramref name="file"/> as it is shown on <paramref name="stage"/>, made as play stands in <paramref name="seen"/>, none for a page's, its chance begun from the name <paramref name="place"/>.</summary>
    /// <param name="session">The session it is shown in.</param>
    /// <param name="seen">The room in play as looks see it.</param>
    /// <param name="place">The room's file, by its path, or the page's name.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <param name="data">What that file gives.</param>
    /// <param name="stage">Where its pens are laid, with the HUD or for a page.</param>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read, or its data names rooms or asks something of the display.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    internal static LiveLook OfHud(GameSession session, SeenRoom? seen, string place, string file, LookData data, HudStage stage)
    {
        if (data.Rooms is not null || data.Areas is not null || data.Display is not null)
            throw new ContentException(file, "is a look of the HUD, which is shown while the player has chosen it: it names no rooms or areas, and asks nothing of the display.");
        return Filled(new LiveLook(session, file, data, seen, place, stage), file);
    }

    /// <summary>The look of a message whose data file is at <paramref name="file"/> as it is shown among <paramref name="message"/>, over play in <paramref name="room"/>.</summary>
    /// <exception cref="ContentException">Its data, a pen's shader or its code cannot be read, or its data names rooms or passes.</exception>
    /// <exception cref="ModCodeException">Its code cannot be run.</exception>
    internal static LiveLook OfMessage(Room room, string file, LookData data, MessageLooks message)
    {
        if (data.Rooms is not null || data.Areas is not null || data.Passes is not null)
            throw new ContentException(file, "is a look of a message, which is shown with every message on a band: it names no rooms or areas, and has no passes, which move with play.");
        return Filled(new LiveLook(room.Session, file, data, room.Looks!.Seen, room.Scene, message: message), file);
    }

    /// <summary><paramref name="look"/> with its pens and passes made and its code opened.</summary>
    /// <param name="look">The look just made, which is freed where it cannot be filled.</param>
    /// <param name="file">Its data file, by its path within the assets tree.</param>
    private static LiveLook Filled(LiveLook look, string file)
    {
        try
        {
            look.Fill(look._session.Content, file);
            return look;
        }
        catch
        {
            look.Free();
            throw;
        }
    }

    /// <summary>A look of the HUD goes on in <paramref name="room"/>.</summary>
    /// <param name="room">The room in play from now, already set up with its looks.</param>
    internal void GoTo(Room room) => _seen = room.Looks!.Seen;

    /// <summary>Makes its pens and opens its code.</summary>
    /// <param name="content">The library its shaders, pictures and code are read from.</param>
    /// <param name="file">Its data file, by its path within the assets tree.</param>
    private void Fill(ContentLibrary content, string file)
    {
        foreach (string condition in _data.Display?.Keys ?? Enumerable.Empty<string>())
            Answered(condition, file);
        var copiedAt = new Dictionary<string, BeneathCopy>(StringComparer.Ordinal);
        string? readsRoom = null;
        foreach ((string name, LookPenData pen) in _data.Pens)
        {
            LookPen made = WrongIn(file, $"pens.{name}", () => new LookPen(pen, content, _session.Font, LetteringOf, _session.Light, _session.Definition.AllLookPieces, _stage, _message is not null) { Name = name });
            if (made.ReadsBeneath && _stage is not null)
            {
                if (readsRoom is not null)
                    throw new ContentException(file, $"pens.{name}.reads_beneath: the pen \"{readsRoom}\" reads the picture beneath the HUD already, which one pen of a look does.");
                readsRoom = name;
                // Copied as the pen is drawn, just before it, and not at all while the look has the pen hidden.
                made.AddChild(new BackBufferCopy { Name = "Beneath", CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ShowBehindParent = true });
            }
            else if (made.ReadsBeneath)
            {
                BeneathCopy own = CopyBeneath(name, name + "Beneath", made.Depth, made.ZIndex);
                _copies.Add(own);
                _readers[own] = [made];
            }
            else if (made.ReadsBeneathAt is { } at)
            {
                // The pens of the look that read one depth share its copy, made where the first of them is drawn among the look's own.
                if (!copiedAt.TryGetValue(at, out BeneathCopy copy))
                {
                    _copies.Add(copiedAt[at] = copy = CopyBeneath(name, at + "Beneath", at, LookDepths.Of(at)));
                    _readers[copy] = [];
                }

                _readers[copy].Add(made);
                _readsAt.Add(new BeneathRead(name, made.Depth, made.ZIndex, GetChildCount(), copy));
            }

            (_stage?.LaidIn(pen.Depth) ?? this).AddChild(made);
            _pens[name] = made;
        }

        foreach ((string name, LookPassData pass) in _data.Passes ?? [])
        {
            // A pass whose data names rooms is made in those alone.
            if (pass.Rooms is { } rooms && !rooms.Contains(_room, StringComparer.Ordinal))
                continue;
            LookPass made = WrongIn(file, $"passes.{name}", () => new LookPass(pass, content, _session.Definition.AllLookPieces) { Name = name });
            AddChild(made);
            _passes[name] = made;
        }

        foreach ((string name, LookPass pass) in _passes)
        {
            foreach (string read in pass.Reads)
            {
                if (read == name || !_passes.ContainsKey(read))
                {
                    string what = read == name ? "the pass itself, which reads what it drew last as last"
                        : _data.Passes!.ContainsKey(read) ? $"not made in {_room}, which its data does not name" : "no other pass of the look";
                    throw new ContentException(file, $"passes.{name}.reads: \"{read}\" is {what}.");
                }
            }
        }

        if (CodeOf(file, _data) is not { } code)
            return;
        _code = new ModPart(content, code, this, ModCodeFor.Looks);
        Listens = _code.Find("on_cue") is not null || LookSignals.All.Any(signal => _code.Find("on_" + signal) is not null);
    }

    /// <summary>The file of code the look whose data file is at <paramref name="file"/> names, by its path in the mod; none where its data names none.</summary>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <param name="data">What that file gives.</param>
    /// <exception cref="ContentException">It names code that is not in the look's own folder.</exception>
    private static string? CodeOf(string file, LookData data)
    {
        if (data.Code is not { } code)
            return null;
        if (!code.StartsWith(LookFile.FolderOf(file), StringComparison.Ordinal))
            throw new ContentException(file, $"names the code \"{code}\", and a look's code is in its own folder, {LookFile.FolderOf(file)}.");
        return code;
    }

    /// <summary>
    /// Whether the code of the look whose data file is at <paramref name="file"/> gives a function <paramref name="name"/>, as
    /// <see cref="Gives"/> answers of a look made: asked of its file of code, which is run once however often it is asked for,
    /// with no look made.
    /// </summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="file">The look's data file, by its path within the assets tree.</param>
    /// <param name="data">What that file gives.</param>
    /// <param name="name">The function's whole name, such as "draw_page".</param>
    /// <exception cref="ContentException">Its code cannot be read, or is not in its own folder.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">Its code cannot be run.</exception>
    internal static bool CodeGives(ContentLibrary content, string file, LookData data, string name)
    {
        if (CodeOf(file, data) is not { } code)
            return false;
        (ModThings mod, int module) = content.LoadCode(code, ModCodeFor.Looks);
        return mod.Code.Find(module, name) is not null;
    }

    /// <summary>Whether its code gives a function that answers a signal or a cue, found as it is opened.</summary>
    public bool Listens { get; private set; }

    /// <summary>
    /// Copies the picture beneath for the pen <paramref name="pen"/>, in a node named <paramref name="name"/>, at the depth named
    /// <paramref name="at"/>, the room's <paramref name="depth"/>, drawn there just before the pen would be among the look's own.
    /// </summary>
    /// <param name="pen">The pen's name in the look's data.</param>
    /// <param name="name">The name the node is given.</param>
    /// <param name="at">The depth's name.</param>
    /// <param name="depth">That depth as the room's (<see cref="RoomDepth"/>).</param>
    private BeneathCopy CopyBeneath(string pen, string name, string at, int depth)
    {
        AddChild(new BackBufferCopy { Name = name, CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = depth });
        return new BeneathCopy(pen, at, depth, GetChildCount() - 1);
    }

    /// <summary>
    /// A copy of the picture beneath made among the look's own pictures: the pen it is made for (for a named depth's, the first of
    /// the look's pens to read it), the depth it is made at, by name and as the room's, and where it is drawn among the look's own
    /// at that depth, by its place among them.
    /// </summary>
    /// <param name="Pen">The pen's name in the look's data.</param>
    /// <param name="At">The depth's name.</param>
    /// <param name="Depth">That depth as the room's (<see cref="RoomDepth"/>).</param>
    /// <param name="Order">Its place among the look's children, the first being 0.</param>
    internal readonly record struct BeneathCopy(string Pen, string At, int Depth, int Order);

    /// <summary>A pen that reads a named depth's copy of the picture beneath: its name, its own depth, by name and as the room's, where it is drawn among the look's own, and the copy it reads.</summary>
    /// <param name="Pen">The pen's name in the look's data.</param>
    /// <param name="At">Its own depth's name.</param>
    /// <param name="Depth">Its own depth as the room's (<see cref="RoomDepth"/>).</param>
    /// <param name="Order">Its place among the look's children, the first being 0.</param>
    /// <param name="Copy">The copy it reads.</param>
    internal readonly record struct BeneathRead(string Pen, string At, int Depth, int Order, BeneathCopy Copy);

    /// <summary>What <see cref="Copies"/> gives, added to as its pens are made.</summary>
    private readonly List<BeneathCopy> _copies = [];

    /// <summary>The pens that read each copy: it is made only in a frame one of them draws in (<see cref="SettleLook"/>).</summary>
    private readonly Dictionary<BeneathCopy, List<LookPen>> _readers = [];

    /// <summary>What <see cref="ReadsAt"/> gives, added to as its pens are made.</summary>
    private readonly List<BeneathRead> _readsAt = [];

    /// <summary>Each copy of the picture beneath its pens have made, in the order they are among its own.</summary>
    internal IReadOnlyList<BeneathCopy> Copies => _copies;

    /// <summary>Each pen of its that reads a named depth's copy of the picture beneath, in place of its own; none where none does.</summary>
    internal IReadOnlyList<BeneathRead> ReadsAt => _readsAt;

    /// <summary>Its data file, by its path.</summary>
    internal string File { get; }

    /// <summary>What <paramref name="make"/> makes of the value at <paramref name="at"/> of the look's data file <paramref name="file"/>, a failure of it said to be there.</summary>
    /// <typeparam name="T">What is made.</typeparam>
    /// <param name="file">The data file, by its path within the assets tree.</param>
    /// <param name="at">The value's place in the file, its names parted by "."; empty for the file as a whole.</param>
    /// <param name="make">Makes it, an <see cref="ArgumentException"/> saying what is wrong with the value.</param>
    /// <exception cref="ContentException">It cannot be made of the value.</exception>
    private static T WrongIn<T>(string file, string at, Func<T> make)
    {
        try
        {
            return make();
        }
        catch (ArgumentException wrong)
        {
            throw new ContentException(file, at.Length > 0 ? $"{at}: {wrong.Message}" : wrong.Message, wrong);
        }
    }

    /// <summary>Whether the display is as <paramref name="condition"/> asks of the look's data file <paramref name="file"/>.</summary>
    /// <param name="condition">The condition's name; one the game has not is an error.</param>
    /// <param name="file">The data file, by its path within the assets tree.</param>
    private bool Answered(string condition, string file) => WrongIn(file, $"display.{condition}", () => _session.Definition.DisplayShows(_session, condition));

    /// <summary>Its code; an error where it has none.</summary>
    private ModPart Code => _code ?? throw new InvalidOperationException("The look has no code.");

    /// <summary>Whether a pen or a pass of its reads where the room is solid (<see cref="LookSolid"/>).</summary>
    internal bool ReadsSolid => _data.Pens.Values.Any(pen => pen.ReadsSolid == true) || (_data.Passes?.Values.Any(pass => pass.ReadsSolid == true) ?? false);

    /// <summary>Whether a pass of its reads the room's tiles as they are drawn (<see cref="LookTiles"/>).</summary>
    internal bool ReadsTiles => _data.Passes?.Values.Any(pass => pass.ReadsTiles == true) ?? false;

    /// <summary>Whether it is shown as the display is now: each of its conditions of the display holds as its data says.</summary>
    public bool IsShown
    {
        get
        {
            foreach ((string condition, bool holds) in _display)
            {
                if (_session.Definition.DisplayShows(_session, condition) != holds)
                    return false;
            }

            return true;
        }
    }

    /// <summary>Plays one update of the look clock: its code is asked to step, and then its bits move, each by the room it was made in.</summary>
    /// <param name="terrain">The terrain of the room in play, which nothing here reads.</param>
    public void Step(Terrain terrain)
    {
        if (_code is not null)
            StepOnce();
        foreach (LookBits bits in _bits.Values)
            bits.Step();
        _stepsUndrawn++;
    }

    /// <summary>Tells its code of <paramref name="signal"/>, where it gives the function that answers it.</summary>
    /// <param name="signal">The signal or the cue, with the facts its kind of signal has.</param>
    public void Tell(LookSignal signal)
    {
        if (_code is null)
            return;
        if (signal.IsCue)
        {
            OnCue(signal.Name, signal.X, signal.Y, (ThingFacts?)signal.Facts);
            return;
        }

        switch (signal.Name)
        {
            case LookSignals.PlayerLanded:
                OnPlayerLanded(signal.X, signal.Y, (LandingFacts)signal.Facts!);
                break;
            case LookSignals.PlayerWallJumped:
                OnPlayerWallJumped(signal.X, signal.Y, (WallJumpFacts)signal.Facts!);
                break;
            case LookSignals.PlayerEnteredLiquid:
                OnPlayerEnteredLiquid(signal.X, signal.Y, (LiquidFacts)signal.Facts!);
                break;
            case LookSignals.PlayerLeftLiquid:
                OnPlayerLeftLiquid(signal.X, signal.Y, (LiquidFacts)signal.Facts!);
                break;
            case LookSignals.PlayerBurned:
                OnPlayerBurned(signal.X, signal.Y, (BurnFacts)signal.Facts!);
                break;
            case LookSignals.BlockBroke:
                OnBlockBroke(signal.X, signal.Y, (BreakFacts)signal.Facts!);
                break;
            case LookSignals.EnemyDied:
                OnEnemyDied(signal.X, signal.Y, (DeathFacts)signal.Facts!);
                break;
            case LookSignals.EnemyFrozen:
                OnEnemyFrozen(signal.X, signal.Y, (ThingFacts)signal.Facts!);
                break;
            case LookSignals.EnemyThawed:
                OnEnemyThawed(signal.X, signal.Y, (ThingFacts)signal.Facts!);
                break;
            case LookSignals.ItemTaken:
                OnItemTaken(signal.X, signal.Y, (ThingFacts)signal.Facts!);
                break;
            case LookSignals.DropMade:
                OnDropMade(signal.X, signal.Y, (DropFacts)signal.Facts!);
                break;
            case LookSignals.DropTaken:
                OnDropTaken(signal.X, signal.Y, (ThingFacts)signal.Facts!);
                break;
            case LookSignals.DropRanOut:
                OnDropRanOut(signal.X, signal.Y, (ThingFacts)signal.Facts!);
                break;
            default:
                throw new InvalidOperationException($"\"{signal.Name}\" is no signal a look is told.");
        }
    }

    /// <summary>Its code's function <paramref name="name"/>, as a function a look gives; none where it has no code, or no such function.</summary>
    /// <param name="name">The function's whole name, such as "draw_liquid".</param>
    public LookFunction? Gives(string name) => _code?.Find(name) is { } function ? new Given(this, function) : null;

    /// <summary>
    /// A function of its code's, called where the look system calls the functions looks give. A look's code that gives a
    /// <c>draw_</c> function counts as drawing whatever it is called for.
    /// </summary>
    /// <param name="look">The look whose code it is.</param>
    /// <param name="function">The function, as the code's part numbers it (<see cref="ModPart.Find"/>).</param>
    private sealed class Given(LiveLook look, int function) : LookFunction
    {
        /// <inheritdoc/>
        public override void Call(in LookCall call) => look.CallGiven(function, call);

        /// <inheritdoc/>
        public override bool Draws(IDrawnByLook thing) => true;
    }

    /// <summary>
    /// Calls its code's function <paramref name="function"/> in <paramref name="call"/>: given the thing it draws as a look sees
    /// it, what it loads in place of as a look sees it, or, where the place it loads in was given nothing a look sees, the name of
    /// the place; within it, <c>self:draw_base()</c> has the next giver down do its part.
    /// </summary>
    /// <param name="function">The function, as the code's part numbers it (<see cref="ModPart.Find"/>).</param>
    /// <param name="call">What it is called for, and the way to the next giver down.</param>
    private void CallGiven(int function, in LookCall call)
    {
        Engine.Scripting.ModValue given = call.Thing is { } thing ? Code.Things.HandleOf(thing.Seen)
            : call.Seen is { } seen ? Code.Things.HandleOf(seen)
            : Engine.Scripting.ModValue.Of(call.Place ?? throw new InvalidOperationException("A function was called for no thing, no place and nothing made in play."));
        LookCall? before = _call;
        _call = call;
        try
        {
            Code.Call(function, [given]);
        }
        finally
        {
            _call = before;
        }
    }

    /// <summary>
    /// The frame is settled: shown, the picture beneath is copied only for the pens that draw in it, and each pen's lights not
    /// asked for in it, by its code's drawing or by a function it gives in the game's place, fade or go out; not shown as
    /// the display is now, nothing of it is drawn.
    /// </summary>
    /// <param name="shown">Whether it is shown as the display was as the frame began.</param>
    public void SettleLook(bool shown)
    {
        if (shown)
        {
            foreach (LookPen pen in _pens.Values)
                pen.Settle();

            // Copying the picture beneath is the display's every pixel again, so a frame no pen reads it in does without.
            foreach ((BeneathCopy copy, List<LookPen> readers) in _readers)
            {
                var node = GetChild<BackBufferCopy>(copy.Order);
                bool read = readers.Exists(static pen => pen.Draws);
                if (node.Visible != read)
                    node.Visible = read;
            }
        }

        if (Visible != shown)
            Visible = shown;
    }

    /// <summary>
    /// Draws it for a frame about to be shown: each pen begins again, covering what its data says, given what
    /// <paramref name="frame"/> holds, and its code is asked to draw.
    /// </summary>
    /// <param name="frame">What every look of the room is given; a look of the HUD goes by the display's own size in place of its view and room.</param>
    /// <exception cref="ContentException">A pass asks for what it cannot be handed in this room, as the room's tiles where their pictures lie on too many pages (<see cref="LookTiles.MostPages"/>).</exception>
    public void DrawLook(in LookFrame frame)
    {
        LookPen.Inputs inputs = frame.Inputs;
        Rect2 view = frame.View, room = frame.Room;
        // A look of the HUD is drawn in the HUD's pixels, and all there is of them is the display.
        if (_stage is not null)
        {
            view = room = _stage.Begin();
            inputs = inputs with { View = new Vector4(view.Position.X, view.Position.Y, view.Size.X, view.Size.Y) };
        }

        // Its passes are drawn anew where play has moved on since they were last drawn, before its pens read them, in the order
        // its data gives them.
        if (_stepsUndrawn > 0)
        {
            bool grew = false;
            foreach ((string name, LookPass pass) in _passes)
            {
                try
                {
                    pass.Advance(_stepsUndrawn, pass.Covers == PenCovers.View ? view : room, inputs, frame.Solid, frame.Tiles, _passes);
                }
                catch (ArgumentException wrong)
                {
                    // As what a pass's data gives wrongly is as it is made (WrongIn), what it cannot be drawn from is said to be the mod's.
                    throw new ContentException(File, $"passes.{name}: {wrong.Message}", wrong);
                }

                grew |= pass.Grew;
            }

            if (grew)
                ComeInAgain();
            _stepsUndrawn = 0;
        }

        foreach (LookPen pen in _pens.Values)
            pen.Begin(pen.Covers switch { PenCovers.View => view, PenCovers.Room => room, null => null, _ => throw new InvalidOperationException($"A pen covers nothing as {pen.Covers}.") }, inputs, _passes, _session.PlayedUpdates, frame.Solid);
        if (_code is not null)
        {
            if (_stage?.Page is { } page)
                DrawPage(page with { View = new LookRect(view.Position.X, view.Position.Y, view.Size.X, view.Size.Y) });
            else if (_stage?.Map is { } map)
                DrawMap(map);
            else
                DrawFrame();
        }

        foreach (LookPen pen in _pens.Values)
            pen.End();
        foreach (LookBits bits in _bits.Values)
            bits.QueueRedraw();
    }

    /// <summary>
    /// Its passes come into the tree again in its data's order, a pass having made pictures that came into it after those of the
    /// passes after it: Godot draws a frame's pictures in the order they came into the tree.
    /// </summary>
    private void ComeInAgain()
    {
        foreach (LookPass pass in _passes.Values)
            RemoveChild(pass);
        foreach (LookPass pass in _passes.Values)
            AddChild(pass);
    }

    /// <summary>A cue the game, or a mod's code that plays, has shown (<see cref="World.Room.Shows(string, Engine.Shared.PixelPosition)"/>), told after the update it was shown in.</summary>
    /// <param name="cue">The cue's name.</param>
    /// <param name="x">How far across the room it was shown.</param>
    /// <param name="y">How far down the room it was shown.</param>
    /// <param name="thing">The thing it was shown of, as it was then; nil for a cue shown of nothing.</param>
    [AsksMods("on_cue")]
    private partial void OnCue(string cue, double x, double y, ThingFacts? thing);

    /// <summary>The player came down onto the ground, told after the update it happened in.</summary>
    /// <param name="x">How far across the room their feet are.</param>
    /// <param name="y">How far down the room their feet are.</param>
    /// <param name="landing">How fast they came down.</param>
    [AsksMods("on_player_landed")]
    private partial void OnPlayerLanded(double x, double y, LandingFacts landing);

    /// <summary>The player jumped off a wall, told after the update it happened in.</summary>
    /// <param name="x">How far across the room the side of their body against the wall is.</param>
    /// <param name="y">How far down the room their feet are.</param>
    /// <param name="jump">Their body as they jumped.</param>
    [AsksMods("on_player_wall_jumped")]
    private partial void OnPlayerWallJumped(double x, double y, WallJumpFacts jump);

    /// <summary>The player's feet went into the room's liquid, told after the update it happened in.</summary>
    /// <param name="x">How far across the room they crossed its surface.</param>
    /// <param name="y">How far down the room its surface is.</param>
    /// <param name="liquid">The liquid's kind.</param>
    [AsksMods("on_player_entered_liquid")]
    private partial void OnPlayerEnteredLiquid(double x, double y, LiquidFacts liquid);

    /// <summary>The player's feet came out of the room's liquid, told after the update it happened in.</summary>
    /// <param name="x">How far across the room they crossed its surface.</param>
    /// <param name="y">How far down the room its surface is.</param>
    /// <param name="liquid">The liquid's kind.</param>
    [AsksMods("on_player_left_liquid")]
    private partial void OnPlayerLeftLiquid(double x, double y, LiquidFacts liquid);

    /// <summary>The room hurt the player by its heat or its liquid, told after each update it does.</summary>
    /// <param name="x">How far across the room the middle of their body is.</param>
    /// <param name="y">How far down the room the middle of their body is.</param>
    /// <param name="burn">What of the room hurt them.</param>
    [AsksMods("on_player_burned")]
    private partial void OnPlayerBurned(double x, double y, BurnFacts burn);

    /// <summary>A block of the room's terrain broke, told after the update it broke in, once for each of its tiles.</summary>
    /// <param name="x">How far across the room the middle of the tile is.</param>
    /// <param name="y">How far down the room the middle of the tile is.</param>
    /// <param name="breaking">The picture the tile stood in and its colours, and the kinds of the hit that broke it.</param>
    [AsksMods("on_block_broke")]
    private partial void OnBlockBroke(double x, double y, BreakFacts breaking);

    /// <summary>An enemy died, told after the update it died in.</summary>
    /// <param name="x">How far across the room it stood.</param>
    /// <param name="y">How far down the room it stood.</param>
    /// <param name="death">Its body, its definition and the death its remains play.</param>
    [AsksMods("on_enemy_died")]
    private partial void OnEnemyDied(double x, double y, DeathFacts death);

    /// <summary>An enemy was frozen, told after the update it happened in.</summary>
    /// <param name="x">How far across the room it stands.</param>
    /// <param name="y">How far down the room it stands.</param>
    /// <param name="enemy">Its body and colours as it was frozen.</param>
    [AsksMods("on_enemy_frozen")]
    private partial void OnEnemyFrozen(double x, double y, ThingFacts enemy);

    /// <summary>An enemy thawed and lives on, told after the update it happened in.</summary>
    /// <param name="x">How far across the room it stands.</param>
    /// <param name="y">How far down the room it stands.</param>
    /// <param name="enemy">Its body and colours as it thawed.</param>
    [AsksMods("on_enemy_thawed")]
    private partial void OnEnemyThawed(double x, double y, ThingFacts enemy);

    /// <summary>An item the player took has left the room, its message closed, told after the update it left in.</summary>
    /// <param name="x">How far across the room the middle of it lay.</param>
    /// <param name="y">How far down the room the middle of it lay.</param>
    /// <param name="item">What of the room it took up, and its colours, as it lay.</param>
    [AsksMods("on_item_taken")]
    private partial void OnItemTaken(double x, double y, ThingFacts item);

    /// <summary>A drop was left in the room, told after the update it was left in.</summary>
    /// <param name="x">How far across the room the middle of what it takes up is.</param>
    /// <param name="y">How far down the room the middle of what it takes up is.</param>
    /// <param name="made">The drop, and the enemy it came from.</param>
    [AsksMods("on_drop_made")]
    private partial void OnDropMade(double x, double y, DropFacts made);

    /// <summary>The player took a drop, told after the update they took it in.</summary>
    /// <param name="x">How far across the room the middle of it lay.</param>
    /// <param name="y">How far down the room the middle of it lay.</param>
    /// <param name="drop">What of the room it took up, and its colours, as it lay.</param>
    [AsksMods("on_drop_taken")]
    private partial void OnDropTaken(double x, double y, ThingFacts drop);

    /// <summary>A drop's time ran out, untaken, told after the update it ran out in.</summary>
    /// <param name="x">How far across the room the middle of it lay.</param>
    /// <param name="y">How far down the room the middle of it lay.</param>
    /// <param name="drop">What of the room it took up, and its colours, as it lay.</param>
    [AsksMods("on_drop_ran_out")]
    private partial void OnDropRanOut(double x, double y, ThingFacts drop);

    /// <summary>
    /// Within a function <c>draw_&lt;name&gt;</c> or <c>load_&lt;name&gt;</c>, has the next one down do its part: a lower mod's
    /// look of the same function, or the game's own, and under them all the thing's own picture, or the game's own thing only
    /// looked at made in its place.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is called within no such function.</exception>
    [ForMods]
    private void DrawBase() => (_call ?? throw new InvalidOperationException("draw_base is called only within a draw_ or load_ function, which takes the place of the next one down.")).Base();

    /// <summary>
    /// Within a function <c>draw_&lt;name&gt;</c>, whether <c>draw_base</c> would have a look beneath draw the thing in the game's
    /// place, a lower mod's look of the same function or the game's own, rather than the thing draw its own picture; nothing is
    /// drawn in asking.
    /// </summary>
    /// <returns>Whether a look beneath draws it.</returns>
    /// <exception cref="InvalidOperationException">It is called within no <c>draw_</c> function.</exception>
    [ForMods]
    private bool BaseDraws() => (_call ?? throw new InvalidOperationException("base_draws is called only within a draw_ function, which takes the place of the next one down.")).BaseDraws();

    /// <summary>The pictures drawn again from their keys so far, by the keys' text, each read once.</summary>
    private readonly Dictionary<string, SeenPicture.PictureKey> _keys = new(StringComparer.Ordinal);

    /// <summary>
    /// The picture a seen picture's key names (#5929), drawn again from this game's assets with its top left pixel at
    /// <paramref name="x"/>, <paramref name="y"/> in the room, as a picture another player's game showed is: a pen draws it as it
    /// draws any seen picture (<c>pen:picture_seen</c>).
    /// </summary>
    /// <param name="key">The seen picture's key.</param>
    /// <param name="x">How far across the room its left edge is drawn.</param>
    /// <param name="y">How far down the room its top edge is drawn.</param>
    /// <returns>The picture.</returns>
    [ForMods]
    private SeenPicture PictureOf(string key, int x, int y)
    {
        if (!_keys.TryGetValue(key, out SeenPicture.PictureKey? read))
            _keys[key] = read = SeenPicture.PictureKey.Read(key);
        return SeenPicture.FromKey(((World.Room)Room.Seen).Content, read, x, y);
    }

    /// <summary>What the mod's online code or one of its looks shares under <paramref name="key"/> (#5927); none for nothing.</summary>
    /// <param name="key">The key.</param>
    /// <returns>What is shared.</returns>
    [ForMods]
    private string? Shared(string key) => SharedHere.GetValueOrDefault(key);

    /// <summary>
    /// Shares <paramref name="value"/> under <paramref name="key"/> with the mod's online code and its other looks (#5927), as what
    /// the look sees is shared for the online code to send.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="value">What is shared; none to share nothing under it.</param>
    [ForMods]
    private void Share(string key, string? value)
    {
        if (value is null)
            SharedHere.Remove(key);
        else
            SharedHere[key] = value;
    }

    /// <summary>What the look's mod shares between its online code and its looks, found by the folder its files are laid from.</summary>
    private Dictionary<string, string> SharedHere => _session.Online.SharedBy(_session.Mods,
        _session.Content.LaidFolderOf(_folder + LookFile.Name) ?? throw new InvalidOperationException("The look is laid from no mod's folder."));

    /// <summary>The look's pass of the name its data gives it.</summary>
    /// <param name="name">The pass's name in the look's data.</param>
    /// <returns>The pass.</returns>
    /// <exception cref="ArgumentException">It has no pass of the name.</exception>
    [ForMods]
    private LookPass Pass(string name) => _passes.TryGetValue(name, out LookPass? pass) ? pass : throw new ArgumentException($"The look has no pass \"{name}\".");

    /// <summary>Throws a bit of one of the look's kinds of bit, <c>bits/&lt;kind&gt;.json</c> in its folder, which the engine moves from then on.</summary>
    /// <param name="kind">The kind, by its file's name in the look's <c>bits</c> folder, without ".json".</param>
    /// <param name="x">How far across the room it is thrown from.</param>
    /// <param name="y">How far down the room it is thrown from.</param>
    /// <param name="speedX">How fast it moves across, in pixels an update; right is more.</param>
    /// <param name="speedY">How fast it moves down, in pixels an update; down is more.</param>
    /// <param name="own">What this bit has of its own in place of its kind's: its colours, size, life, wait and sway, and a tag to take it back by; nil for all as its kind has them.</param>
    /// <exception cref="ArgumentException">The kind cannot be read as a kind of bit.</exception>
    [ForMods]
    private void Throw(string kind, double x, double y, double speedX = 0, double speedY = 0, BitThrow? own = null)
    {
        if (_stage is not null || _message is not null)
            throw new InvalidOperationException("A look of the HUD or of a message throws no bits: they move in a room.");
        if (!_bits.TryGetValue(kind, out LookBits? bits))
        {
            string file = $"{_folder}bits/{kind}.json";
            bits = WrongIn(file, "", () => new LookBits(_session.Content.Data<BitKindData>(file), (World.Room)_seen!.Seen) { Name = "Bits_" + kind });
            AddChild(bits);
            _bits[kind] = bits;
        }

        // Where in its sway it begins is the look's own chance, drawn only for a bit that sways.
        bits.Throw(new Vector2((float)x, (float)y), new Vector2((float)speedX, (float)speedY), own, own?.Sway is > 0 ? (float)_chance.Next() : 0);
    }

    /// <summary>
    /// Takes back every bit the look threw with a tag that has been thrown and is not gone, of whatever kind, resting or
    /// flying: they are gone from the engine's bits from now, for the look to draw on as something else.
    /// </summary>
    /// <param name="tag">The tag they were thrown with (<c>throw</c>'s <c>tag</c>).</param>
    /// <returns>Where each lay and its colour, kind by kind in the order each kind was first thrown, and each kind's in the order they were thrown; none where none is left.</returns>
    [ForMods]
    private IReadOnlyList<BitTaken> TakeBack(string tag)
    {
        var taken = new List<BitTaken>();
        foreach (LookBits bits in _bits.Values)
            bits.TakeBack(tag, taken);
        return taken;
    }

    /// <summary>
    /// Makes a picture of the look's own from colours its code worked out, which its pens draw (<c>pen:picture_made</c>) and
    /// their shaders read as any picture they draw, a texel a pixel: so many numbers a shader works from, put once into its
    /// channels. It is written once, now, and goes with the look.
    /// </summary>
    /// <param name="width">How many pixels across it is.</param>
    /// <param name="height">How many pixels down it is.</param>
    /// <param name="pixels">The colour of each of its pixels, row by row from its top, each wholly drawn; each channel is held as one of a picture's 256 steps.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="ArgumentException">It is less than a pixel across or down, a channel is outside 0 to 1, or it is given other than a colour for each of its pixels.</exception>
    [ForMods]
    private LookPicture MakePicture(int width, int height, IReadOnlyList<LookColour> pixels)
    {
        LookPicture made = LookPicture.Of(width, height, pixels);
        _pictures.Add(made);
        return made;
    }

    /// <summary>
    /// One update of the look clock has been played: what moves, moves. Called once for each, after the update. For a look of a message, one update of the
    /// message has passed, from the band's first showing until it is gone, the look clock standing while play is held under it.
    /// </summary>
    [AsksMods("step")]
    private partial void StepOnce();

    /// <summary>
    /// A frame is about to be shown: what the look's pens draw is drawn, once for the frame. Each pen has begun again by now, holding nothing but what it covers.
    /// For a look of a message, its words are about to be drawn, which is not each frame.
    /// </summary>
    [AsksMods("draw")]
    private partial void DrawFrame();

    /// <summary>
    /// For a look of the HUD, a frame is about to be shown of a page of words the game shows in the style of the HUD, and it draws it,
    /// on pens of its own for the page; the HUD's <c>step</c> and <c>draw</c> are not called for it. Left out, the game shows its
    /// pages as with its own styles.
    /// </summary>
    /// <param name="page">The page, as it is now.</param>
    [AsksMods("draw_page")]
    private partial void DrawPage(HudPage page);

    /// <summary>For a look of the pause screen's map page, a frame of the page is about to be shown, and it draws over the map, as marks of places on it (#5932).</summary>
    /// <param name="map">The map, as it lies now.</param>
    [AsksMods("draw_map")]
    private partial void DrawMap(SeenPauseMap map);

    /// <summary>
    /// Has a sound heard from its start, in place of any the look played before it that still sounds, at the volume the player set for
    /// sounds: on a channel of the look's own, apart from every sound the game asks for. Nothing of play waits on it or is changed by
    /// it, and it stays on while play is held to the game's own. What still sounds of it stops as the look goes.
    /// </summary>
    /// <param name="sound">The sound, one of the game's or of the mod's own, by its name: its file is <c>sounds/</c>, the name, and <c>.ogg</c>.</param>
    /// <param name="gain">How many times as loud as it is it is heard.</param>
    [ForMods]
    private void PlaySound(string sound, double gain = 1)
    {
        _session.Sounds.PlayMade(SoundChannel, _session.Content.LoadSound($"{_session.Definition.SoundFolder}/{sound}.ogg"), gain: (float)gain);
        _sounded = true;
    }

    /// <summary>The channel its sounds are heard on, its own.</summary>
    private string SoundChannel => "look:" + File;

    /// <summary>Whether it has had a sound heard.</summary>
    private bool _sounded;

    /// <summary>The look's pen of the name its data gives it.</summary>
    /// <param name="name">The pen's name in the look's data.</param>
    /// <returns>The pen.</returns>
    /// <exception cref="ArgumentException">It has no pen of the name.</exception>
    [ForMods]
    private LookPen Pen(string name) => _pens.TryGetValue(name, out LookPen? pen) ? pen : throw new ArgumentException($"The look has no pen \"{name}\".");

    /// <summary>The room it is shown in.</summary>
    /// <exception cref="InvalidOperationException">It draws a page, which is in no room.</exception>
    [ForMods]
    private SeenRoom Room => _seen ?? throw new InvalidOperationException("A page is drawn in no room.");

    /// <summary>What the HUD shows, for a look of the HUD.</summary>
    /// <exception cref="InvalidOperationException">It is no look of the HUD.</exception>
    [ForMods]
    private Engine.Scripting.ModValue Hud => (_stage?.Hud ?? throw new InvalidOperationException("The look is not shown with the HUD.")).FactsFor(Code.Things);

    /// <summary>The message it is shown with, for a look of a message.</summary>
    /// <exception cref="InvalidOperationException">It is no look of a message.</exception>
    [ForMods]
    private SeenMessage Message => (_message ?? throw new InvalidOperationException("The look is not shown with a message.")).Message;

    /// <summary>For a look of a message, has the message's words drawn again once this update's <c>step</c> is over: they are drawn anew only as this asks, and as the answer chosen moves.</summary>
    /// <exception cref="InvalidOperationException">It is no look of a message.</exception>
    [ForMods]
    private void Redraw() => (_message ?? throw new InvalidOperationException("The look is not shown with a message, whose words redraw has drawn again.")).AskToDraw();

    /// <summary>
    /// For a look of a message, within <c>draw_message_words</c>, says how far across what it draws of one of the message's lines
    /// reaches, where that is past the line's own end: the band, which shows each line no further than it reaches, shows it so far, as it
    /// is typed and after, and is dark under it. It holds until the words are drawn again. How long the line takes to be typed is as it was.
    /// </summary>
    /// <param name="line">The line, by its place among the message's lines, the first being 1.</param>
    /// <param name="right">How far across the standard screen it reaches, as the line's own place is told.</param>
    /// <exception cref="InvalidOperationException">It is no look of a message, or is not drawing the message's words.</exception>
    /// <exception cref="ArgumentException">The message has no such line.</exception>
    [ForMods]
    private void Reaches(int line, double right)
    {
        MessageLooks message = _message ?? throw new InvalidOperationException("The look is not shown with a message, of whose lines reaches tells.");
        if (_call is null)
            throw new InvalidOperationException("reaches is called only within draw_message_words, of the words as they are drawn.");
        message.Reaches(line - 1, right);
    }

    /// <summary>
    /// Has a piece of music heard once from its start, over play's own, which goes on much quieter and comes back as the piece ends, at the
    /// volume the player set for music. One is heard at a time: it is in place of any a look played before it. Nothing of play waits on it
    /// or is changed by it, and TAS SYNC leaves it on. It stops as the look goes, and where play's music changes, as for a boss or an item's
    /// fanfare.
    /// </summary>
    /// <param name="music">The piece, [one of the game's](names.md#music) or of the mod's own, by its name: its file is <c>music/</c>, the name, and <c>.ogg</c>, or [<c>.notes.json</c>](world.md#musicnotesdata) for one written as its notes, or a player's own track of it.</param>
    /// <param name="gain">How many times as loud as it is it is heard.</param>
    [ForMods]
    private void PlayMusic(string music, double gain = 1)
    {
        _music = _session.Content.LoadMusic($"{_session.Definition.MusicFolder}/{music}.ogg", loops: false);
        _session.Sounds.PlayOverMusic(MusicChannel, _music, (float)gain);
    }

    /// <summary>The channel its music is heard on, its own.</summary>
    private string MusicChannel => "look_music:" + File;

    /// <summary>The music it last had heard; null while it has had none.</summary>
    private AudioStream? _music;

    /// <summary>Some of the game's words, or of the mod's own from its <c>languages</c> folder, in the player's language.</summary>
    /// <param name="name">The words, by their name.</param>
    /// <returns>The words.</returns>
    [ForMods]
    private string Words(string name) => _session.Text.Get(name);

    /// <summary>How wide words are in one of the game's letterings, in pixels.</summary>
    /// <param name="text">The words, as they are to be written.</param>
    /// <param name="lettering">The lettering, by its data file, as <c>pen:words</c> takes it.</param>
    /// <returns>Their width.</returns>
    [ForMods]
    private int WidthOf(string text, string lettering) => LetteringOf(lettering).WidthOf(text);

    /// <summary>The letterings of the game's its code has written or measured words in, each read once.</summary>
    private readonly Dictionary<string, LetterFont> _letterings = new(StringComparer.Ordinal);

    /// <summary>The lettering whose data file is at <paramref name="file"/>.</summary>
    /// <param name="file">The lettering's data file, by its path within the assets tree.</param>
    private LetterFont LetteringOf(string file)
    {
        if (!_letterings.TryGetValue(file, out LetterFont? lettering))
            _letterings[file] = lettering = LetterFont.Read(_session.Content, file);
        return lettering;
    }

    /// <summary>The look clock, in seconds: what the shaders are given as <c>game_time</c>. It holds while play is held.</summary>
    [ForMods]
    private double Time => _session.PlaySeconds;

    /// <summary>The look clock, in the updates of play counted since the game began, which never comes round to nought.</summary>
    [ForMods]
    private long Updates => _session.PlayedUpdates;

    /// <summary>A number of the look's own chance, which is never play's, from 0 to just under 1.</summary>
    /// <returns>The number.</returns>
    [ForMods]
    private double Random() => _chance.Next();

    /// <summary>A whole number of the look's own chance, which is never play's, from 0 to just under <paramref name="bound"/>.</summary>
    /// <param name="bound">One more than the most it may be.</param>
    /// <returns>The number.</returns>
    [ForMods]
    private int RandomBelow(int bound) => _chance.Below(bound);

    /// <summary>Whether the display is as one of [the display's conditions](names.md#display-conditions) says.</summary>
    /// <param name="condition">The condition, by its name.</param>
    /// <returns>Whether it holds.</returns>
    [ForMods]
    private bool Shows(string condition) => _session.Definition.DisplayShows(_session, condition);

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        base._ExitTree();
        if (_sounded)
            _session.Sounds.StopMade(SoundChannel);
        if (_music is not null)
            _session.Sounds.StopOverMusic(_music);
        _code?.LetGo();
        _code = null;
        _pictures.Clear();
    }
}
