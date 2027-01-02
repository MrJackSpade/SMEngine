using Engine.Content;
using Engine.Core;
using Engine.Values;

namespace Engine.Mods;

/// <summary>
/// What the player has allowed mods to reach and keep (#5922): a mod that gives a host or storage in its manifest is asked
/// about the first time it is played with, and again whenever its manifest changes, and until the player allows it, its
/// connection and its store fail as it uses them. The answers are kept on the device alone (<see cref="PlayerFiles.PathOf"/>),
/// not with the options, so that a copy of the game taken elsewhere asks again.
/// </summary>
public sealed class ModApprovals
{
    /// <summary>The file the answers are kept in, on the device.</summary>
    public const string File = "mod-approvals.json";

    /// <summary>The answers as they are kept.</summary>
    private readonly ModApprovalsData _data;

    /// <summary>The mods the player was asked about since the game started and did not allow, each by its manifest's digest then: not asked again until the game starts again.</summary>
    private readonly Dictionary<string, string> _refused = new(StringComparer.Ordinal);

    /// <summary>The answers kept on the device, none where none are kept yet.</summary>
    public ModApprovals()
    {
        _data = new ModApprovalsData();
        string file = PlayerFiles.PathOf(File);
        if (System.IO.File.Exists(file))
            _data.Deserialize(System.IO.File.ReadAllText(file));
    }

    /// <summary>Whether <paramref name="mod"/> asks for anything the player approves: a host, or storage.</summary>
    /// <param name="mod">An installed mod.</param>
    public static bool Asks(InstalledMod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        return mod.Manifest.Host is not null || mod.Manifest.Storage is not null;
    }

    /// <summary>Whether the player has allowed <paramref name="mod"/> what its manifest asks for, as its manifest is now.</summary>
    /// <param name="mod">An installed mod that asks for something (<see cref="Asks"/>).</param>
    public bool Allows(InstalledMod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        return _data.Allowed.TryGetValue(mod.Id, out string? allowed) && allowed == DigestOf(mod);
    }

    /// <summary>
    /// The mods of <paramref name="mods"/> played with now that ask for something the player has not allowed as their manifests
    /// are now, nor refused since the game started: those to ask about, in the order the mods are listed.
    /// </summary>
    /// <param name="mods">The mods installed.</param>
    public IReadOnlyList<InstalledMod> ToAsk(InstalledMods mods)
    {
        ArgumentNullException.ThrowIfNull(mods);
        return [.. mods.All.Where(mod => mods.IsPlayedWith(mod) && Waits(mod))];
    }

    /// <summary>
    /// Whether <paramref name="mod"/> waits for the player's answer (#5941): it asks for something the player has neither allowed as
    /// its manifest is now nor refused since the game started. Its online code is not run while it waits, so that nothing of it
    /// fails before the player has answered.
    /// </summary>
    /// <param name="mod">An installed mod.</param>
    public bool Waits(InstalledMod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        return Asks(mod) && !Allows(mod) && !(_refused.TryGetValue(mod.Id, out string? refused) && refused == DigestOf(mod));
    }

    /// <summary>The player allows <paramref name="mod"/> what its manifest asks for, as its manifest is now: kept on the device at once.</summary>
    /// <param name="mod">The mod asked about.</param>
    public void Allow(InstalledMod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        _data.Allowed[mod.Id] = DigestOf(mod);
        _refused.Remove(mod.Id);
        System.IO.File.WriteAllText(PlayerFiles.PathOf(File), _data.Serialize());
    }

    /// <summary>The player does not allow <paramref name="mod"/> what it asks for: it is not asked about again until the game starts again, or its manifest changes.</summary>
    /// <param name="mod">The mod asked about.</param>
    public void Refuse(InstalledMod mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        _refused[mod.Id] = DigestOf(mod);
    }

    /// <summary>
    /// A digest of <paramref name="mod"/>'s manifest's text as it is in its folder now, which changes with any change of it: its
    /// SHA-256, worked out by Godot (<see cref="TextHash"/>), since .NET's aborts the game on Android.
    /// </summary>
    /// <param name="mod">An installed mod.</param>
    private static string DigestOf(InstalledMod mod) =>
        Convert.ToHexString(TextHash.Of(System.IO.File.ReadAllText(Path.Combine(mod.Folder, InstalledMods.ManifestFile))));
}
