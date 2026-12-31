using Engine.Content;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// The looks of a room (#5311), whatever their behaviour is written in (<see cref="ILook"/>): the looks of the mods laid over
/// the assets that are looks of the room (<see cref="LiveLook"/>), made as the room is entered and gone with it, and the game's
/// own looks the room holds, which join as they enter it. The session has them step once for each update of the look clock,
/// after the update has been played (<see cref="Core.GameSession.Step(Input.GameInput)"/>), never within one, and draw once for each frame shown (<see cref="Core.GameSession.DrawLooks"/>), none where nothing is drawn. Every room
/// set up has them, made as it is set up and so never added to the room while it is busy; while they hold no look, nothing
/// of this is done, and while they hold only the game's own, what a mod's look is given is not worked out.
/// </summary>
/// <remarks>
/// One of a look's functions is called within an update of play: <c>load_&lt;name&gt;</c>, as the thing it takes the place of
/// would be made, as a room is set up and, for a thing the game makes in play, as the game makes it (<see cref="Load{T}(string, T, Func{T, object}, Action{T})"/>). What it
/// is handed is read-only and its chance its own, as ever, so nothing of play follows it; but a failure of it ends the update
/// where the thing was being made, and play with it (<see cref="Core.GameSession.Step(Input.GameInput)"/>). So the game asks
/// for it where its own code makes the thing, as a shot is launched, and not as Godot has a node of it ready (<c>_Ready</c>):
/// no failure passes out of Godot's own calls.
/// <para>
/// A look takes the place of something the game draws by a function it gives (<see cref="ILook.Gives"/>):
/// <c>load_&lt;name&gt;</c> for a thing the room places that is only looked at (<see cref="IOnlyLook"/>), which exists exactly
/// while no look shown gives that function, and <c>draw_&lt;name&gt;</c> for a thing play needs (<see cref="IDrawnByLook"/>).
/// Which looks give each function is found once, ranked, the game's own last (<see cref="LookChain"/>); which of them is called
/// is settled each frame by which are shown; each has the next one down do its part where it asks. There is no list in data
/// of what is taken over. What the host does each frame and update makes nothing new. A look that joins or leaves is taken into
/// what the host goes through, or out of it, and the rest of it stays as it is; the room's things are looked through again only
/// where that look is the first to give a function that draws one, or was the last.
/// </para>
/// </remarks>
public sealed partial class LookHost : Node2D
{
    /// <summary>The room they are the looks of.</summary>
    private readonly Room _room;

    /// <summary>The room's looks: the mods' and the game's own.</summary>
    private readonly List<ILook> _looks = [];

    /// <summary>What the looks are told happened in the update being played, in order, to be told after it.</summary>
    private readonly List<LookSignal> _heard = [];

    /// <summary>The looks that take part in each of the looks' contracts, and the chains of the functions given, by the functions' names.</summary>
    private readonly List<ISteppedLook> _stepped = [];

    /// <summary>The looks that draw, in the order they are drawn.</summary>
    private readonly List<IDrawnLook> _drawn = [];

    /// <summary>Whether each of <see cref="_drawn"/> is shown this frame, asked once a frame.</summary>
    private readonly List<bool> _shown = [];

    /// <summary>The looks that are told signals and cues.</summary>
    private readonly List<IToldLook> _told = [];

    /// <summary>The chains found so far (<see cref="ChainOf"/>), by their functions' whole names: those that draw things play needs, and those that load in the room's places.</summary>
    private readonly Dictionary<string, LookChain> _chains = new(StringComparer.Ordinal);

    /// <summary>The things play needs that some look draws in the game's place, each with the chain of the function that draws it.</summary>
    private List<(IDrawnByLook Thing, LookChain Chain)> _drawable = [];

    /// <summary>The chains of the <c>draw_</c> functions of things play needs made in play, by the data files they are made from, each found once.</summary>
    private readonly Dictionary<string, LookChain> _drawnByFile = new(StringComparer.Ordinal);

    /// <summary>The things play needs made in play that some look draws (<see cref="JoinDrawn(IDrawnByLook, string)"/>), each with the data file it was made from, until each goes.</summary>
    private readonly List<(IDrawnByLook Thing, string File)> _drawnInPlay = [];

    /// <summary>The places of things only looked at, each with the chain of its <c>load_</c> function and the look that has it now (none for the game's own thing).</summary>
    private PlaceState[] _places = [];

    /// <summary>The looks that have joined the room's looks, or left them, since the host last took them in or out, in order.</summary>
    private readonly List<(ILook Look, bool Joins)> _changes = [];

    /// <summary>Whether the room's things a look draws in the game's place have been found.</summary>
    private bool _drawableFound;

