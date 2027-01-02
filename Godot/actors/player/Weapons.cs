using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// The player's weapons: which is selected, its charge and cooldown, its cost, the limit on its live shots, and
/// launching its projectiles with a hit made from the weapon and whatever equipment is switched on. The game supplies
/// each weapon.
/// </summary>
public sealed class Weapons
{
    /// <summary>The weapons the player has, in the order they were added.</summary>
    private readonly List<WeaponStats> _weapons = [];

    /// <summary>The shots each weapon has out, by the weapon's name; those ended are dropped as the cooldown is next stepped.</summary>
    private readonly Dictionary<string, List<Projectile>> _live = new(StringComparer.Ordinal);

    /// <summary>The weapons, with the plain count of what is out of their pools.</summary>
    public Weapons()
        : this(new ShotPools())
    {
    }

    /// <summary>The weapons, their pools counted by <paramref name="pools"/>.</summary>
    public Weapons(ShotPools pools)
    {
        ArgumentNullException.ThrowIfNull(pools);
        Pools = pools;
        pools.BelongTo(this);
    }

    /// <summary>The count of what is out of each pool the weapons share.</summary>
    public ShotPools Pools { get; }

    /// <summary>How many of <paramref name="pool"/>'s count are held.</summary>
    public int PlacesHeld(string pool) => Pools.Held(pool);

    /// <summary>
    /// How many of <paramref name="pool"/>'s count are counted as held (<see cref="ShotPools.Counted"/>). What may be
    /// fired, and what a game lets loose into the pool's room, go by this.
    /// </summary>
    public int PlacesCounted(string pool) => Pools.Counted(pool);

    /// <summary>How many <paramref name="pool"/> has room for, as the weapons that share it give it.</summary>
    /// <exception cref="InvalidOperationException">No weapon shares the pool.</exception>
    public int PlacesIn(string pool) =>
        (_weapons.FirstOrDefault(weapon => weapon.Pool == pool) ?? throw new InvalidOperationException($"No weapon shares the pool \"{pool}\".")).MaxLive;


    /// <summary>The updates left to wait before the next shot, whichever weapon fires it.</summary>
    private Countdown _cooldown = Countdown.Over;

    /// <summary>Which of the weapons is selected, by its place among them.</summary>
    private int _selected;

    /// <summary>What <see cref="ChargedFor"/> says.</summary>
    private int _chargedFor;

    /// <summary>For a weapon that repeats while held and does not charge: how many updates it has been held since it last fired.</summary>
    private int _heldFor;

    /// <summary>The weapons the player has, in the order they were added.</summary>
    public IReadOnlyList<WeaponStats> All => _weapons;

    /// <summary>The selected weapon, or null when the player has none.</summary>
    public WeaponStats? Selected => _weapons.Count > 0 ? _weapons[_selected] : null;

    /// <summary>How many updates the attack has been held toward a charged shot.</summary>
    public int ChargedFor => _chargedFor;

    /// <summary>How many times a weapon has fired since the weapons were made, and the name of the last that did: for what shows a shot, as the HUD does.</summary>
    public (int Count, string Last) Firings { get; private set; } = (0, "");

    /// <summary>Whether a charged shot is ready to be let go.</summary>
    public bool IsCharged => Selected is { ChargeUpdates: > 0 } weapon && _chargedFor >= weapon.ChargeUpdates;

    /// <summary>Gives the player a weapon.</summary>
    /// <param name="weapon">The weapon, which must give its pool as many places as the others that share it do.</param>
    public void Add(WeaponStats weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        if (_weapons.FirstOrDefault(other => other.Pool == weapon.Pool && other.MaxLive != weapon.MaxLive) is { } other)
            throw new InvalidOperationException(
                $"The weapons \"{other.Name}\" and \"{weapon.Name}\" share the pool \"{weapon.Pool}\" and give it {other.MaxLive} and {weapon.MaxLive} places.");
        _weapons.Add(weapon);
    }

