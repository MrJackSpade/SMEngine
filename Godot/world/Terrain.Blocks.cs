using Engine.Collision;
using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.World;

public partial class Terrain
{
    /// <summary>
    /// The places the room's objects share (<see cref="RoomObjectPlaces"/>), which a block's reaction takes one of; the
    /// room gives the terrain its own as it is set up. A terrain with none keeps no count.
    /// </summary>
    public RoomObjectPlaces Places { get; private set; } = new(0);

    /// <summary>Has the terrain keep what stands in its blocks in the room's places.</summary>
    /// <param name="places">The room's places.</param>
    public void KeepPlacesIn(RoomObjectPlaces places) => Places = places ?? throw new ArgumentNullException(nameof(places));

    /// <summary>
    /// Whether <paramref name="block"/> stands in the way: it is solid, and one a room object holds up holds a place or
    /// could take one. With every place held and none its own it is as air.
    /// </summary>
    /// <param name="block">The block, asked whether it is solid now and by which it may already hold a place.</param>
    private bool Stands(Block block) => block.IsSolid && (!block.Type.HeldByRoomObject || Places.Holds(block) || !Places.IsFull);

    /// <summary>
    /// Tells the terrain the player's body met <paramref name="blocks"/> on this update: each a room object holds up
    /// takes a place as it is met, which it keeps while its reaction is under way.
    /// </summary>
    /// <param name="blocks">The blocks met; one broken already takes no place.</param>
    public void Meet(IEnumerable<Block> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        foreach (Block block in blocks)
        {
            if (block.Type.HeldByRoomObject && !block.Broken)
                Places.TakeFor(block);
        }
    }

    /// <summary>The intact blocks <paramref name="rect"/> overlaps.</summary>
    /// <param name="rect">A part of the room, in its pixels.</param>
    public IReadOnlyList<Block> BlocksIn(PixelRect rect) =>
        _blocks.Where(block => !block.Broken && rect.Overlaps(block.Rect)).ToList();

    /// <summary>
    /// The first intact block <paramref name="rect"/> overlaps, in the order of <see cref="BlocksIn"/>, that
    /// <paramref name="matches"/> says is one; none where none is. It makes nothing as it looks.
    /// </summary>
    public Block? FirstBlockIn(PixelRect rect, Func<Block, bool> matches)
    {
        ArgumentNullException.ThrowIfNull(matches);
        foreach (Block block in _blocks)
        {
            if (!block.Broken && rect.Overlaps(block.Rect) && matches(block))
                return block;
        }

        return null;
    }

    /// <summary>
    /// Lands a hit on the terrain within <paramref name="area"/>. Each intact block there is revealed if the hit carries
    /// a kind that reveals it, and broken if it carries a kind that breaks it. A block broken goes on standing in the
    /// way until the terrain's own step (<see cref="StepChanges"/>), which comes after the player has moved: what struck it
    /// earlier in the update, a shot or a burst, has not opened it to that update's moves. A hit that opens the way
    /// <paramref name="atOnce"/> leaves nothing standing, as what a body breaks by moving into it does. Where
    /// <paramref name="breaks"/> says no of a block's type, the hit does not break it though its kinds would, and raises
    /// nothing for it. Returns the blocks broken.
    /// </summary>
    /// <param name="hit">What lands, whose kinds say which blocks it reveals and which it breaks.</param>
    /// <param name="area">Where it lands, in the room's pixels.</param>
    /// <param name="atOnce">Whether a block broken stops nothing from now on, not only from the terrain's step.</param>
    /// <param name="breaks">Says whether the hit may break a type of block its kinds would; null to let it break every one.</param>
    public IReadOnlyList<Block> TakeHit(Hit hit, PixelRect area, bool atOnce = false, Func<BlockType, bool>? breaks = null)
    {
        var broken = new List<Block>();
        foreach (Block block in BlocksIn(area))
        {
            bool breaking = hit.CarriesAny(block.Type.BrokenBy) && (breaks?.Invoke(block.Type) ?? true);
            // A block reacts by a room object it raises, which takes one of the room's places: with none free it does
            // not react at all.
            bool reacts = (block.Hidden && hit.CarriesAny(block.Type.HiddenUntil)) || breaking;
            if (reacts && !Places.TakeFor(block))
                continue;
            // A block uncovered and left standing looks different from then on, as one broken does.
            if (block.Hidden && hit.CarriesAny(block.Type.HiddenUntil))
            {
                block.Reveal();
                _changedSinceShown.UnionWith(TilesOf(block.Rect));
            }

            if (breaking)
            {
                block.Break(standsYet: !atOnce);
                NoteBroken(block, hit);
                broken.Add(block);
                _changedSinceShown.UnionWith(TilesOf(block.Rect));
            }
        }

        return broken;
    }