    /// <summary>Where the room is solid, for the pens and passes of its looks that read it; none where none of them asks for it.</summary>
    private readonly LookSolid? _solid;

    /// <summary>The room's tiles and the picture behind it as they are drawn, for the passes of its looks that read them; none where none of them asks for them.</summary>
    private readonly LookTiles? _tiles;

    /// <summary>The room as its looks see it, the same for all of them.</summary>
    private readonly SeenRoom _seen;

    /// <summary>The looks of a room, the mods' looks of it taken in and nothing of the game's own yet.</summary>
    /// <param name="room">The room, which they are not put in here.</param>
    /// <param name="seen">The room as all its looks see it.</param>
    /// <param name="looks">The mods' looks of it, in the order they are drawn.</param>
    private LookHost(Room room, SeenRoom seen, List<LiveLook> looks)
    {
        _room = room;
        _seen = seen;
        Name = "Looks";
        foreach (LiveLook look in looks)
        {
            AddChild(look);
            TakeIn(look);
        }

        if (looks.Exists(static look => look.ReadsAt.Count > 0))
        {
            _copying = [.. looks];
            _copyingShown = new bool[_copying.Length];
        }

        if (looks.Exists(look => look.ReadsSolid))
            AddChild(_solid = new LookSolid(room));
        if (looks.Exists(look => look.ReadsTiles))
            AddChild(_tiles = new LookTiles(room));
    }

    /// <summary>
    /// The looks of <paramref name="room"/>, put in it as it is set up: the mods' looks of it are made; the game's own looks it
    /// holds join as it is set up (<see cref="Begin"/>), or as they come into it after.
    /// </summary>
    /// <param name="room">The room, being set up.</param>
    /// <exception cref="ContentException">A look's data, a pen's shader or its code cannot be read.</exception>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code cannot be run.</exception>
    public static LookHost Of(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        ContentLibrary content = room.PlainContent;
        var seen = new SeenRoom(room);
        var looks = new List<LiveLook>();
        List<(string File, LookData Data)>? ofMessages = null;
        try
        {
            foreach (string file in LookFile.In(content))
            {
                LookData data = content.Data<LookData>(file);
                if (data.Of == LookOf.Message)
                    (ofMessages ??= []).Add((file, data));
                else if (IsOf(data, room))
                    looks.Add(LiveLook.Of(room, file, data, seen));
            }
        }
        catch
        {
            foreach (LiveLook made in looks)
                made.Free();
            throw;
        }

        var host = new LookHost(room, seen, looks) { _ofMessages = ofMessages, _ofMessagesAt = content.Layings };
        room.AddChild(host);
        return host;
    }

    /// <summary>The mods' looks of a message, found as the room's own were, and the laying of the assets they were found at; none where no mod gives one.</summary>
    private List<(string File, LookData Data)>? _ofMessages;
    private int _ofMessagesAt;

    /// <summary>
    /// The mods' looks of a message, each by its data file, with its data, which are made with each message shown on a band while
    /// the room is in play (<see cref="MessageLooks"/>); none where no mod gives one. Looked for again only where the mods have been laid
    /// anew since, as one is set aside.
    /// </summary>
    internal IReadOnlyList<(string File, LookData Data)>? OfMessages
    {
        get
        {
            ContentLibrary content = _room.PlainContent;
            if (_ofMessagesAt != content.Layings)
            {
                List<(string File, LookData Data)> found = [.. LookFile.In(content).Select(file => (file, content.Data<LookData>(file))).Where(static look => look.Item2.Of == LookOf.Message)];
                (_ofMessages, _ofMessagesAt) = (found.Count > 0 ? found : null, content.Layings);
            }

            return _ofMessages;
        }
    }

    /// <summary>Whether the look <paramref name="data"/> gives is a look of <paramref name="room"/>.</summary>
    /// <param name="data">What the look's data file gives: the rooms and areas it names, each none for all of them.</param>
    /// <param name="room">The room asked after, known by its scene and its area.</param>
    private static bool IsOf(LookData data, Room room) => data.Of switch
    {
        LookOf.Rooms => (data.Rooms is null || data.Rooms.Contains(room.Scene, StringComparer.Ordinal))
            && (data.Areas is null || data.Areas.Contains(room.Area, StringComparer.Ordinal)),
        // A look of the HUD joins the looks of whichever room is in play, as its style is chosen (HudStage), and so does one of the screen, always.
        LookOf.Hud or LookOf.Screen or LookOf.PauseMap => false,
        _ => throw new InvalidOperationException($"A look of {data.Of} is not shown in a room."),
    };