    /// <summary>
    /// The player's weapons as their data now gives them, read again as what is laid over the assets changed: each in
    /// place of the weapon of its name, the selection, the charge and the wait standing as they were.
    /// </summary>
    /// <param name="weapons">Every weapon the player has, in the order they have them.</param>
    /// <exception cref="InvalidOperationException">They are not the weapons the player has, each in its place.</exception>
    public void ReadAgain(IReadOnlyList<WeaponStats> weapons)
    {
        ArgumentNullException.ThrowIfNull(weapons);
        if (!weapons.Select(weapon => weapon.Name).SequenceEqual(_weapons.Select(weapon => weapon.Name), StringComparer.Ordinal))
            throw new InvalidOperationException(
                $"The weapons read again, {string.Join(", ", weapons.Select(weapon => weapon.Name))}, are not the player's, {string.Join(", ", _weapons.Select(weapon => weapon.Name))}.");
        _weapons.Clear();
        foreach (WeaponStats weapon in weapons)
            Add(weapon);
    }

    /// <summary>The weapon of the given name.</summary>
    /// <exception cref="ArgumentException">The player has no weapon of that name.</exception>
    /// <param name="name">The weapon's name, as its data gives it.</param>
    public WeaponStats Named(string name) =>
        _weapons.FirstOrDefault(weapon => weapon.Name == name)
        ?? throw new ArgumentException($"The player has no weapon named \"{name}\".", nameof(name));

    /// <summary>
    /// Selects the weapon of the given name. A charge being built is the player's, not the selection's: it stands
    /// through a change of weapon, counted on only while a weapon that charges is selected, until it is let go or
    /// dropped (<see cref="DropCharge"/>).
    /// </summary>
    /// <exception cref="ArgumentException">The player has no weapon of that name.</exception>
    /// <param name="name">The weapon's name, as its data gives it.</param>
    public void Select(string name)
    {
        int index = _weapons.FindIndex(weapon => weapon.Name == name);
        if (index < 0)
            throw new ArgumentException($"The player has no weapon named \"{name}\".", nameof(name));
        if (index == _selected)
            return;
        _selected = index;
        _heldFor = 0;
    }

    /// <summary>
    /// The live shots of the weapon named <paramref name="weapon"/>. One the room has let go of is none of them, though
    /// nothing has forgotten it yet (<see cref="StepCooldown"/>): an elevator's ride takes the player's shots, and
    /// fires nothing.
    /// </summary>
    /// <param name="weapon">The weapon's name; one that has never fired has none.</param>
    public IReadOnlyList<Projectile> LiveOf(string weapon) =>
        _live.TryGetValue(weapon, out List<Projectile>? live) ? [.. live.Where(GodotObject.IsInstanceValid)] : [];

    /// <summary>Throws away any charge being built, as when the player is interrupted.</summary>
    public void DropCharge()
    {
        _chargedFor = 0;
        _heldFor = 0;
    }

    /// <summary>
    /// Plays one update: the cooldown moves on, and the selected weapon fires. One that charges fires a plain shot on
    /// the first update its attack is held, and as the attack is let go a charged one, or a plain one where it had not
    /// charged and the weapon says so. One that does not charge fires on a press, and while held as its data says;
    /// where its data says a press carries over, one kept from the update before (<see cref="Player.IsShotKept"/>)
    /// is a press too.
    /// </summary>
    /// <param name="player">The player who fires.</param>
    /// <param name="input">What they want on this update, of which only the shot is read.</param>
    public void Step(Player player, GameInput input)
    {
        StepCooldown();
        WeaponStats? weapon = Selected;
        // With no weapon to use nothing fires, and a charge already built stands.
        if (weapon is null || !CanUse(weapon, player.Inventory))
            return;

        bool held = player.IsShotHeld(input);
        if (weapon.Charges(player.Inventory))
        {
            _heldFor = 0;
            if (held)
            {
                _chargedFor++;
                if (_chargedFor == 1)
                    Fire(player, weapon, charged: false);
                return;
            }

            if (_chargedFor == 0)
                return;
            bool charged = _chargedFor >= weapon.ChargeUpdates;
            _chargedFor = 0;
            if (charged || weapon.PartChargeFires)
                Fire(player, weapon, charged);
            return;
        }

        // A weapon that does not charge leaves a charge already built as it stands. Its press is this update's, or
        // the one before's where its data says a press carries over.
        bool pressed = player.IsShotPressed(input) || (weapon.PressCarriesOver && player.IsShotKept(input));
        int heldCooldown = weapon.HeldCooldownFor(player.Inventory);
        if (heldCooldown > 0)
        {
            // One that fires for as long as it is held fires only while held, whenever the wait allows. A shot the
            // hold alone fired leaves the longer wait; one the press fired, on its own update or carried to the
            // next, leaves the plain one.
            if (pressed)
                _heldFor = 0;
            if (held && Fire(player, weapon, charged: false) && !pressed)
                _cooldown = Countdown.Of(heldCooldown);
            return;
        }

        if (pressed)
        {
            _heldFor = 0;
            Fire(player, weapon, charged: false);
            return;
        }

        if (!held || weapon.RepeatsEvery == 0)
        {
            _heldFor = 0;
            return;
        }

        _heldFor++;
        if (_heldFor >= weapon.RepeatsEvery && Fire(player, weapon, charged: false))
            _heldFor = 0;
    }

