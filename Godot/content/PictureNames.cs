namespace Engine.Content;

/// <summary>
/// The pictures of an assets tree by their names (#4749): each picture is stored once, with every flip and rotation of
/// it, in a file named by its id, and every name the game asks for a picture by is listed, with the id of the file that
/// holds what it shows, the turn that makes it from the file (<see cref="PictureTurn"/>, as its number) and its size in the
/// game's pixels (<see cref="SizeOf"/>), in one data file at the tree's root (<see cref="File"/>):
/// <c>{ "pictures": { name: { "id": id, "turn": turn, "size": [width, height] } } }</c>. It is read
/// whole, once, as the first library of the
/// tree is made, and kept in memory: a name is turned into its file and its turn without a look at the disk. The mods laid
/// over the tree lay their own lists over it as any data file's are laid (<see cref="LaidOver"/>, #4860): a name's id,
/// turn and size each come from the first that gives them, and the tree's where none does. A name may be given the
/// pictures it is drawn from in place of a file (<c>"parts"</c>, each a picture stored in a file or a piece of one, where its corner lies
/// and its turn, <see cref="PartsOf"/>), as a mod draws a picture the tree does not hold from the tree's own; the first
/// list that gives a name an id or parts says which of them it has.
/// </summary>
public sealed class PictureNames
{
    /// <summary>The data file of the pictures' names, at the root of the assets tree: which stored picture each name shows.</summary>
    [Mods.ModFile(typeof(PictureNamesData))]
    public const string File = "pictures.json";

    /// <summary>
    /// The pictures' tags the extractor writes beside their names, for a tool to edit sprites with (#4755): the game never
    /// reads it, and nothing of it is read as the assets are flattened (<see cref="AssetTree"/>).
    /// </summary>
    public const string TagsFile = "pictures.tags.json";

    /// <summary>How many hexadecimal digits a picture's id is.</summary>
    private const int IdDigits = 16;

    /// <summary>Each name's id, as a number, and the turn that makes what it shows from the file of the id.</summary>
    private readonly Dictionary<string, (ulong Id, PictureTurn Turn)> _ids;

    /// <summary>Each name's size in the game's pixels.</summary>
    private readonly Dictionary<string, Godot.Vector2I> _sizes;

    /// <summary>The parts of each name drawn from parts, in the order they are drawn, each over the last.</summary>
    private readonly Dictionary<string, PicturePart[]> _parts;

    /// <summary>
    /// The pictures laid from pieces as the game came to show them (<see cref="Laid"/>), each by the name it was given:
    /// its pieces and its size. Kept apart from the names read, which nothing changes once read, and shared with the
    /// names made of these with folders laid over them (<see cref="LaidOver"/>), so that a picture laid before a mod was
    /// switched is still the picture its name says after.
    /// </summary>
    private System.Collections.Concurrent.ConcurrentDictionary<string, (PicturePart[] Parts, Godot.Vector2I Size)> _laid = new(StringComparer.Ordinal);

    /// <summary>The folder the pictures laid from pieces are named in: no file is there.</summary>
    public const string LaidFolder = "laid/";

    /// <summary>
    /// The names showing each file turned each way, made the first time the names sharing a picture are asked for
    /// (<see cref="Sharing"/>).
    /// </summary>
    private readonly Lazy<Dictionary<(ulong Id, PictureTurn Turn), string[]>> _named;

    /// <summary>
    /// The names read of each tree, by its folder, with when its file was last written: every library of a tree, and the
    /// editor makes one for each thing it shows, reads them once, and again only once the extractor has written them anew.
    /// </summary>
    private static readonly Dictionary<string, (string Text, PictureNames Names)> Read = new(StringComparer.Ordinal);