    /// <summary>
    /// Begins the looks once the room is set up: the game's own looks the room holds join, the things only looked at that a
    /// look may take the place of are made, or the looks shown take their places, and the things play needs that a look draws
    /// are found.
    /// </summary>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    internal void Begin()
    {
        HasBegun = true;
        // Made before what stands in the room, it is put after all of it, so that its pens are drawn over what lies at
        // their depths.
        _room.MoveChild(this, -1);
        foreach (ILook own in _room.OwnLooks)
            Join(own);

        // A thing no look may take the place of was made as the room's things entered, and is settled.
        _places = [.. _room.OnlyLooks.Select(place => new PlaceState(place, ChainOf("load_" + place.LookName)) { Settled = place.Made is not null })];
        Settle();
        CheckCopies();
    }

    /// <summary>
    /// Whether a look of a mod's, shown now or not, gives <c>load_</c> and <paramref name="lookName"/>, so that it may take the
    /// place of the thing only looked at of that name: asked as the room's things enter, before the looks begin.
    /// </summary>
    /// <param name="lookName">The thing's name to looks (<see cref="IOnlyLook"/>), without "load_".</param>
    internal bool MayTake(string lookName) => _looks.Exists(look => look.Gives("load_" + lookName) is not null);

    /// <summary>Whether the looks have begun (<see cref="Begin"/>): from then a look of the game's own coming into the room joins at once.</summary>
    internal bool HasBegun { get; private set; }

    /// <summary>A look of the game's own joins the room's looks, as it comes into the room (<see cref="Room.JoinLook"/>).</summary>
    /// <param name="look">The look, taken in as the looks are next gone through (<see cref="Refresh"/>).</param>
    internal void Join(ILook look) => _changes.Add((look, true));

    /// <summary>A look of the game's own leaves the room's looks, as it goes out of the room (<see cref="Room.LeaveLook"/>).</summary>
    /// <param name="look">The look, let go of as the looks are next gone through (<see cref="Refresh"/>).</param>
    internal void Leave(ILook look) => _changes.Add((look, false));

    /// <summary>Takes in the looks that have joined since it was last asked, and lets go of those that have left.</summary>
    private void Refresh()
    {
        if (_changes.Count == 0 && _drawableFound)
            return;
        bool found = _drawableFound;
        foreach ((ILook look, bool joins) in _changes)
            found &= !(joins ? TakeIn(look) : LetGo(look));
        _changes.Clear();
        if (found)
            return;
        _drawableFound = true;
        FindDrawable();
    }

    /// <summary>Takes <paramref name="look"/> into what the host goes through and the chains of the functions it gives, and answers whether it is the first to give one.</summary>
    /// <param name="look">The look, a mod's or the game's own.</param>
    /// <returns>Whether it is the first to give a function that draws a thing or loads in a place of the room's.</returns>
    private bool TakeIn(ILook look)
    {
        _looks.Add(look);
        if (look is ISteppedLook stepped)
            _stepped.Add(stepped);
        if (look is IDrawnLook drawn)
        {
            _drawn.Add(drawn);
            _shown.Add(false);
        }

        if (look is IToldLook told)
            _told.Add(told);
        bool first = false;
        foreach (LookChain chain in _chains.Values)
            first |= chain.TakeIn(look);
        foreach (LookChain chain in _loads.Values)
            chain.TakeIn(look);
        return first;
    }

    /// <summary>Lets go of <paramref name="look"/>, where it is one of the room's looks, and answers whether it was the last to give a function.</summary>
    /// <param name="look">The look, a mod's or the game's own.</param>
    /// <returns>Whether it was the last to give a function that draws a thing or loads in a place of the room's.</returns>
    private bool LetGo(ILook look)
    {
        _looks.Remove(look);
        if (look is ISteppedLook stepped)
            _stepped.Remove(stepped);
        if (look is IDrawnLook drawn && _drawn.IndexOf(drawn) is >= 0 and var at)
        {
            _drawn.RemoveAt(at);
            _shown.RemoveAt(at);
        }

        if (look is IToldLook told)
            _told.Remove(told);
        bool last = false;
        foreach (LookChain chain in _chains.Values)
            last |= chain.LetGo(look);
        foreach (LookChain chain in _loads.Values)
            chain.LetGo(look);
        return last;
    }

    /// <summary>Finds the things play needs that some look draws in the game's place, of the room's things and of those made in play.</summary>
    private void FindDrawable()
    {
        _drawable = [.. _room.GetChildren().OfType<IDrawnByLook>().Where(thing => thing.LookName.Length > 0 && !_drawnInPlay.Exists(made => ReferenceEquals(made.Thing, thing)))
            .Select(thing => (thing, Chain: ChainOf("draw_" + thing.LookName))).Where(drawn => !drawn.Chain.IsEmpty)];
        foreach ((IDrawnByLook thing, string file) in _drawnInPlay)
        {
            if (DrawnFrom(thing, file) is { IsEmpty: false } chain)
                _drawable.Add((thing, chain));
        }
    }

