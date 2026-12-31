using Engine.Actors.Components;
using Engine.Collision;
using Engine.Configuration;
using Engine.Content;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

public abstract partial class Player
{
    /// <summary>
    /// Moves the player's middle down by <paramref name="drop"/> whole pixels as they shrink into a smaller form, or as
    /// far as the room leaves room for: the smaller body's own drop, which only the room itself stops. A game says how
    /// the room is felt for.
    /// </summary>
    /// <remarks>Plainly by a move of the body down that only solid ground stops short.</remarks>
    /// <param name="drop">How far, in whole pixels.</param>
    protected internal virtual void DropIntoSmallerForm(int drop) =>
        MoveBodyDown(Pixels.FromWhole(drop), BodyMoves with { StoppedBySolids = false });

    /// <summary>The form named <paramref name="form"/> when the player has one of that name, and otherwise the upright form.</summary>
    /// <param name="form">The form's name, as <see cref="Jumping"/>.</param>
    /// <returns>The form's name.</returns>
    public virtual string FormOr(string form) => HasForm(form) ? form : Standing;

    /// <summary>
    /// Changes the body's form, if the new form fits (<see cref="FitForm"/>), and returns whether the player is in
    /// it. For a change in the midst of a state; the form a state is entered in is the state's to name
    /// (<see cref="PlayerState.EntersIn"/>).
    /// </summary>
    /// <param name="form">The form's name; the one they are in is answered yes at once.</param>
    /// <param name="aroundMiddle">Whether the body keeps its middle where it can, on the ground as in the air.</param>
    /// <param name="atOnce">Whether the body has the form's shape from this moment, and not from the player's next update.</param>
    /// <returns>Whether they are in it.</returns>
    public virtual bool TrySetForm(string form, bool aroundMiddle = false, bool atOnce = false)
    {
        if (form == Form)
            return true;

        // A fitting that answers with another form is taken only where a state is being entered (Admit): here, in
        // the midst of a state, the player stays as they are. One that answers with the form they are already in leaves
        // them in it, where the fitting left them, as one that answers with none does.
        FormFit fit = FitForm(form, aroundMiddle);
        if (fit.Form is not null && fit.Form != form && fit.Form != Form)
            return false;
        if (TakeFit(fit) != form)
            return false;

        // A form asked for at once has its body from this moment, for whatever of the update is left to meet.
        if (atOnce)
            PublishForm();
        return true;
    }

    /// <summary>
    /// Changes the body's form within a state, as <see cref="TrySetForm"/> does, but where the fitting answers with
    /// another form than the one asked for and the one they have, takes that answer, as entering a state does
    /// (<see cref="Admit"/>), and returns the state of that form for the player to go on into, plainly aimed; null
    /// otherwise, the form taken or not.
    /// </summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether the body keeps its middle where it can, on the ground as in the air.</param>
    /// <returns>The state to go on into; null for none.</returns>
    public virtual PlayerState? TakeFormOrItsAnswer(string form, bool aroundMiddle = false)
    {
        if (form == Form)
            return null;
        FormFit fit = FitForm(form, aroundMiddle);
        if (fit.Form is { } answer && answer != form && answer != Form)
        {
            TakeFit(fit);
            Aim = Aim.Forward;
            return StateFor(answer);
        }

        TakeFit(fit);
        return null;
    }

    /// <summary>
    /// Takes <paramref name="form"/> where the player is, with no room felt for it, as a pose set outright: the middle
    /// of the body stays where it is, or, with <paramref name="feetKept"/>, the foot of
    /// the body does and the middle moves by the difference of the two heights. A change of form is no move of the
    /// player's: with the feet kept, the view takes them to have stood as much higher or lower. For a change in the
    /// midst of a state, or one made just before a state is entered whose form it then already is, so that the state
    /// fits nothing (<see cref="PlayerState.EntersIn"/>). With <paramref name="atOnce"/> the body is the new form's
    /// from this moment.
    /// </summary>
    /// <param name="form">The form's name; the one they are in changes nothing.</param>
    /// <param name="feetKept">Whether the feet stay where they are; otherwise the middle does.</param>
    /// <param name="atOnce">Whether the body has the form's shape from this moment, and not from the player's next update.</param>
    public virtual void TakeFormOutright(string form, bool feetKept = false, bool atOnce = false)
    {
        if (form == Form)
            return;
        if (feetKept)
        {
            int lift = HalfHeightOf(Form) - HalfHeightOf(form);
            Room.Camera.ShiftWherePlayerStoodDown(lift);
            Position = new PixelPosition(Position.X, Position.Y + Pixels.FromWhole(lift));
        }

        ApplyForm(form);
        if (atOnce)
            PublishForm();
    }

    /// <summary>Whether the body could take <paramref name="form"/> where it is, as <see cref="TrySetForm"/> would place it.</summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether it would be fitted about the middle, on the ground as in the air.</param>
    /// <returns>Whether it could.</returns>
    public virtual bool CanTakeForm(string form, bool aroundMiddle = false) => FormAnsweredFor(form, aroundMiddle) == form;