    /// <summary>The names a list was read as, every part of a picture drawn from parts checked to be of a stored one.</summary>
    /// <param name="ids">The id and the turn of each name stored in a file.</param>
    /// <param name="sizes">Every name's size in the game's pixels.</param>
    /// <param name="parts">The parts of each name drawn from parts.</param>
    /// <param name="source">What the list is called in an error.</param>
    /// <param name="givenBy">Says where a mod gives a name, for an error of it to name; null for the tree's own list.</param>
    /// <exception cref="ContentException">A part is of a picture stored in no file, or a piece lies outside its picture.</exception>
    private PictureNames(Dictionary<string, (ulong Id, PictureTurn Turn)> ids, Dictionary<string, Godot.Vector2I> sizes,
        Dictionary<string, PicturePart[]> parts, string source, Func<string, ModPlace?>? givenBy = null)
    {
        _ids = ids;
        _sizes = sizes;
        _parts = parts;
        foreach ((string name, PicturePart[] drawn) in parts)
        {
            if (drawn.FirstOrDefault(part => !ids.ContainsKey(part.Picture)) is { } unstored)
                throw Wrong(source, $"draws {name} from {unstored.Picture}, stored in no file.", givenBy, name, unstored.Picture);
            if (drawn.FirstOrDefault(part => part.From is { } from && !new Godot.Rect2I(Godot.Vector2I.Zero, sizes[part.Picture]).Encloses(from)) is { } beyond)
                throw Wrong(source, $"draws {name} from a piece of {beyond.Picture} that is not within it.", givenBy, name, beyond.Picture);
        }

        _named = new Lazy<Dictionary<(ulong Id, PictureTurn Turn), string[]>>(() => _ids.GroupBy(pair => pair.Value, pair => pair.Key)
            .ToDictionary(group => group.Key, group => group.Order(StringComparer.Ordinal).ToArray()));
    }

    /// <summary>The failure of what a list gives of a picture, which names the mod that gives it, so that the mod is set aside and the player told (<see cref="ModFailure.Of"/>).</summary>
    /// <param name="source">What the list is called.</param>
    /// <param name="problem">What is wrong.</param>
    /// <param name="givenBy">Says where a mod gives a name; null for the tree's own list.</param>
    /// <param name="names">The pictures it is of, the first a mod gives being the one that is wrong.</param>
    private static ContentException Wrong(string source, string problem, Func<string, ModPlace?>? givenBy, params string[] names) =>
        new(source, problem) { InMod = givenBy is null ? null : names.Select(givenBy).FirstOrDefault(place => place is not null) };

    /// <summary>The ending of every picture's name.</summary>
    private const string Ending = ".png";