    /// <summary>
    /// The mods' looks, in the order they are drawn, where a pen of one of them reads a named depth's copy of the picture beneath
    /// (<see cref="LookPenData.ReadsBeneathAt"/>); none where none does, and nothing is checked.
    /// </summary>
    private readonly LiveLook[] _copying = [];

    /// <summary>Whether each of <see cref="_copying"/> was shown as what copies the picture beneath was last checked.</summary>
    private readonly bool[] _copyingShown = [];

    /// <summary>Whether what copies the picture beneath has not been checked yet.</summary>
    private bool _copiesUnchecked = true;

    /// <summary>
    /// As the looks are loaded and whenever which of them are shown changes, checks each pen shown that reads a named depth's copy
    /// of the picture beneath: Godot keeps one copy of the picture, which whatever reads it reads as it was last copied, so no
    /// pen of a look shown may copy it after the copy the pen reads and before the pen is drawn, at a depth after that one and at
    /// or before the pen's own, in the order they are drawn: by depth, then by the order the looks are in, then by the order of
    /// each look's own.
    /// </summary>
    /// <exception cref="ContentException">A pen shown copies the picture beneath between a named depth's copy and a pen that reads it.</exception>
    private void CheckCopies()
    {
        bool changed = _copiesUnchecked;
        for (int at = 0; at < _copying.Length; at++)
        {
            bool shown = _copying[at].IsShown;
            changed |= shown != _copyingShown[at];
            _copyingShown[at] = shown;
        }

        if (!changed)
            return;
        _copiesUnchecked = false;
        for (int reader = 0; reader < _copying.Length; reader++)
        {
            if (!_copyingShown[reader])
                continue;
            foreach (LiveLook.BeneathRead read in _copying[reader].ReadsAt)
            {
                (int, int, int) copied = (read.Copy.Depth, reader, read.Copy.Order), drawn = (read.Depth, reader, read.Order);
                for (int other = 0; other < _copying.Length; other++)
                {
                    if (!_copyingShown[other])
                        continue;
                    foreach (LiveLook.BeneathCopy copy in _copying[other].Copies)
                    {
                        (int, int, int) at = (copy.Depth, other, copy.Order);
                        if (copied.CompareTo(at) < 0 && at.CompareTo(drawn) < 0)
                        {
                            throw new ContentException(_copying[reader].File,
                                $"pens.{read.Pen}.reads_beneath_at: the pen \"{read.Pen}\" of {_copying[reader].File}, drawn at \"{read.At}\", reads the picture beneath as copied at \"{read.Copy.At}\", "
                                + $"and the pen \"{copy.Pen}\" of {_copying[other].File} copies the picture beneath at \"{copy.At}\" after that copy and before the pen is drawn, so that the pen would read that copy instead.");
                        }
                    }
                }
            }
        }
    }

    /// <summary>The chain of the function <paramref name="name"/>, found once, which the looks that give it join and leave from then.</summary>
    /// <param name="name">The function's whole name, such as "draw_liquid" or "load_real_water".</param>
    private LookChain ChainOf(string name)
    {
        if (!_chains.TryGetValue(name, out LookChain? chain))
            _chains[name] = chain = new LookChain(name, _looks, name.StartsWith("load_", StringComparison.Ordinal) ? MakePlace : null);
        return chain;
    }

    /// <summary>
    /// Settles each place of a thing only looked at as the looks are shown now: where a look shown gives its <c>load_</c>
    /// function, the game's own thing is let go of and, where that look did not have the place already, the look loads in its
    /// place, making the game's own thing again only where it asks; where none does, the game's own thing is made.
    /// </summary>
    private void Settle()
    {
        Refresh();
        foreach (PlaceState place in _places)
        {
            ILook? top = place.Chain.Top;
            if (place.Settled && top == place.TakenBy)
                continue;
            (place.Settled, place.TakenBy) = (true, top);
            LetGoOfPlace(place.Place);
            place.Chain.Loads(place.Place);
        }

        // So is each part of a thing kept while it stands: the part let go of and loaded again as another look has it.
        for (int at = 0; at < _held.Count; at++)
        {
            HeldState held = _held[at];
            ILook? top = LoadChainOf(held.Name).Top;
            if (top == held.TakenBy)
                continue;
            held.TakenBy = top;
            held.LetGo();
            LoadChainOf(held.Name).LoadsInPlay(held.Seen, held.Make);
        }

        // A thing of the game's own made or let go of may give functions, or take part in drawing.
        Refresh();
    }