    /// <summary>Makes the player wait at least <paramref name="updates"/> before the next shot, as something that has hold of them does.</summary>
    /// <param name="updates">The least wait, 0 or more; a longer one stands.</param>
    public void WaitAtLeast(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (_cooldown.Remaining < updates)
            _cooldown = Countdown.Of(updates);
    }

    /// <summary>Has the player wait at most <paramref name="updates"/> before the next shot: a longer wait is cut to it, a shorter one left.</summary>
    /// <param name="updates">The most wait, 0 or more.</param>
    public void WaitAtMost(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        if (_cooldown.Remaining > updates)
            _cooldown = Countdown.Of(updates);
    }

    /// <summary>
    /// Sets the wait before the next shot to exactly <paramref name="updates"/>, shorter or longer than it stood, as
    /// something that takes the weapons over for a while does.
    /// </summary>
    /// <param name="updates">The wait, 0 or more.</param>
    public void SetWait(int updates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(updates);
        _cooldown = Countdown.Of(updates);
    }

    /// <summary>
    /// Tells the pools that the player has entered a room (<see cref="ShotPools.EnterRoom"/>).
    /// </summary>
    public void ResetWithRoom() => Pools.EnterRoom();

    /// <summary>Moves the cooldown on by one update and forgets shots that have ended.</summary>
    public void StepCooldown()
    {
        _cooldown = _cooldown.Stepped();
        foreach (List<Projectile> live in _live.Values)
            live.RemoveAll(shot => !GodotObject.IsInstanceValid(shot) || shot.HasEnded);
        Pools.Forget();
    }

    /// <summary>Whether the player can use a weapon: they have its equipment switched on.</summary>
    /// <param name="weapon">The weapon asked about; whether they can pay for its shot is not asked.</param>
    /// <param name="inventory">The player's inventory.</param>
    public static bool CanUse(WeaponStats weapon, Inventory inventory) =>
        weapon.Requires.Length == 0 || inventory.Can(weapon.Requires);

    /// <summary>
    /// Launches a shot of <paramref name="weapon"/> if the cooldown, the live limit and the cost allow it. Returns
    /// whether it was launched.
    /// </summary>
    /// <param name="player">The player who fires, whose aim, muzzle and room the shot takes.</param>
    /// <param name="weapon">The weapon, selected or not.</param>
    /// <param name="charged">Whether it is a charged shot.</param>
    public bool Fire(Player player, WeaponStats weapon, bool charged)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(weapon);

        // A state that launches nothing refuses it before anything else is asked or spent.
        if (!player.State.LaunchesShots)
            return false;

        // The wait holds it back, unless it is one the wait holds only while something of its pools is out.
        if (_cooldown.IsRunning && (weapon.UnwaitedWithNoneOut.Count == 0 || weapon.UnwaitedWithNoneOut.Any(pool => PlacesHeld(pool) > 0)))
            return false;
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        IReadOnlyList<WeaponShot> shots = weapon.ShotsFor(player.Inventory, charged);
        int places = weapon.PlacesTaken > 0 ? weapon.PlacesTaken : shots.Count;
        if (weapon.MaxLive > 0 && PlacesCounted(weapon.Pool) + places > weapon.MaxLive)
            return false;

