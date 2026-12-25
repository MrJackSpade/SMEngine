using Engine.Content;
using Engine.Mods;
using Engine.World;
using Godot;

namespace Engine.Actors;

/// <summary>
/// A projectile with values of its own kind in a data file: the base of every kind that reads one. It reads them as it
/// is launched, before its kind is told so (<see cref="Projectile.OnLaunched"/>), so a kind only says what class its
/// values are and uses them.
/// </summary>
/// <typeparam name="TValues">The class its data file is read as.</typeparam>
[ModOverridable]
public abstract partial class ValuedProjectile<TValues> : Projectile
    where TValues : class, Engine.Json.IJsonDocument, new()
{
    /// <summary>The values its data file gives it; null until it is launched.</summary>
    private TValues? _values;

    /// <summary>The data file its values are read from (<see cref="Values"/>).</summary>
    [Export(PropertyHint.File)]
    public virtual string DataFile { get; set; } = "";

    /// <summary>The values its data file gives it.</summary>
    /// <exception cref="InvalidOperationException">It has not been launched, so has read none.</exception>
    public virtual TValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read its data file.");

    /// <summary>A set of values of the class its kind reads its data file as: a kind whose values derive from <typeparamref name="TValues"/> makes its own.</summary>
    /// <returns>The values, all as they are where the data file gives none.</returns>
    protected virtual TValues NewValues() => new();

    /// <summary>
    /// Whether one of its kind may name no data file, and then keeps the values its class starts with and reads
    /// nothing. Plainly it may not: naming none is an error.
    /// </summary>
    protected virtual bool MayNameNoDataFile => false;

    /// <summary>Called once its values are read from its data file, before its kind is told it is launched; not for one that names no file.</summary>
    protected virtual void OnValuesRead()
    {
    }

    /// <inheritdoc/>
    protected override void BeforeLaunched(Room room)
    {
        ContentLibrary content = room.Content;
        if (DataFile.Length == 0 && MayNameNoDataFile)
        {
            _values = NewValues();
            return;
        }

        _values = content.Data(DataFile, NewValues);
        OnValuesRead();
    }
}