    /// <summary>Makes the game's own thing only looked at at the place named <paramref name="name"/>, which joins the looks where it is one.</summary>
    /// <param name="name">The place's name in the room.</param>
    private void MakePlace(string name) => _room.MakeOnlyLook(_room.OnlyLooks.Single(place => place.Name == name));

    /// <summary>Lets go of the game's own thing at <paramref name="place"/>, where it is made, which leaves the looks as it goes.</summary>
    /// <param name="place">The place, whether or not anything is made there.</param>
    private void LetGoOfPlace(Room.OnlyLookPlace place) => _room.LetGoOfOnlyLook(place);

    /// <summary>The chains of the <c>load_</c> functions of things only looked at made in play, by the look's name, each found once.</summary>
    private readonly Dictionary<string, LookChain> _loads = new(StringComparer.Ordinal);

    /// <summary>
    /// Has the highest look shown that gives <c>load_</c> and <paramref name="name"/> load in place of the game's own, handed
    /// what <paramref name="see"/> makes of <paramref name="of"/>; where none does, or one asks for it, <paramref name="make"/>
    /// makes the game's own (<see cref="Room.LoadLook"/>).
    /// </summary>
    /// <typeparam name="T">What <paramref name="see"/> and <paramref name="make"/> work from.</typeparam>
    /// <param name="name">The thing's name to looks, without "load_".</param>
    /// <param name="of">What the thing is the look of, handed on so that neither function need hold it.</param>
    /// <param name="see">Makes what a look sees of it, called only where a look gives the function.</param>
    /// <param name="make">Makes the game's own thing.</param>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    internal void Load<T>(string name, T of, Func<T, object> see, Action<T> make)
    {
        Refresh();
        LookChain chain = LoadChainOf(name);
        if (chain.IsEmpty)
            make(of);
        else
            Load(chain, of, see, make);
    }

    /// <summary>Has <paramref name="chain"/>, which some look gives, load in play: apart from the asking, so that what it holds is made only here.</summary>
    /// <typeparam name="T">What <paramref name="see"/> and <paramref name="make"/> work from.</typeparam>
    /// <param name="chain">The looks that give the <c>load_</c> function.</param>
    /// <param name="of">What the thing is the look of.</param>
    /// <param name="see">Makes what a look sees of it.</param>
    /// <param name="make">Makes the game's own thing.</param>
    private static void Load<T>(LookChain chain, T of, Func<T, object> see, Action<T> make) => chain.LoadsInPlay(see(of), () => make(of));

    /// <summary>The chain of the <c>load_</c> function of things only looked at made in play, by the look's name <paramref name="name"/>, found once.</summary>
    /// <param name="name">The name, without "load_".</param>
    private LookChain LoadChainOf(string name)
    {
        if (!_loads.TryGetValue(name, out LookChain? chain))
            _loads[name] = chain = new LookChain("load_" + name, _looks, null);
        return chain;
    }

    /// <summary>The parts of things kept while their things stand (<see cref="Hold{T}(Node, string, T, Func{T, object}, Action{T}, Action{T})"/>), each with the look that has it now.</summary>
    private readonly List<HeldState> _held = [];

    /// <summary>
    /// Has the highest look shown that gives <c>load_</c> and <paramref name="name"/> load in place of a part of a thing that is
    /// kept while <paramref name="holder"/> stands, handed what <paramref name="see"/> makes of <paramref name="of"/>, or
    /// <paramref name="make"/> make the game's own (<see cref="Room.HoldLook"/>); and from then, as the places of things only looked at are, settled again each frame by
    /// which looks are shown: where another look has it, <paramref name="letGo"/> lets go of what was made, and it is loaded
    /// again. Where no look gives it, as with no mod on, the game's own is made, and nothing else is made or kept.
    /// </summary>
    /// <typeparam name="T">What the three functions work from.</typeparam>
    /// <param name="holder">The thing it is a part of: as it leaves the tree, the part is settled no more, and is not let go of here.</param>
    /// <param name="name">The part's name to looks, without "load_".</param>
    /// <param name="of">What the part is the look of.</param>
    /// <param name="see">Makes what a look sees of it, called only where a look gives the function.</param>
    /// <param name="make">Makes the game's own part.</param>
    /// <param name="letGo">Lets go of the game's own part, where it is made; it is called whether or not it is.</param>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    internal void Hold<T>(Node holder, string name, T of, Func<T, object> see, Action<T> make, Action<T> letGo)
    {
        Refresh();
        LookChain chain = LoadChainOf(name);
        if (chain.IsEmpty)
            make(of);
        else
            Hold(chain, holder, name, of, see, make, letGo);
    }