    /// <summary>
    /// Breaks every intact block in the tile at <paramref name="column"/>, <paramref name="row"/>, whatever breaks it, as one
    /// broken in another game played online with this one is broken here (#5937): each as a hit that breaks it would, its fact
    /// recorded and its sound heard, and standing in the way until the terrain's own step. A block that reacts by a room object
    /// it raises is not broken where the room has no place free for one, as a hit would not break it. Returns the blocks broken.
    /// </summary>
    /// <param name="column">The tile's column.</param>
    /// <param name="row">The tile's row.</param>
    public IReadOnlyList<Block> BreakTile(int column, int row)
    {
        var broken = new List<Block>();
        foreach (Block block in BlocksIn(new PixelRect(column * TileSize, row * TileSize, TileSize, TileSize)))
        {
            if (!Places.TakeFor(block))
                continue;
            block.Break(standsYet: true);
            NoteBroken(block, null);
            broken.Add(block);
            _changedSinceShown.UnionWith(TilesOf(block.Rect));
        }

        return broken;
    }

    /// <summary>
    /// Lands a hit on the second block of the tile at <paramref name="column"/>, <paramref name="row"/>: the block
    /// the layout gives the tile beside its own (<see cref="TerrainLayout.SecondBlocks"/>), if any, and if the hit
    /// breaks it. No plain hit lands there: only what asks for it by this. Each such hit sets off a reaction of its
    /// own, whatever the ones before it are doing, as the second block is never changed by them: a block made for the
    /// hit, which takes one of the room's object places and lives out its breaking and regrowing holding it. The tile
    /// shows the reaction's pictures while it lives, the latest's where several do (#4388); nothing else of the tile
    /// changes. With no place free nothing comes of the hit.
    /// </summary>
    public void TakeHitOnSecondBlock(Hit hit, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ContentLibrary content = _content ?? throw new InvalidOperationException("The terrain has no layout loaded.");
        if (!Layout.SecondBlocks.TryGetValue((column, row), out string? file))
            return;
        if (!_blockTypes.TryGetValue(file, out BlockType? type))
            _blockTypes[file] = type = BlockType.Read(content, file);
        if (!hit.CarriesAny(type.BrokenBy))
            return;
        var reaction = new Block(type, new PixelRect(column * TileSize, row * TileSize, TileSize, TileSize));
        if (!Places.TakeFor(reaction))
            return;
        reaction.Break(standsYet: true);
        NoteBroken(reaction, hit);
        _secondBlockReactions.Add(reaction);
        _changedSinceShown.UnionWith(TilesOf(reaction.Rect));
    }

    /// <summary>
    /// Tells the terrain that what lay in the blocks of <paramref name="area"/> is taken: a broken one that regrows anew
    /// once so (<see cref="BlockType.RegrowsAfterTaken"/>) starts its regrowth over, open until it stands again.
    /// </summary>
    /// <param name="area">Where what was taken lay, in the room's pixels.</param>
    public void TakeFrom(PixelRect area)
    {
        // A block broken to reach what lay in it is broken still: it is looked for among them all.
        foreach (Block block in _blocks)
        {
            if (block.Broken && area.Overlaps(block.Rect))
                block.TakeWhatLiesInIt();
        }
    }

    /// <summary>Tells the terrain something stands with its feet along <paramref name="feet"/>'s bottom edge.</summary>
    /// <param name="feet">The body that stands, in the room's pixels; the row of pixels just below it is what it stands on.</param>
    public void StandOn(PixelRect feet)
    {
        // What stands on a block meets it: one a room object holds up takes its place, and gives way only by it.
        foreach (Block block in BlocksIn(new PixelRect(feet.Left, feet.Bottom, feet.Width, 1)))
        {
            if (block.Type.HeldByRoomObject && !Places.TakeFor(block))
                continue;
            block.StandOn();
        }
    }

    /// <summary>Tells the terrain that a line has latched onto <paramref name="block"/>.</summary>
    /// <param name="block">What the line now holds, told so itself (<see cref="Block.LatchOnto"/>).</param>
    public void LatchedOnto(Block block)
    {
        ArgumentNullException.ThrowIfNull(block);
        block.LatchOnto();
    }