    /// <summary>
    /// The name of the picture laid from <paramref name="pieces"/>, <paramref name="size"/> across and down: each piece a
    /// picture of the tree turned as it says, its corner where it says, each drawn over those before it, as a name of a
    /// list drawn from parts is (<see cref="PartsOf"/>). It is how the game shows one picture turned, or several
    /// together, as one: named, it is read, lit, coloured and seen by a look as any picture is. The same pieces are the
    /// same name. The pictures beside it (its part in front, its maps) are those its pieces have beside them, laid the
    /// same way; which pieces have one is the library's to say, since a folder laid over the tree may hold one
    /// (<see cref="LaidFrom"/>).
    /// </summary>
    /// <param name="pieces">The pieces, the first the furthest beneath; one at least, each named in this tree.</param>
    /// <param name="size">How large the whole is, in the game's pixels.</param>
    /// <exception cref="ContentException">A piece is no picture of the tree.</exception>
    public string Laid(IReadOnlyList<PicturePart> pieces, Godot.Vector2I size)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        if (pieces.Count == 0)
            throw new ArgumentException("A picture is laid from one piece at least.", nameof(pieces));
        string said = $"{size.X}x{size.Y}:" + string.Join(";", pieces.Select(piece =>
            $"{piece.Picture}@{piece.At.X},{piece.At.Y}~{(int)piece.Turn}" + (piece.From is { } from ? $"[{from.Position.X},{from.Position.Y},{from.Size.X},{from.Size.Y}]" : "")));
        string stem = LaidFolder + Convert.ToHexString(TextHash.Of(said))[..IdDigits].ToLowerInvariant();
        string name = stem + Ending;
        if (_laid.ContainsKey(name))
            return name;
        if (pieces.FirstOrDefault(piece => !Has(piece.Picture)) is { } unknown)
            throw new ContentException(unknown.Picture, "is a piece of a picture the game lays, and is no picture of the assets folder.");
        _laid[name] = ([.. pieces], size);
        return name;
    }

    /// <summary>
    /// The name of the picture <paramref name="picture"/> turned in itself, as a layout's tile names its picture and a turn
    /// (#5554): the picture's own name for no turn, and otherwise a name in <see cref="LaidFolder"/> that says both, which
    /// is a picture laid from that one piece (<see cref="LaidFrom"/>) wherever it is asked for, with nothing listed for it.
    /// </summary>
    /// <param name="picture">The picture's name, with no full stop but its ending's.</param>
    /// <param name="turn">How it is turned in itself.</param>
    /// <exception cref="ArgumentException">The name is no picture's, or has a full stop within it.</exception>
    public static string Turned(string picture, PictureTurn turn)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (turn == PictureTurn.None)
            return picture;
        if (!picture.EndsWith(Ending, StringComparison.Ordinal) || picture.IndexOf('.', StringComparison.Ordinal) != picture.Length - Ending.Length)
            throw new ArgumentException($"{picture} is turned, and must be a picture's name with no full stop but its ending's.", nameof(picture));
        return $"{LaidFolder}{picture[..^Ending.Length]}{TurnedMark}{(int)turn}{Ending}";
    }

    /// <summary>
    /// The picture that <paramref name="name"/> names turned (<see cref="Turned"/>), or one beside it; any other name as it is.
    /// What asks where a picture lies in the tree asks it of this: a tile turned lies where the tile does.
    /// </summary>
    /// <param name="name">A picture's name.</param>
    public static string Unturned(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int mark = name.LastIndexOf(TurnedMark);
        if (mark < 0 || !name.StartsWith(LaidFolder, StringComparison.Ordinal))
            return name;
        int dot = name.IndexOf('.', mark);
        return dot < 0 ? name : name[LaidFolder.Length..mark] + name[dot..];
    }

    /// <summary>
    /// The name of a piece of the picture <paramref name="picture"/>, as a tile of a block drawn whole shows the part of the
    /// block's picture that lies on it (#5541): a name in <see cref="LaidFolder"/> that says the picture and the piece, which
    /// is a picture laid from that piece (<see cref="LaidFrom"/>) wherever it is asked for, with nothing listed for it.
    /// </summary>
    /// <param name="picture">The picture's name, with no full stop but its ending's.</param>
    /// <param name="from">The piece: its left, top, width and height within the picture.</param>
    /// <param name="turn">How the piece is turned in itself, as a small picture of a map's sheet may be (#5556).</param>
    /// <exception cref="ArgumentException">The name is no picture's, or has a full stop within it.</exception>
    public static string Piece(string picture, Godot.Rect2I from, PictureTurn turn = PictureTurn.None)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!picture.EndsWith(Ending, StringComparison.Ordinal) || picture.IndexOf('.', StringComparison.Ordinal) != picture.Length - Ending.Length)
            throw new ArgumentException($"{picture} is cut, and must be a picture's name with no full stop but its ending's.", nameof(picture));
        string turned = turn == PictureTurn.None ? "" : $",{(int)turn}";
        return $"{LaidFolder}{picture[..^Ending.Length]}{TurnedMark}{from.Position.X},{from.Position.Y},{from.Size.X},{from.Size.Y}{turned}{Ending}";
    }

    /// <summary>What stands between a turned picture's name and its turn (<see cref="Turned"/>), and a piece's and its place (<see cref="Piece"/>).</summary>
    private const char TurnedMark = '~';

    /// <summary>
    /// The pieces and size of the laid picture named <paramref name="name"/>: one the game laid (<see cref="Laid"/>), or a
    /// picture of the tree turned in itself (<see cref="Turned"/>) or a piece of one (<see cref="Piece"/>), which is laid
    /// the first time it is asked for.
    /// </summary>
    /// <param name="name">A laid picture's own name.</param>
    /// <param name="laid">Its pieces and its size.</param>
    private bool TryLaid(string name, out (PicturePart[] Parts, Godot.Vector2I Size) laid)
    {
        if (_laid.TryGetValue(name, out laid))
            return true;
        int mark = name.LastIndexOf(TurnedMark);
        if (mark < 0 || !name.StartsWith(LaidFolder, StringComparison.Ordinal) || !name.EndsWith(Ending, StringComparison.Ordinal))
            return false;
        string picture = name[LaidFolder.Length..mark] + Ending;
        if (SizeOf(picture) is not { } size)
            return false;
        var said = new List<int>();
        foreach (string number in name[(mark + 1)..^Ending.Length].Split(','))
        {
            if (!int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int read))
                return false;
            said.Add(read);
        }

        if (said.Count == 1 && said[0] is >= 1 and <= 7)
        {
            var turned = (PictureTurn)said[0];
            laid = ([new PicturePart(picture, Godot.Vector2I.Zero, turned, null)], turned.HasFlag(PictureTurn.SwapAxes) ? new Godot.Vector2I(size.Y, size.X) : size);
        }
        else if (said.Count is 4 or 5 && new Godot.Rect2I(said[0], said[1], said[2], said[3]) is { Size: { X: > 0, Y: > 0 } } from
            && new Godot.Rect2I(Godot.Vector2I.Zero, size).Encloses(from) && (said.Count == 4 || said[4] is >= 1 and <= 7))
        {
            PictureTurn turned = said.Count == 5 ? (PictureTurn)said[4] : PictureTurn.None;
            laid = ([new PicturePart(picture, Godot.Vector2I.Zero, turned, from)], turned.HasFlag(PictureTurn.SwapAxes) ? new Godot.Vector2I(from.Size.Y, from.Size.X) : from.Size);
        }
        else
        {
            return false;
        }

        _laid[name] = laid;
        return true;
    }

    /// <summary>
    /// What the name <paramref name="name"/> is of a picture laid from pieces, or of one beside it: the pieces the picture
    /// is laid from, and what comes between its name and ".png" in this one ("regions", "front", "front.regions",
    /// "emission"; empty for the picture itself). Null for any other name.
    /// </summary>
    /// <param name="name">A picture's name.</param>
    public (IReadOnlyList<PicturePart> Pieces, string Between)? LaidFrom(string name)
    {
        if (!name.StartsWith(LaidFolder, StringComparison.Ordinal) || !name.EndsWith(Ending, StringComparison.Ordinal))
            return null;
        // A laid picture's own name has no full stop but its ending's: what follows the first is what lies between.
        int dot = name.IndexOf('.', LaidFolder.Length);
        return TryLaid(name[..dot] + Ending, out var laid) ? (laid.Parts, name[dot..^Ending.Length].TrimStart('.')) : null;
    }

    /// <summary>The pictures' names of the assets <paramref name="assets"/>.</summary>
    /// <param name="assets">The game's assets; asked for again with their list as it was, the same names are given.</param>
    /// <exception cref="ContentException">The assets have no list of their pictures' names, or one the game cannot read.</exception>
    public static PictureNames Of(IAssetResolver assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        if (!assets.Has(File))
            throw new ContentException(File, "does not exist in the assets: they store no picture by its name.");
        string where = assets.Where(File);
        string text = AssetTree.TextOf(assets.Read(File));
        lock (Read)
        {
            if (Read.TryGetValue(where, out var known) && known.Text == text)
                return known.Names;
            (var ids, var sizes, var parts) = ReadIds(text, File);
            var names = new PictureNames(ids, sizes, parts, File);
            Read[where] = (text, names);
            return names;
        }
    }

    /// <summary>
    /// These names with the lists <paramref name="layers"/> laid over them, the first over the rest, each the folder of a
    /// mod's and the text of its <see cref="File"/>: each name's values, its id, turn, size and parts, each from the first list that gives it,
    /// and the tree's where none does, as data files are laid (<see cref="Engine.Json.JsonLayers"/>). Only the names the
    /// layers give are laid, so a mod's list costs what it holds, however many names the tree's has. These names
    /// themselves where no layer gives a list.
    /// </summary>
    /// <param name="layers">The folder and the text of each mod's list, the topmost first; none for these names alone.</param>
    /// <exception cref="ContentException">A list is not one, or a name it gives has not, with the tree's, an id, a turn and a size the game can read. It names the mod's folder.</exception>
    public PictureNames LaidOver(IReadOnlyList<(string Folder, string Text)> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 0)
            return this;
        var given = new HashSet<string>(StringComparer.Ordinal);
        // Whether each name's picture is stored in a file or drawn from parts is the first list's to say that gives an
        // id or parts for it: a higher list's id is not drawn from a lower one's parts, nor its parts from a lower id.
        var stored = new Dictionary<string, bool>(StringComparer.Ordinal);
        var lists = new List<PictureNamesLayer>();
        foreach ((string folder, string layer) in layers)
        {
            try
            {
                foreach ((string name, bool? byId) in NamesIn(layer))
                {
                    given.Add(name);
                    if (byId is { } id)
                        stored.TryAdd(name, id);
                }

                var list = new PictureNamesLayer();
                list.Deserialize(layer);
                lists.Add(list);
            }
            catch (Engine.Json.JsonReadException exception)
            {
                throw new ContentException(File, $"of a mod cannot be read: {exception.Message}", exception) { InMod = new ModPlace(folder, File, exception.Line) };
            }
        }

        // Each name given, its values from the first list that gives each, and the tree's own for those the mods leave out.
        var laid = new PictureNamesData();
        foreach (string name in given)
        {
            PictureNameLayer[] each = [.. lists.Select(list => list.Pictures?.GetValueOrDefault(name)).OfType<PictureNameLayer>()];
            PictureNameData? own = Own(name);
            laid.Pictures[name] = new PictureNameData
            {
                Id = each.Select(picture => picture.Id).FirstOrDefault(id => id is not null) ?? own?.Id,
                Turn = each.Select(picture => picture.Turn).FirstOrDefault(turn => turn is not null) ?? own?.Turn,
                Size = each.Select(picture => picture.Size).FirstOrDefault(size => size is not null) ?? own?.Size ?? [],
                Parts = each.Select(picture => picture.Parts).FirstOrDefault(parts => parts is not null) ?? own?.Parts,
            };
        }

        ModPlace? GivenBy(string name)
        {
            int at = lists.FindIndex(list => list.Pictures?.ContainsKey(name) == true);
            return at < 0 ? null : new ModPlace(layers[at].Folder, File, 0);
        }

        string source = $"{File} laid over by the mods";
        (var ids, var sizes, var drawn) = ReadIds(laid, source, stored, GivenBy);
        var allIds = new Dictionary<string, (ulong Id, PictureTurn Turn)>(_ids, StringComparer.Ordinal);
        var allSizes = new Dictionary<string, Godot.Vector2I>(_sizes, StringComparer.Ordinal);
        var allParts = new Dictionary<string, PicturePart[]>(_parts, StringComparer.Ordinal);
        foreach ((string name, var shown) in ids)
        {
            allIds[name] = shown;
            allParts.Remove(name);
        }

        // A name given parts is drawn from them, whatever file the tree holds it in.
        foreach ((string name, PicturePart[] parts) in drawn)
        {
            allParts[name] = parts;
            allIds.Remove(name);
        }

        foreach ((string name, Godot.Vector2I size) in sizes)
            allSizes[name] = size;
        return new PictureNames(allIds, allSizes, allParts, source, GivenBy) { _laid = _laid };
    }

    /// <summary>
    /// The names a list <paramref name="layer"/> gives, whatever of each it gives, and whether it gives each an id
    /// (true), the parts it is drawn from (false) or neither: a mod's list may give a name its id alone, the rest of it
    /// the tree's.
    /// </summary>
    /// <param name="layer">The text of the list.</param>
    /// <exception cref="Engine.Json.JsonReadException">The list is not JSON.</exception>
    private static List<(string Name, bool? ById)> NamesIn(string layer)
    {
        var names = new List<(string Name, bool? ById)>();
        var reader = new Engine.Json.JsonReader(layer);
        reader.BeginObject();
        while (reader.NextProperty(out string key))
        {
            if (key != "pictures")
            {
                reader.SkipValue();
                continue;
            }

            reader.BeginObject();
            while (reader.NextProperty(out string name))
            {
                bool? byId = null;
                reader.BeginObject();
                while (reader.NextProperty(out string value))
                {
                    if (value is "id" or "parts")
                        byId ??= value == "id";
                    reader.SkipValue();
                }

                names.Add((name, byId));
            }
        }

        reader.End();
        return names;
    }

    /// <summary>The tree's own values of the name <paramref name="name"/>, as its list gives them; null for a name it has not.</summary>
    /// <param name="name">The picture's name.</param>
    private PictureNameData? Own(string name)
    {
        if (_ids.TryGetValue(name, out var shown))
        {
            return new PictureNameData
            {
                Id = shown.Id.ToString("x16", System.Globalization.CultureInfo.InvariantCulture),
                Turn = (int)shown.Turn,
                Size = [_sizes[name].X, _sizes[name].Y],
            };
        }

        if (!_parts.TryGetValue(name, out PicturePart[]? parts))
            return null;
        return new PictureNameData
        {
            Size = [_sizes[name].X, _sizes[name].Y],
            Parts = [.. parts.Select(part => new PicturePartData
            {
                Picture = part.Picture, X = part.At.X, Y = part.At.Y, Turn = (int)part.Turn,
                From = part.From is { } from ? [from.Position.X, from.Position.Y, from.Size.X, from.Size.Y] : null,
            })],
        };
    }

    /// <summary>Reads each name's id and turn, or the parts it is drawn from, and its size from the list file <paramref name="text"/>, named <paramref name="source"/>.</summary>
    /// <param name="text">The list's JSON.</param>
    /// <param name="source">What the list is called in an error.</param>
    private static (Dictionary<string, (ulong Id, PictureTurn Turn)> Ids, Dictionary<string, Godot.Vector2I> Sizes,
        Dictionary<string, PicturePart[]> Parts) ReadIds(string text, string source)
    {
        var data = new PictureNamesData();
        try
        {
            data.Deserialize(text);
        }
        catch (Engine.Json.JsonReadException exception)
        {
            throw new ContentException(source, exception.Message, exception);
        }

        return ReadIds(data, source);
    }

    /// <summary>
    /// Reads each name's id and turn, or the parts it is drawn from, and its size from <paramref name="data"/>, the list
    /// named <paramref name="source"/>, each name in <paramref name="stored"/> stored in a file or drawn from parts as it says.
    /// </summary>
    /// <param name="data">The list's names and what it gives of each.</param>
    /// <param name="source">What the list is called in an error.</param>
    /// <param name="stored">Whether a name given both an id and parts goes by its id; one not among them, and every one when null, goes by its parts.</param>
    /// <param name="givenBy">Says where a mod gives a name, for an error of it to name; null for the tree's own list.</param>
    private static (Dictionary<string, (ulong Id, PictureTurn Turn)> Ids, Dictionary<string, Godot.Vector2I> Sizes,
        Dictionary<string, PicturePart[]> Parts) ReadIds(PictureNamesData data, string source, IReadOnlyDictionary<string, bool>? stored = null, Func<string, ModPlace?>? givenBy = null)
    {
        var ids = new Dictionary<string, (ulong Id, PictureTurn Turn)>(StringComparer.Ordinal);
        var sizes = new Dictionary<string, Godot.Vector2I>(StringComparer.Ordinal);
        var drawn = new Dictionary<string, PicturePart[]>(StringComparer.Ordinal);
        foreach ((string name, PictureNameData picture) in data.Pictures)
        {
            if (picture.Size is not [int wide, int high] || wide <= 0 || high <= 0)
            {
                throw Wrong(source,
                    $"gives the picture {name} a size that is not its width and height, each a whole number above 0.", givenBy, name);
            }

            sizes[name] = new Godot.Vector2I(wide, high);
            if (picture.Parts is { } parts && stored?.GetValueOrDefault(name, false) != true)
            {
                drawn[name] = [.. parts.Select(part => PartOf(name, part, source, givenBy))];
                continue;
            }

            if (picture.Id is not { Length: IdDigits } id
                || !ulong.TryParse(id, System.Globalization.NumberStyles.AllowHexSpecifier, null, out ulong number))
            {
                throw Wrong(source,
                    $"gives the picture {name} the id \"{picture.Id}\", not {IdDigits} hexadecimal digits.", givenBy, name);
            }

            if (picture.Turn is not { } turn || (turn & ~(int)PictureTurns.Every) != 0)
            {
                throw Wrong(source,
                    $"gives the picture {name} the turn {picture.Turn}, which is not the turns' three flags.", givenBy, name);
            }

            ids[name] = (number, (PictureTurn)turn);
        }

        return (ids, sizes, drawn);
    }

    /// <summary>A part of the picture <paramref name="name"/> as the list <paramref name="source"/> gives it.</summary>
    /// <param name="name">The name of the picture drawn, which an error names.</param>
    /// <param name="part">The part as the list writes it; one that gives no turn is drawn as it is.</param>
    /// <param name="source">What the list is called in an error.</param>
    /// <param name="givenBy">Says where a mod gives a name, for an error of it to name; null for the tree's own list.</param>
    private static PicturePart PartOf(string name, PicturePartData part, string source, Func<string, ModPlace?>? givenBy)
    {
        if (part.Picture.Length == 0)
            throw Wrong(source, $"draws the picture {name} from a part that names no picture.", givenBy, name);
        int turn = part.Turn ?? 0;
        if ((turn & ~(int)PictureTurns.Every) != 0)
        {
            throw Wrong(source,
                $"turns a part of the picture {name} by {part.Turn}, which holds more than the turns' three flags.", givenBy, name);
        }

        Godot.Rect2I? from = part.From switch
        {
            null => null,
            [int left, int top, int wide and > 0, int high and > 0] => new Godot.Rect2I(left, top, wide, high),
            _ => throw Wrong(source,
                $"draws the picture {name} from a piece of {part.Picture} that is not given as its left, top, width and height.", givenBy, name),
        };
        return new PicturePart(part.Picture, new Godot.Vector2I(part.X, part.Y), (PictureTurn)turn, from);
    }

    /// <summary>Whether a picture is named <paramref name="name"/>.</summary>
    /// <param name="name">A path in the tree ending ".png".</param>
    public bool Has(string name) => _ids.ContainsKey(name) || _parts.ContainsKey(name) || TryLaid(name, out _);

    /// <summary>
    /// The parts the picture named <paramref name="name"/> is drawn from, in the order they are drawn, each over those
    /// before it; null for a picture stored in a file, or where no picture is named so.
    /// </summary>
    /// <param name="name">The picture's name.</param>
    public IReadOnlyList<PicturePart>? PartsOf(string name) =>
        _parts.TryGetValue(name, out PicturePart[]? parts) ? parts : TryLaid(name, out var laid) ? laid.Parts : null;

    /// <summary>The name of every picture stored in a file; those drawn from parts are not among them (<see cref="PartsOf"/>).</summary>
    public IEnumerable<string> All => _ids.Keys;

    /// <summary>
    /// The file, a path within the tree, of the picture named <paramref name="name"/>, which a mod laid over the tree may
    /// hold in its place; null where none is.
    /// </summary>
    /// <param name="name">The picture's name; one drawn from parts has no file.</param>
    public string? FileOf(string name) => _ids.TryGetValue(name, out var shown) ? FileOf(shown.Id) : null;

    /// <summary>
    /// The size, in the game's pixels, the picture named <paramref name="name"/> is drawn at, whatever size its file is
    /// (#4759): a file redrawn at a higher resolution shows its finer detail at the size of the picture it was drawn over.
    /// Null where no picture is named so.
    /// </summary>
    /// <param name="name">The picture's name.</param>
    public Godot.Vector2I? SizeOf(string name) => _sizes.TryGetValue(name, out Godot.Vector2I size) ? size
        : name.StartsWith(LaidFolder, StringComparison.Ordinal) && TryLaid(name[..name.IndexOf('.', LaidFolder.Length)] + Ending, out var laid) ? laid.Size : null;

    /// <summary>The turn that makes the picture named <paramref name="name"/> from its file (<see cref="FileOf(string)"/>); none where no picture is named so.</summary>
    /// <param name="name">The picture's name.</param>
    public PictureTurn TurnOf(string name) => _ids.TryGetValue(name, out var shown) ? shown.Turn : PictureTurn.None;

    /// <summary>The file of the picture whose id is <paramref name="id"/>, in a folder of the ids beginning with its first two digits.</summary>
    /// <param name="id">The id, written as sixteen hexadecimal digits in the file's name.</param>
    /// <returns>The file's path in the tree.</returns>
    private static string FileOf(ulong id)
    {
        string digits = id.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        return $"pictures/{digits[..2]}/{digits}.png";
    }

    /// <summary>
    /// The names of the picture named <paramref name="name"/>: every name that shows its pixels, the same way round, itself
    /// among them; itself alone where it is the only one, or where no picture is named so.
    /// </summary>
    /// <param name="name">The picture's name.</param>
    public IReadOnlyList<string> Sharing(string name) => _ids.TryGetValue(name, out var shown) ? _named.Value[shown] : [name];
}

