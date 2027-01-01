using Engine.Input;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>What stands between the player's own members and mods' code: what they carry, hold and do, asked and ordered plainly.</summary>
/// <content>What mods' code is offered of the player that is no member as it stands.</content>
public abstract partial class Player
{
    /// <summary>Whether the equipment the player has on lets them do <paramref name="ability"/>.</summary>
    /// <param name="ability">The ability, by its name, as "high_jump".</param>
    /// <returns>Whether they can.</returns>
    protected virtual bool Can(string ability) => Inventory.Can(ability);

    /// <summary>Whether the player owns <paramref name="equipment"/>.</summary>
    /// <param name="equipment">The equipment, by its name, as "double_jump".</param>
    /// <returns>Whether they own it, switched on or not.</returns>
    protected virtual bool Owns(string equipment) => Inventory.Owns(equipment);

    /// <summary>Gives the player <paramref name="equipment"/>, switched on.</summary>
    /// <param name="equipment">The equipment, by its name, as "double_jump".</param>
    protected virtual void Grant(string equipment) => Inventory.Grant(equipment);

    /// <summary>How much of <paramref name="what"/> the player has: "energy", "rockets" and the others their data
    /// names.</summary>
    /// <param name="what">The amount, by its name, as "rockets".</param>
    /// <returns>How much of it they have now.</returns>
    protected virtual int Amount(string what) => Inventory.Amount(what);

    /// <summary>The most of <paramref name="what"/> the player can hold.</summary>
    /// <param name="what">The amount, by its name, as "rockets".</param>
    /// <returns>The most of it they can hold.</returns>
    protected virtual int Capacity(string what) => Inventory.Capacity(what);

    /// <summary>Gives the player <paramref name="quantity"/> of <paramref name="what"/>, up to the most they can hold.</summary>
    /// <param name="what">The amount, by its name, as "rockets".</param>
    /// <param name="quantity">How much is given.</param>
    protected virtual void Add(string what, int quantity) => Inventory.Add(what, quantity);

    /// <summary>Makes the most of <paramref name="what"/> the player can hold <paramref name="by"/> more, and gives them as much.</summary>
    /// <param name="what">The amount, by its name, as "rockets".</param>
    /// <param name="by">How many more can be held, and are given.</param>
    protected virtual void Expand(string what, int by)
    {
        Inventory.Expand(what, by);
        Inventory.Add(what, by);
    }

    /// <summary>Takes <paramref name="quantity"/> of <paramref name="what"/> from the player, and says whether they had it: where they had not, none is taken.</summary>
    /// <param name="what">The amount, by its name, as "rockets".</param>
    /// <param name="quantity">How much is taken.</param>
    /// <returns>Whether they had it, and it was taken.</returns>
    protected virtual bool Spend(string what, int quantity) => Inventory.Spend(what, quantity);

    /// <summary>Whether the player holds <paramref name="action"/>: "left", "jump", "attack" and the others their bindings name.</summary>
    /// <param name="action">The action, by its name, as "jump".</param>
    /// <returns>Whether it is held on this update.</returns>
    protected virtual bool Holds(string action) => Input.IsHeld(IntentNamed(action));

    /// <summary>Whether the player began to hold <paramref name="action"/> on this update.</summary>
    /// <param name="action">The action, by its name, as "jump".</param>
    /// <returns>Whether it was pressed on this update and not before.</returns>
    protected virtual bool Pressed(string action) => Input.WasPressed(IntentNamed(action));

    /// <summary>The intent named <paramref name="action"/>, which code may ask after.</summary>
    /// <param name="action">Its name.</param>
    /// <returns>The intent.</returns>
    /// <exception cref="ArgumentException">It is a command the game's control schemes alone give, and no intent.</exception>
    protected virtual GameAction IntentNamed(string action)
    {
        var intent = new GameAction(action);
        return Room.Definition.Commands.Contains(intent)
            ? throw new ArgumentException($"\"{action}\" is a command of the game's control schemes, and no intent.", nameof(action))
            : intent;
    }

    /// <summary>The player's speed across and down, an update. Set, it settles their course up or down too (<see cref="BeGivenSpeed"/>).</summary>
    protected virtual PixelVelocity Speed
    {
        get => Velocity;
        set => BeGivenSpeed(value);
    }

    /// <summary>Moves the player across by <paramref name="distance"/> as far as the room lets them, and says whether it stopped them: for a state of code's.</summary>
    /// <param name="distance">How far, in pixels; less than nothing for leftward.</param>
    /// <returns>Whether something stopped them short.</returns>
    [ModName("move_across")]
    protected virtual Collision.MoveResult MoveAcrossFor(Pixels distance) => MoveBodyAcross(distance, BodyMoves);

    /// <summary>Moves the player down by <paramref name="distance"/>, or up where that is less than nothing, as far as the room lets them, and says whether it stopped them: for a state of code's.</summary>
    /// <param name="distance">How far, in pixels; less than nothing for upward.</param>
    /// <returns>Whether something stopped them short.</returns>
    [ModName("move_down")]
    protected virtual Collision.MoveResult MoveDownFor(Pixels distance) => MoveBodyDown(distance, BodyMoves);

    /// <summary>Whether the player is in control of themselves, one thrown up by their own bomb among them: not while a hit throws them, they are dying, or a move of theirs runs its course whatever they press. Held by something, whether they were as it took hold; a hit's throw is stopped by the hold, and does not count.</summary>
    protected virtual bool IsInControl => State is HeldState held ? held.Was is KnockedBackState || held.Was.InControl : Thrown is null && State.InControl;

    /// <summary>Puts the player in the state that is the code <paramref name="file"/>, a path in the mod, until it finishes.</summary>
    /// <param name="file">The file of code, by its path in the mod, as "code/lifted.luau".</param>
    protected virtual void EnterState(string file) => ChangeState(ScriptedState.Of(new NamedCode("state", Room.Content, file), this));
}
