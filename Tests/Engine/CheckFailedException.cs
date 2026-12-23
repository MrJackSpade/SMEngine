namespace Engine.Tests;

/// <summary>A check found something other than what it expected.</summary>
/// <param name="message">What was checked, what was expected of it and what was found.</param>
public sealed class CheckFailedException(string message) : Exception(message)
{
}