    /// <summary>Has <paramref name="chain"/>, which some look gives, load the part named <paramref name="name"/> and keeps it settled: apart from the asking, so that what it holds is made only here.</summary>
    /// <typeparam name="T">What the three functions work from.</typeparam>
    /// <param name="chain">The looks that give the <c>load_</c> function.</param>
    /// <param name="holder">The thing it is a part of, until whose leaving the tree it is kept settled.</param>
    /// <param name="name">The part's name to looks, without "load_".</param>
    /// <param name="of">What the part is the look of.</param>
    /// <param name="see">Makes what a look sees of it.</param>
    /// <param name="make">Makes the game's own part.</param>
    /// <param name="letGo">Lets go of the game's own part, where it is made.</param>
    private void Hold<T>(LookChain chain, Node holder, string name, T of, Func<T, object> see, Action<T> make, Action<T> letGo)
    {
        var held = new HeldState(name, see(of), () => make(of), () => letGo(of)) { TakenBy = chain.Top };
        _held.Add(held);
        holder.TreeExiting += () => _held.Remove(held);
        chain.LoadsInPlay(held.Seen, held.Make);
    }

    /// <summary>
    /// A thing play needs that comes into the room in play, as an effect, a projectile or a drop, is drawn by the looks that give <c>draw_</c> and its
    /// name (<see cref="Room.JoinDrawn(IDrawnByLook, string)"/>), where any does, the name found once for each of the data files such things are
    /// made from, or for each name all of a kind share (<paramref name="file"/>): with none, as with no mod on, that costs one lookup. One that is drawn so
    /// goes as the room takes it out (<see cref="LeaveDrawn"/>).
    /// </summary>
    /// <param name="thing">The thing, as it comes into the room.</param>
    /// <param name="file">The data file it is made from, by its path, or the name all of its kind share.</param>
    internal void JoinDrawn(IDrawnByLook thing, string file)
    {
        Refresh();
        LookChain chain = DrawnFrom(thing, file);
        if (!chain.IsEmpty)
            Joined(thing, file, chain);
    }

    /// <summary><paramref name="thing"/>, made in play from <paramref name="file"/>, is drawn by the looks of <paramref name="chain"/> from now, until it goes.</summary>
    /// <param name="thing">What was made in play, whose own drawing the looks take the place of.</param>
    /// <param name="file">The data file it is made from, or the name its chain is kept by.</param>
    /// <param name="chain">The looks that give the function that draws it, one at least.</param>
    private void Joined(IDrawnByLook thing, string file, LookChain chain)
    {
        _drawnInPlay.Add((thing, file));
        LeavePlaced(thing);
        _drawable.Add((thing, chain));
    }

    /// <summary>
    /// The part of a thing play needs that is named <paramref name="name"/> is drawn by the looks that give <c>draw_</c> and
    /// that name (<see cref="Room.JoinDrawn{T}"/>), where any does: <paramref name="part"/> makes it of <paramref name="of"/>.
    /// Where none does, as with no mod on, that costs one lookup and it is not made.
    /// </summary>
    /// <typeparam name="T">What the part is made of.</typeparam>
    /// <param name="name">The part's name to looks, without "draw_".</param>
    /// <param name="of">What it is a part of, handed on so that <paramref name="part"/> need not hold it.</param>
    /// <param name="part">Makes the part, called only where a look draws it.</param>
    internal void JoinDrawn<T>(string name, T of, Func<T, IDrawnByLook> part)
    {
        Refresh();
        if (!_drawnByFile.TryGetValue(name, out LookChain? chain))
            _drawnByFile[name] = chain = ChainOf("draw_" + name);
        if (!chain.IsEmpty)
            Joined(part(of), name, chain);
    }

    /// <summary>The chain of the <c>draw_</c> function of <paramref name="thing"/>, made in play from <paramref name="file"/>, found once for each file.</summary>
    /// <param name="thing">The thing, whose name to looks is read only as the file's chain is first found.</param>
    /// <param name="file">The data file it is made from, or the name all of its kind share.</param>
    private LookChain DrawnFrom(IDrawnByLook thing, string file)
    {
        if (!_drawnByFile.TryGetValue(file, out LookChain? chain))
            _drawnByFile[file] = chain = ChainOf("draw_" + thing.LookName);
        return chain;
    }