    /// <summary>
    /// The form the fitting answers with when <paramref name="form"/> is asked for where the body is, changing
    /// nothing: the form itself where it fits, another where the game's fitting puts the player in one in its place,
    /// and null where they would stay as they are. A question meets nothing: what its tries reached and were stopped
    /// by is no part of what the body met on this update.
    /// </summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether it would be fitted about the middle, on the ground as in the air.</param>
    /// <returns>The form's name; null where they would stay as they are.</returns>
    public virtual string? FormAnsweredFor(string form, bool aroundMiddle = false)
    {
        if (form == Form)
            return form;
        (int reached, int met) = (_reached.Count, _met.Count);
        string? answered = FitForm(form, aroundMiddle).Form;
        _reached.RemoveRange(reached, _reached.Count - reached);
        _met.RemoveRange(met, _met.Count - met);
        return answered;
    }

    /// <summary>
    /// Fits <paramref name="form"/> to the body where it is, changing nothing: the form taken, where that leaves the
    /// player, and whether the view takes them to have stood there. The engine's own fitting takes the first place
    /// the form fits: on the ground with the feet where they are; in the air, or when <paramref name="aroundMiddle"/>
    /// is asked for, with the middle of the body where it is, or failing that the feet, or failing that the head;
    /// and with no such place the player stays as they are. A game whose player fits its forms another way, or is put
    /// in another form when one does not fit, fits them here.
    /// </summary>
    /// <param name="form">The form asked for, another than the one the player is in.</param>
    /// <param name="aroundMiddle">Whether the body keeps its middle where it can, on the ground as in the air.</param>
    /// <returns>How the form fits.</returns>
    protected virtual FormFit FitForm(string form, bool aroundMiddle) =>
        PlaceInForm(form, aroundMiddle) is { } place
            ? new FormFit(form, place, place.Y.Whole != Position.Y.Whole)
            : new FormFit(null, Position, false);

    /// <summary>
    /// Feels for room for <paramref name="form"/> where the body is, as a change of pose does, for one that has none: the
    /// player keeps their form and their whole pixel, and is at the part of a pixel up and down that the tries left, as the
    /// cartridge's test of a taller pose leaves its position where a block stops it ($91:FDAE, $94:8FB6).
    /// </summary>
    /// <param name="form">The form's name.</param>
    /// <param name="aroundMiddle">Whether it is felt for about the middle.</param>
    public virtual void FeelForForm(string form, bool aroundMiddle = false)
    {
        FormFit fit = FitForm(form, aroundMiddle);
        Position = new PixelPosition(Position.X, Position.Y.WithFraction(fit.Place.Y.Fraction));
    }

    /// <summary>Puts the player where a fitting leaves them, in the form it gives, and returns that form: null when they stay in the form they have.</summary>
    /// <param name="fit">What <see cref="FitForm"/> came to; the player goes to its place even where it gives no form.</param>
    /// <returns>The form's name; null when they stay in the form they have.</returns>
    protected virtual string? TakeFit(FormFit fit)
    {
        // A change of form that moves the middle of the body is not a move of the player's, and it comes once the
        // update's movement is made, whether or not the input asked for the state it is made for: the view takes
        // them to have stood where the change leaves them, and follows nothing of this update's way down.
        if (fit.StoodThere)
            Room.Camera.TakePlayerToHaveStoodAtY(fit.Place.Y.Whole);
        Position = fit.Place;
        if (fit.Form is { } taken)
            ApplyForm(taken);
        return fit.Form;
    }

