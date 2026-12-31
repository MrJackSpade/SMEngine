using System.Text;
using Engine.Core;
using Engine.Values;

namespace Engine.Mods;

/// <summary>
/// A mod's store of its own (#5928): text kept by text, as a login token or a profile, kept with the player's files
/// (<see cref="PlayerFiles.PathOfPlay"/>, beside the saves, the mods and the options) and never in a save. It may hold as
/// many bytes as the mod's manifest says, keys and values as UTF-8, which the player approved (#5922); a write that would
/// take it past them fails. Its code knows no file: it reads and writes by key alone.
/// </summary>
public sealed class ModStore
{
    /// <summary>The folder of the player's files the mods' stores are kept in, each in a file named for its mod.</summary>
    public const string Folder = "mod-data";

    /// <summary>The file it is kept in.</summary>
    private readonly string _file;

    /// <summary>The most bytes it may hold.</summary>
    private readonly int _most;

    /// <summary>What it holds.</summary>
    private readonly ModStoreData _data = new();

    /// <summary>How many bytes it holds now.</summary>
    private int _held;

    /// <summary>The store of the mod <paramref name="id"/>, which may hold <paramref name="most"/> bytes, as it is kept.</summary>
    /// <param name="id">The mod's id, which names its file.</param>
    /// <param name="most">The most bytes it may hold, as its manifest says.</param>
    /// <exception cref="InvalidDataException">What is kept holds more than that.</exception>
    public ModStore(string id, int most)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        (_file, _most) = (Path.Combine(PlayerFiles.PathOfPlay(Folder), id + ".json"), most);
        if (File.Exists(_file))
            _data.Deserialize(File.ReadAllText(_file));
        _held = _data.Values.Sum(static pair => SizeOf(pair.Key, pair.Value));
        if (_held > most)
            throw new InvalidDataException($"The mod's store holds {_held} bytes, and its manifest gives it {most}.");
    }

    /// <summary>What is kept under <paramref name="key"/>; null for nothing.</summary>
    /// <param name="key">The key.</param>
    public string? Read(string key) => _data.Values.GetValueOrDefault(key);

    /// <summary>Keeps <paramref name="value"/> under <paramref name="key"/>, in place of what was, and writes the store at once.</summary>
    /// <param name="key">The key, not empty.</param>
    /// <param name="value">What is kept; null to keep nothing under it.</param>
    /// <exception cref="ArgumentException">The key is empty, or the store would hold more than the mod's manifest gives it.</exception>
    public void Write(string key, string? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        int before = _data.Values.TryGetValue(key, out string? was) ? SizeOf(key, was) : 0;
        int held = _held - before + (value is null ? 0 : SizeOf(key, value));
        if (held > _most)
            throw new ArgumentException($"The store would hold {held} bytes, and the mod's manifest gives it {_most}.");
        if (value is null)
            _data.Values.Remove(key);
        else
            _data.Values[key] = value;
        _held = held;
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, _data.Serialize());
    }

    /// <summary>How many bytes a key and its value take, as UTF-8.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">Its value.</param>
    private static int SizeOf(string key, string value) => Encoding.UTF8.GetByteCount(key) + Encoding.UTF8.GetByteCount(value);
}
