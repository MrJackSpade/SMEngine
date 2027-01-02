namespace Engine.Tests;

/// <summary>
/// Marks a public, parameterless method as one check. The checks generator lists every such method as the project is
/// compiled (<see cref="FoundChecks"/>), and the test runner runs them.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CheckAttribute : Attribute;