    /// <summary>A thing play needs made in play goes out of the room: where a look drew it, it is drawn no more. With none drawn so, as with no mod on, nothing is done.</summary>
    /// <param name="thing">The thing, whether or not a look drew it.</param>
    internal void LeaveDrawn(IDrawnByLook thing)
    {
        if (_drawnInPlay.Count == 0)
            return;
        for (int at = 0; at < _drawnInPlay.Count; at++)
        {
            if (ReferenceEquals(_drawnInPlay[at].Thing, thing))
                _drawnInPlay.RemoveAt(at--);
        }

        LeavePlaced(thing);
    }

    /// <summary>
    /// A thing play needs that the room placed goes out of it in play, as a glass wall that has burst, as the room
    /// takes it out: where a look drew it, it is drawn no more.
    /// </summary>
    /// <param name="thing">The thing, whether or not a look drew it.</param>
    internal void LeavePlaced(IDrawnByLook thing)
    {
        for (int at = 0; at < _drawable.Count; at++)
        {
            if (ReferenceEquals(_drawable[at].Thing, thing))
                _drawable.RemoveAt(at--);
        }
    }

    /// <summary>The room as its looks see it.</summary>
    internal SeenRoom Seen => _seen;

    /// <summary><paramref name="enemy"/> as the room's looks see it: the same handle a look was handed for it while it lived (<see cref="SeenRoom"/>).</summary>
    /// <param name="enemy">The enemy, one of the room's.</param>
    internal SeenEnemy SeenOf(Actors.Enemy enemy) => _seen.Of(enemy);

    /// <summary>The enemy each remains came from, as the looks see it, kept from its death being told until the remains leave their drop; none before any is kept.</summary>
    private Dictionary<Actors.Remains, SeenEnemy>? _remainsOf;

    /// <summary>
    /// Keeps that <paramref name="remains"/> came from <paramref name="enemy"/>, as its death is told, so that the drop they leave
    /// is told as the enemy's (<see cref="LeftBy"/>). Asked only where the looks are told what happens.
    /// </summary>
    /// <param name="remains">What the enemy's death left in the room.</param>
    /// <param name="enemy">The enemy as the room's looks see it.</param>
    internal void KeepRemainsOf(Actors.Remains remains, SeenEnemy enemy) => (_remainsOf ??= [])[remains] = enemy;

    /// <summary>
    /// The enemy <paramref name="remains"/> came from, as the looks see it, as they leave their drop, forgotten from now; none
    /// where none was kept, as where no look was told the death.
    /// </summary>
    /// <param name="remains">The remains leaving the drop.</param>
    internal SeenEnemy? LeftBy(Actors.Remains remains) => _remainsOf is { } kept && kept.Remove(remains, out SeenEnemy? enemy) ? enemy : null;

    /// <summary>Whether any of the room's looks shown now answers a signal or a cue (<see cref="IToldLook.Listens"/>): where none does, nothing is worked out to tell them.</summary>
    internal bool Listens
    {
        get
        {
            Refresh();
            foreach (IToldLook look in _told)
            {
                if (look.Listens && look.IsShown)
                    return true;
            }

            return false;
        }
    }

    /// <summary>Tells the looks of <paramref name="signal"/>, after the update being played.</summary>
    /// <param name="signal">What happened, its facts as they are now: it is told once the update is over.</param>
    internal void Tell(LookSignal signal) => _heard.Add(signal);

    /// <summary>
    /// The update has been played: each look shown as the display is now is told what happened in it, in order, and, where
    /// <paramref name="played"/> says it was one of the look clock, steps.
    /// </summary>
    /// <param name="played">False for an update that held play, on which no look steps.</param>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    internal void AfterUpdate(bool played)
    {
        Refresh();
        if (_heard.Count > 0)
        {
            LookSignal[] heard = [.. _heard];
            _heard.Clear();
            foreach (IToldLook look in _told)
            {
                if (!look.IsShown)
                    continue;
                foreach (LookSignal signal in heard)
                    look.Tell(signal);
            }
        }

        if (!played)
            return;
        foreach (ISteppedLook look in _stepped)
        {
            if (look.IsShown)
                look.Step(_room.Terrain);
        }
    }

