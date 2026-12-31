using System.Diagnostics.CodeAnalysis;
using Engine.Collision;
using Engine.Content;
using Engine.Scripting;
using Engine.Shared;
using Godot;

namespace Engine.Mods;

/// <summary>A thing made as the class generated from its own, whose members a mod's code answers (<see cref="ModOverridableAttribute"/>).</summary>
internal interface IModded
{
    /// <summary>The kind of thing it is to code.</summary>
    string ModKind { get; }

    /// <summary>The name of the class it is made from, the one marked <see cref="ModOverridableAttribute"/>, as that class's own name is.</summary>
    string OverriddenName { get; }

    /// <summary>Its code; null until it is first asked for anything once the thing knows its data.</summary>
    ModPart? Code { get; }

    /// <summary>The failure of its code, which gives no function <paramref name="name"/>, without which the thing can do nothing.</summary>
    /// <param name="name">The function's name.</param>
    ModCodeException Lacks(string name) => Code!.Lacks(name);

    /// <summary>Has the code forget it, as it leaves the tree.</summary>
    void LetGoOfCode();
}