/// <summary>
/// One part of a picture drawn from parts: the picture drawn, stored in a file, where its corner lies from the
/// whole's in the game's pixels, the turn it is drawn by on top of its own, and the piece of the picture it is, all of it
/// when null.
/// </summary>
/// <param name="Picture">The name of the picture drawn.</param>
/// <param name="At">Where its top left corner lies from the whole's, in the game's pixels.</param>
/// <param name="Turn">The turn it is drawn by, on top of the one that makes it from its file.</param>
/// <param name="From">The piece of it that is drawn, in the game's pixels; null for all of it.</param>
public sealed record PicturePart(string Picture, Godot.Vector2I At, PictureTurn Turn, Godot.Rect2I? From);

/// <summary>A mod's list of the pictures' names, laid over the tree's (<see cref="PictureNames.LaidOver"/>): each name with what of it the mod gives.</summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A mod's list of names is the list's own form (PictureNamesData), every part of it given or not; this is how a part of one is read, to lay it over the lists beneath.")]
internal sealed partial class PictureNamesLayer
{
    /// <summary>The names it gives, each with what of it it gives.</summary>
    public Dictionary<string, PictureNameLayer>? Pictures { get; set; }
}

/// <summary>What a mod's list gives of a name (<see cref="PictureNameData"/>): any of it, the rest the lists' beneath.</summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A name in a mod's list is the list's own form (PictureNameData), every part of it given or not; this is how a part of one is read, to lay it over the lists beneath.")]
internal sealed partial class PictureNameLayer
{
    /// <summary>The id of its file, where it is stored in one.</summary>
    public string? Id { get; set; }

    /// <summary>The turns of its file it is shown by.</summary>
    public int? Turn { get; set; }

    /// <summary>Its width and height.</summary>
    public List<int>? Size { get; set; }

    /// <summary>The parts it is drawn from, where it is drawn from parts.</summary>
    public List<PicturePartData>? Parts { get; set; }
}