    /// <summary>
    /// Draws the room's looks for a frame about to be shown: what takes the places of things only looked at is settled again
    /// as the display may have changed; each look shown draws and the rest are hidden; and then each thing play needs that a
    /// look draws is drawn by the highest look shown that gives its function, down to the thing's own picture where they ask.
    /// </summary>
    /// <exception cref="Engine.Scripting.ModCodeException">A look's code failed.</exception>
    internal void DrawFrame()
    {
        Settle();
        if (_copying.Length > 0)
            CheckCopies();
        if (_drawn.Count == 0 && _drawable.Count == 0)
            return;
        _given = null;
        var frame = new LookFrame(this);
        for (int at = 0; at < _drawn.Count; at++)
        {
            _shown[at] = _drawn[at].IsShown;
            if (_shown[at])
                _drawn[at].DrawLook(frame);
        }

        foreach ((IDrawnByLook thing, LookChain chain) in _drawable)
            thing.ShowOwn(chain.Draws(thing));

        // Each look shows what the frame settled for it, writing it only where it changed.
        for (int at = 0; at < _drawn.Count; at++)
            _drawn[at].SettleLook(_shown[at]);
    }

    /// <summary>What a look that asks is given in the frame being drawn; none until one asks.</summary>
    private Given? _given;

    /// <summary>What a look that asks is given in the frame being drawn (<see cref="LookFrame"/>), worked out the first time one asks.</summary>
    internal Given InFrame => _given ??= GivenOf(_room);

    /// <summary>Where the room is solid, for the pens and passes that read it; none where no look of the room asks for it.</summary>
    internal LookSolid? Solid => _solid;

    /// <summary>The room's tiles and the picture behind it, for the passes that read them; none where no look of the room asks for them.</summary>
    internal LookTiles? Tiles => _tiles;

    /// <summary>What a look that asks is given as it draws: its shaders' inputs, the part of the room the display shows and the whole of it.</summary>
    /// <param name="Inputs">What every look's shader is given.</param>
    /// <param name="View">The part of the room the display shows, in the room's pixels.</param>
    /// <param name="Room">The whole room, in its pixels, from its top left.</param>
    internal readonly record struct Given(LookPen.Inputs Inputs, Rect2 View, Rect2 Room);

    /// <summary>What a look of <paramref name="room"/> is given as it draws.</summary>
    /// <param name="room">The room in play, the player in it.</param>
    private static Given GivenOf(Room room)
    {
        Engine.Shared.PixelRect shown = room.Shown.RectOf(room.Camera);
        var view = new Rect2(shown.Left, shown.Top, shown.Width, shown.Height);
        var whole = new Rect2(0, 0, room.Terrain.WidthInPixels, room.Terrain.HeightInPixels);
        Engine.Shared.PixelRect body = room.Player.BodyRect;
        return new Given(new LookPen.Inputs(
            new Vector4(view.Position.X, view.Position.Y, view.Size.X, view.Size.Y),
            whole.Size,
            new Vector4(body.Left, body.Top, body.Width, body.Height),
            new Vector2((float)room.Player.Velocity.X.ToNumber(), (float)room.Player.Velocity.Y.ToNumber()),
            room.Liquid is { LiesBelowRoom: false } liquid ? (float)liquid.Surface.ToNumber() : -1,
            room.Light.Left,
            room.Light.Shining), view, whole);
    }

    /// <summary>A part of a thing kept while its thing stands, as the host has settled it: what it is the part of as a look sees it, what makes the game's own and what lets go of it.</summary>
    /// <param name="name">The part's name to looks, without "load_".</param>
    /// <param name="seen">What it is the part of, as a look sees it.</param>
    /// <param name="make">Makes the game's own part.</param>
    /// <param name="letGo">Lets go of the game's own part, where it is made.</param>
    private sealed class HeldState(string name, object seen, Action make, Action letGo)
    {
        /// <summary>The part's name to looks, without "load_".</summary>
        public string Name { get; } = name;

        /// <summary>What it is the part of, as a look sees it: made once, and handed to each look that loads it.</summary>
        public object Seen { get; } = seen;

        /// <summary>Makes the game's own part.</summary>
        public Action Make { get; } = make;

        /// <summary>Lets go of the game's own part, where it is made.</summary>
        public Action LetGo { get; } = letGo;

        /// <summary>The look that has it now; none where the game's own is made.</summary>
        public ILook? TakenBy { get; set; }
    }

    /// <summary>A place of a thing only looked at, as the host has settled it.</summary>
    /// <param name="place">The room's place, with the means to make the game's own thing there.</param>
    /// <param name="chain">The chain of its <c>load_</c> function.</param>
    private sealed class PlaceState(Room.OnlyLookPlace place, LookChain chain)
    {
        /// <summary>The room's place, with the means to make the game's own thing there.</summary>
        public Room.OnlyLookPlace Place { get; } = place;

        /// <summary>The chain of its <c>load_</c> function.</summary>
        public LookChain Chain { get; } = chain;

        /// <summary>Whether it has been settled once.</summary>
        public bool Settled { get; set; }

        /// <summary>The look that has the place now; none where the game's own thing is made there.</summary>
        public ILook? TakenBy { get; set; }
    }
}