        // A weapon with a limit of its own is held back by its own firings still out, whatever its pool has free.
        if (weapon.MostOut > 0 && Pools.FiringsOut(weapon.Name) >= weapon.MostOut)
            return false;
        if (weapon.Cost > 0 && !player.Inventory.Spend(weapon.Costs, weapon.Cost))
        {
            // The pools are told, and may have the wait be longer for it.
            if (Pools.CouldNotPay(weapon, places) is > 0 and int longer)
                _cooldown = Countdown.Of(_cooldown.Remaining + longer);

            return false;
        }

        (int across, int down) = player.AimDirection;
        Heading? free = player.FreeHeading;
        Pixels freeSpeed = weapon.SpeedFor(player.Inventory, diagonal: false);
        PixelVelocity velocity = free is { } aimed ? aimed.Velocity(freeSpeed) : VelocityOf(player, weapon, across, down);
        Hit hit = weapon.HitFor(player.Inventory, charged) with { Direction = velocity.OverOneUpdate, Source = player };

        var launched = new List<Projectile>();
        foreach (WeaponShot shot in shots)
        {
            // A shot's projectiles start side by side across its line of travel.
            PixelOffset side = free is { } line ? line.Turned(Heading.PerTurn / 4).OnCircle(Pixels.FromWhole(shot.Side))
                : across != 0 && down == 0
                ? PixelOffset.FromWhole(0, shot.Side)
                : down != 0 && across == 0 ? PixelOffset.FromWhole(shot.Side, 0) : PixelOffset.FromWhole(shot.Side * -across * down, shot.Side);
            Projectile projectile = Make(weapon, shot, player.Room.Content);
            projectile.Launch(hit, player.MuzzlePoint + side, velocity, shot.Projectile, player, free is null ? (across, down) : null);
            if (free is { } heading)
                projectile.Head(heading, freeSpeed);
            player.Room.Spawn(projectile);
            live.Add(projectile);
            launched.Add(projectile);
        }

        Pools.Hold(weapon, launched);