    /// <summary>
    /// Tells the terrain that a line latched onto <paramref name="block"/> has let go. A block that can be latched
    /// onto only once breaks, unless it is one that breaks so long after it was latched onto.
    /// </summary>
    /// <param name="block">What the line held; one broken meanwhile is left as it is.</param>
    public void LetGoOf(Block block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Type.Contact != BlockContact.LatchOnce || block.Broken || block.Type.LatchedUpdates > 0)
            return;
        block.Break();
        NoteBroken(block, by: null);
        _changedSinceShown.UnionWith(TilesOf(block.Rect));
    }

    /// <summary>
    /// Keeps the sound of a block that has just broken, under a hit or under nothing that is one, to be asked for, and tells
    /// the looks of its room of each of its tiles where any is told what happens (#5311).
    /// </summary>
    /// <param name="block">What broke, whose type says how it sounds and what fact it records.</param>
    /// <param name="by">The hit that broke it, which may choose the sound; null where it gave way or was let go of.</param>
    private void NoteBroken(Block block, Hit? by)
    {
        if (GetParent() is Room { TellsLooks: true } room)
            TellBroken(room, block, by);
        string sound = block.Type.BreakSoundFor(by);
        if (sound.Length > 0)
            _breakSounds.Add((sound, block));
        // Its fact is recorded as it breaks only where it shows no breaking; one that does records it after the last
        // picture of that has shown.
        if (block.Type.Records.Length > 0 && block.Type.Breaking is null)
            _brokenFacts.Add(block.Type.Records);
    }

    /// <summary>The facts the blocks that broke since this was last asked record, for the room to record.</summary>
    public IReadOnlyList<string> TakeBrokenFacts()
    {
        string[] facts = [.. _brokenFacts];
        _brokenFacts.Clear();
        return facts;
    }

    /// <summary>
    /// Tells the looks of <paramref name="room"/> that <paramref name="block"/> broke under <paramref name="by"/>, once for each
    /// of its tiles, at the tile's middle, with the picture it stood in and its colours: those of the picture last drawn there,
    /// as its breaking is drawn after; and the kinds of the hit that broke it.
    /// </summary>
    /// <param name="room">The room the terrain is of, through which its looks are told.</param>
    /// <param name="block">What broke, its tiles not yet drawn again.</param>
    /// <param name="by">The hit that broke it; null for none, told as no kinds.</param>
    private void TellBroken(Room room, Block block, Hit? by)
    {
        int size = TileSize;
        IReadOnlyList<string> kinds = by is null ? [] : [.. by.Kinds.Select(kind => kind.Name)];
        for (int top = block.Rect.Top; top < block.Rect.Bottom; top += size)
        {
            for (int left = block.Rect.Left; left < block.Rect.Right; left += size)
            {
                var facts = new Engine.Looks.BreakFacts(Engine.Looks.LookColour.Of(ColoursShownAt(left, top)), Engine.Looks.LookRect.Of(block.Rect),
                    PictureDrawnAt(left, top), kinds);
                room.Signal(Engine.Looks.LookSignals.BlockBroke, PixelPosition.FromWhole(left + size / 2, top + size / 2), facts);
            }
        }
    }

    /// <summary>Makes a fresh block for every block tile in place. A block of several tiles is named by its top-left tile.</summary>
    private void RebuildBlocks()
    {
        ContentLibrary content = _content ?? throw new InvalidOperationException("The terrain has no layout loaded.");
        // A block that is still where it was, and still the same type, keeps its state through a patch.
        var before = _blocks.ToDictionary(block => (block.Rect, block.Type));
        _blocks.Clear();
        _blockAt = _tiles.Select(row => new Block?[row.Length]).ToArray();
        int size = TileSize;
        for (int row = 0; row < _tiles.Length; row++)
        {
            for (int column = 0; column < _tiles[row].Length; column++)
            {
                TileDefinition tile = _tiles[row][column];
                if (tile.Kind != TileKind.Block || _blockAt[row][column] is not null)
                    continue;
                if (!_blockTypes.TryGetValue(tile.Block, out BlockType? type))
                    _blockTypes[tile.Block] = type = BlockType.Read(content, tile.Block);
                if (row + tile.BlockHeight > _tiles.Length || column + tile.BlockWidth > _tiles[row].Length)
                    throw new ContentException(LayoutFile, $"the block at column {column}, row {row} runs off the layout.");

                var rect = new PixelRect(column * size, row * size, tile.BlockWidth * size, tile.BlockHeight * size);
                Block block = before.TryGetValue((rect, type), out Block? kept) ? kept : new Block(type, rect);
                _blocks.Add(block);
                for (int y = 0; y < tile.BlockHeight; y++)
                {
                    // Each tile it covers keeps its own picture; the block only says how solid they are and what they show of it.
                    for (int x = 0; x < tile.BlockWidth; x++)
                        _blockAt[row + y][column + x] = block;
                }
            }
        }
    }
}
