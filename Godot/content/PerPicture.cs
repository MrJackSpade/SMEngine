using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Godot;

namespace Engine.Content;

/// <summary>
/// Something worked out once for each picture, kept for as long as the picture is: the table holds its pictures
/// weakly, so a picture the library has let go of (<see cref="ContentLibrary.LetGoOfUnusedPictures"/>) and nothing
/// else holds takes its entry with it, and what was made for it (#4103).
/// </summary>
/// <typeparam name="TValue">What is worked out for a picture.</typeparam>
public sealed class PerPicture<TValue>
{
    /// <summary>What was worked out for each picture, boxed as the table holds objects alone.</summary>
    private readonly ConditionalWeakTable<Texture2D, StrongBox<TValue>> _found = new();

    /// <summary>What was worked out for <paramref name="picture"/>, if it has been.</summary>
    /// <param name="picture">The picture, by its texture itself and not by what it shows.</param>
    /// <param name="value">What was worked out for it.</param>
    /// <returns>Whether anything was.</returns>
    public bool TryGetValue(Texture2D picture, [MaybeNullWhen(false)] out TValue value)
    {
        if (_found.TryGetValue(picture, out StrongBox<TValue>? box))
        {
            value = box.Value!;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Keeps <paramref name="value"/> as what was worked out for <paramref name="picture"/>.</summary>
    /// <param name="picture">The picture, by its texture itself; what was kept for it before is replaced.</param>
    public TValue this[Texture2D picture]
    {
        set => _found.AddOrUpdate(picture, new StrongBox<TValue>(value));
    }
}