    /// <summary>
    /// The state the player enters when <paramref name="asked"/> is asked for (<see cref="PlayerState.EntersIn"/>).
    /// A state that names the form it is entered in has that form fitted first: fitted, it is entered; not fitted,
    /// the player stays in the state they are in; answered with another form, the player is in the state that goes
    /// with that form, or stays in the one they are in when it is of that kind already. A form asked for unfitted
    /// (<see cref="FormAsked.Unfitted"/>) is taken where they are and the state entered.
    /// </summary>
    /// <param name="asked">The state asked for, whoever asks it.</param>
    /// <returns>The state to enter; the one the player is in where they stay.</returns>
    protected virtual State<Player> Admit(State<Player> asked)
    {
        // A knockback that arrives while a throw is under way does not begin again: the throw takes its way and its
        // time and goes on as it was, and the player stays in the state they are in.
        if (asked is KnockedBackState renewing && Thrown is { } under)
        {
            renewing.Renew(this, under);
            return States.Current;
        }

        // The low form is not knocked back into a state of the knockback's: it is thrown as it is, in its own state,
        // which goes on being asked its input while the throw moves it.
        if (asked is KnockedBackState knockback && Form == Crawling)
        {
            BeThrown(knockback.ThrowOfLowForm(this));
            return State is CrawlingState ? States.Current : StateFor(Crawling);
        }

        if (asked is not PlayerState state || state.EntersIn(this) is not { } wants || wants.Form == Form)
            return asked;
        if (wants.Unfitted)
        {
            ApplyForm(wants.Form);
            if (wants.AtOnce)
                PublishForm();
            return asked;
        }

        int metBefore = _met.Count;
        string? taken = TakeFit(FitForm(wants.Form, wants.AroundMiddle));
        TakeHitOfBlocksFittedAgainst(metBefore);
        if (taken == wants.Form)
        {
            // A form asked for at once has its body from this moment, as one set at once within a state has.
            if (wants.AtOnce)
                PublishForm();
            return asked;
        }

        // Not entered, a state that waits when its form does not fit goes on waiting to interrupt.
        if (state.WaitsWhenItDoesNotFit)
            _interruption = state;

        if (taken is null)
            return States.Current;

        // A landing answered with another form, as the crouch where there is no room to stand, leaves the speed it came
        // down at: the cartridge's change of pose for want of room clears nothing of it, as its landing does.
        if (!_landedThisUpdate.IsZero)
            BeGivenSpeed(Velocity.WithY(_landedThisUpdate));
        PlayerState instead = StateFor(taken);
        if (States.Current.GetType() != instead.GetType())
            return instead;

        // Staying in the state of the form the fitting answered with, they are in it plainly: their aim is level, as
        // a crouch taken in place of a taller form is the plain crouch.
        Aim = Aim.Forward;
        return States.Current;
    }

    /// <summary>The state that goes with a form the player was put in when the form a state asked for did not fit.</summary>
    /// <param name="form">The form they have been put in, by its name.</param>
    /// <returns>The state.</returns>
    protected virtual PlayerState StateFor(string form) =>
        form == Crouching ? CrouchingState.Of(this) : form == Crawling ? CrawlingState.Of(this) : StateAtRest();

    /// <summary>Where the player would be in another form: the first place the form fits, or null when it fits nowhere.</summary>
    /// <param name="form">The form's name; one no taller than theirs fits wherever they are.</param>
    /// <param name="aroundMiddle">Whether the middle, the feet and the head are each tried though they stand on the ground.</param>
    /// <returns>The place; null for none.</returns>
    protected virtual PixelPosition? PlaceInForm(string form, bool aroundMiddle)
    {
        int change = HalfHeightOf(form) - HalfHeight;
        PixelPosition keepingFeet = Position + PixelOffset.FromWhole(0, -change);
        PixelPosition keepingHead = Position + PixelOffset.FromWhole(0, change);
        PixelPosition[] candidates = IsOnGround && !aroundMiddle ? [keepingFeet] : [Position, keepingFeet, keepingHead];
        foreach (PixelPosition candidate in candidates)
        {
            if (change <= 0 || Room.Mover.IsFree(BodyRectFor(form).At(candidate), this, BodyMoves))
                return candidate;
        }

        return null;
    }

    /// <summary>How far the body reaches above and below its middle in a form.</summary>
    /// <param name="form">The form's name; one the player does not have is an error.</param>
    /// <returns>How far, in pixels.</returns>
    public virtual int HalfHeightOf(string form) =>
        Values.Forms.TryGetValue(form, out int halfHeight) ? halfHeight : throw new InvalidOperationException($"The player has no form named \"{form}\".");

    /// <summary>The body's rectangle in a form, from the player's place at its middle.</summary>
    /// <param name="form">The form's name.</param>
    /// <returns>The rectangle.</returns>
    protected virtual PixelRect BodyRectFor(string form) => new(-Values.HalfWidth, -HalfHeightOf(form), Values.HalfWidth * 2, HalfHeightOf(form) * 2);

    /// <summary>
    /// Takes a form. The body and the hurtbox keep the shape they had for the rest of the update: the form's own
    /// shape is theirs from the player's next update on (<see cref="PublishForm"/>), so whatever meets the player
    /// before then meets the body they had. The medium they move in is asked afresh, though: it goes by the feet of
    /// the form they have as it is asked, and those have moved.
    /// </summary>
    /// <param name="form">The form's name, for which room has been felt already where it had to be.</param>
    protected virtual void ApplyForm(string form)
    {
        Form = form;
        _medium = null;
    }

    /// <summary>Puts the body and the hurtbox in the shape of the form the player is in.</summary>
    protected virtual void PublishForm()
    {
        Body.Rect = BodyRectFor(Form);
        Hurtbox.Rect = BodyRectFor(Form);
    }

    /// <summary>Adds a collider the player's scene did not supply.</summary>
    /// <param name="name">What its node is called.</param>
    /// <param name="role">The part it plays: to move by, or to be hit on.</param>
    /// <returns>The collider.</returns>
    protected virtual Collider AddCollider(string name, ColliderRole role)
    {
        var collider = new Collider { Name = name, Role = role };
        AddChild(collider);
        return collider;
    }
}