        string sound = weapon.SoundFor(player.Inventory, charged);
        if (sound.Length > 0)
            player.Room.Sounds.Request(sound, channel: "weapons");
        _cooldown = Countdown.Of(weapon.CooldownFor(player.Inventory, charged));
        Firings = (Firings.Count + 1, weapon.Name);
        player.OnFired(weapon, launched);
        return true;
    }

    /// <summary>The speed a weapon gives a shot the player fires the way <paramref name="across"/> and <paramref name="down"/> say.</summary>
    /// <param name="player">The player, whose equipment chooses the speed and whose own movement a shot may inherit.</param>
    /// <param name="weapon">The weapon fired, whose data gives the speed and says whether a shot takes on the player's own.</param>
    /// <param name="across">-1 for left, 1 for right, 0 for neither.</param>
    /// <param name="down">-1 for up, 1 for down, 0 for neither.</param>
    private static PixelVelocity VelocityOf(Player player, WeaponStats weapon, int across, int down)
    {
        Pixels alongAxis = weapon.SpeedFor(player.Inventory, diagonal: across != 0 && down != 0);
        var velocity = new PixelVelocity(alongAxis * across, alongAxis * down);
        return weapon.InheritsSpeed ? player.ShotVelocity(weapon, velocity, across, down) : velocity;
    }

    /// <summary>
    /// Launches one of the player's live shots anew from where it is, the way <paramref name="across"/> and
    /// <paramref name="down"/> say, at the speed its weapon gives a shot fired that way: for a shot that what it hit
    /// turned another way (<see cref="ITurnsShots"/>). It stays the player's, in the place it holds.
    /// </summary>
    /// <param name="player">The player whose shot it is.</param>
    /// <param name="shot">The projectile sent off anew, one of those the weapons count as live.</param>
    /// <param name="across">-1 for left, 1 for right, 0 for neither.</param>
    /// <param name="down">-1 for up, 1 for down, 0 for neither.</param>
    /// <exception cref="InvalidOperationException">The shot is not a live one of the player's weapons.</exception>
    public void LaunchAnew(Player player, Projectile shot, int across, int down)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(shot);
        foreach ((string weapon, List<Projectile> live) in _live)
        {
            if (!live.Contains(shot))
                continue;
            shot.LaunchAnew(VelocityOf(player, Named(weapon), across, down));
            return;
        }

        throw new InvalidOperationException($"The shot \"{shot.Name}\" is to be launched anew and is not a live shot of the player's weapons.");
    }

    /// <summary>
    /// Has a projectile of the player's that is no weapon's shot become one of <paramref name="weapon"/>'s where it
    /// is, flying the way <paramref name="across"/> and <paramref name="down"/> say at the speed the weapon gives a
    /// shot fired that way: the one projectile, the middle one of a shot of several, that the weapon launches with
    /// the equipment <paramref name="on"/> switched on, charged or not, whatever the player has on now. The shot is
    /// a live one of the weapon and holds what places <paramref name="from"/> held among the player's shots, with no
    /// change to how many are held. What becomes of <paramref name="from"/> is its own class's to say. For a
    /// projectile of its own class that what it hit turned another way (<see cref="ITurnsShots"/>) and that goes on
    /// as a plain shot. Returns the shot.
    /// </summary>
    /// <param name="player">The player whose shot it becomes.</param>
    /// <param name="from">The projectile it takes the place of, whose position it is launched from.</param>
    /// <param name="weapon">The weapon whose shot it becomes.</param>
    /// <param name="on">What counts as switched on for it, by the names the weapon's data uses.</param>
    /// <param name="charged">Whether it is the charged shot.</param>
    /// <param name="across">-1 for left, 1 for right, 0 for neither.</param>
    /// <param name="down">-1 for up, 1 for down, 0 for neither.</param>
    public Projectile Become(Player player, Projectile from, WeaponStats weapon, IReadOnlyCollection<string> on, bool charged, int across, int down)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(on);
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        PixelVelocity velocity = VelocityOf(player, weapon, across, down);
        Hit hit = weapon.HitFor(on.Contains, charged) with { Direction = velocity.OverOneUpdate, Source = player };
        IReadOnlyList<WeaponShot> shots = weapon.ShotsFor(on.Contains, charged);
        WeaponShot shot = shots.FirstOrDefault(one => one.Side == 0) ?? shots[0];
        Projectile projectile = Make(weapon, shot, player.Room.Content);
        projectile.Launch(hit, from.Position, velocity, shot.Projectile, player);
        player.Room.Spawn(projectile);
        live.Add(projectile);

        // It takes over what places the other held, in the other's stead.
        Pools.HandOver(from, projectile);

        return projectile;
    }

    /// <summary>
    /// Launches one shot of a weapon as the player's from a place that is not theirs, flying the way
    /// <paramref name="across"/> and <paramref name="down"/> say at the weapon's own speed, with the damage given it: the
    /// one projectile, the middle one of a shot of several, that the weapon launches with the equipment
    /// <paramref name="can"/> answers for switched on. It is a live shot of the weapon, takes its place among the
    /// player's shots, and takes on nothing of the player's own movement; no cost or wait is asked. For what lets
    /// loose a shot of the player's that the player did not fire.
    /// </summary>
    /// <param name="player">The player whose shot it is.</param>
    /// <param name="weapon">The weapon whose shot it is.</param>
    /// <param name="can">Whether what is named, as the weapon's data names it, counts as switched on for it.</param>
    /// <param name="charged">Whether it is the charged shot.</param>
    /// <param name="at">Its centre as it is launched, in the room.</param>
    /// <param name="across">-1 for left, 1 for right, 0 for neither.</param>
    /// <param name="down">-1 for up, 1 for down, 0 for neither.</param>
    /// <param name="damage">The damage its hit does, in place of the weapon's own.</param>
    /// <returns>The projectile, already in the player's room.</returns>
    public Projectile LaunchFrom(Player player, WeaponStats weapon, Func<string, bool> can, bool charged, PixelPosition at, int across, int down, int damage)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(can);
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        Pixels alongAxis = weapon.SpeedFor(can, diagonal: across != 0 && down != 0);
        var velocity = new PixelVelocity(alongAxis * across, alongAxis * down);
        Hit own = weapon.HitFor(can, charged);
        Hit hit = own with { Damage = damage, Direction = velocity.OverOneUpdate, Source = player };
        IReadOnlyList<WeaponShot> shots = weapon.ShotsFor(can, charged);
        WeaponShot shot = shots.FirstOrDefault(one => one.Side == 0) ?? shots[0];
        Projectile projectile = Make(weapon, shot, player.Room.Content);
        projectile.Launch(hit, at, velocity, shot.Projectile, player);
        projectile.WeaponsOwnDamage = own.Damage;
        player.Room.Spawn(projectile);
        live.Add(projectile);
        Pools.Hold(weapon, [projectile]);
        return projectile;
    }

    /// <summary>
    /// Launches one projectile of a weapon by hand, with its own place, speed and settings, counted among that
    /// weapon's live ones. For a player whose weapon can be let loose some way firing does not cover.
    /// </summary>
    /// <param name="player">The player who launches it.</param>
    /// <param name="weapon">The weapon whose plain hit it delivers and whose pool it takes a place in; no cost or wait is asked.</param>
    /// <param name="at">Its centre as it is launched, in the room.</param>
    /// <param name="velocity">Its speed across and down, in pixels an update.</param>
    /// <param name="settings">How it behaves, in place of the weapon's own projectile.</param>
    /// <returns>The projectile, already in the player's room.</returns>
    public Projectile Launch(Player player, WeaponStats weapon, PixelPosition at, PixelVelocity velocity, ProjectileSettings settings)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(settings);
        if (!_live.TryGetValue(weapon.Name, out List<Projectile>? live))
            _live[weapon.Name] = live = [];
        Hit hit = weapon.HitFor(player.Inventory, charged: false) with { Direction = velocity.OverOneUpdate, Source = player };
        Projectile projectile = Make(weapon, player.Room.Content);
        projectile.Launch(hit, at, velocity, settings, player);
        player.Room.Spawn(projectile);
        live.Add(projectile);
        Pools.Hold(weapon, [projectile]);
        return projectile;
    }

    /// <summary>
    /// Makes a weapon's projectile for <paramref name="shot"/>: one of the shot's scene, or of the weapon's, which
    /// <paramref name="content"/> loads once and keeps, or a plain one.
    /// </summary>
    /// <param name="weapon">The weapon fired, whose scene is used where the shot names none.</param>
    /// <param name="shot">The projectile of the shot, whose scene comes before the weapon's.</param>
    /// <param name="content">Where the scene is loaded from.</param>
    private static Projectile Make(WeaponStats weapon, WeaponShot shot, ContentLibrary content) =>
        Make(weapon, shot.Scene.Length > 0 ? shot.Scene : weapon.Scene, content);

    /// <summary>Makes a weapon's projectile: one of its scene, which <paramref name="content"/> loads once and keeps, or a plain one.</summary>
    /// <param name="weapon">The weapon, whose own scene is used.</param>
    /// <param name="content">Where the scene is loaded from.</param>
    private static Projectile Make(WeaponStats weapon, ContentLibrary content) => Make(weapon, weapon.Scene, content);

    /// <summary>Makes a projectile of <paramref name="weapon"/>'s: one of <paramref name="scene"/>, or a plain one where it names none.</summary>
    /// <param name="weapon">The weapon, which an error names.</param>
    /// <param name="scene">The scene's path; empty for a plain projectile.</param>
    /// <param name="content">Where the scene is loaded from.</param>
    private static Projectile Make(WeaponStats weapon, string scene, ContentLibrary content)
    {
        if (scene.Length == 0)
            return new Projectile { Name = "Projectile" };
        Node root = content.LoadScene(scene).Instantiate();
        return root as Projectile
            ?? throw new InvalidOperationException($"The weapon \"{weapon.Name}\"'s projectile scene \"{scene}\" has a {root.GetType().Name} at its root, not a Projectile.");
    }
}
