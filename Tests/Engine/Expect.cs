using System.Runtime.CompilerServices;

namespace Engine.Tests;

/// <summary>The assertions checks are written with. Each failure names the expression that was checked.</summary>
public static class Expect
{
    /// <summary>Fails unless <paramref name="actual"/> equals <paramref name="expected"/>.</summary>
    /// <typeparam name="T">The type of both, by whose own equality they are compared.</typeparam>
    /// <param name="expected">What it should be.</param>
    /// <param name="actual">What it was found to be.</param>
    /// <param name="expression">What the failure names: left out, the text of <paramref name="actual"/> in the check.</param>
    public static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailedException($"{expression}: expected {expected}, got {actual}.");
    }

    /// <summary>Fails unless <paramref name="condition"/> is true.</summary>
    /// <param name="condition">What should hold.</param>
    /// <param name="expression">What the failure names: left out, the text of <paramref name="condition"/> in the check.</param>
    public static void True(bool condition, [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        if (!condition)
            throw new CheckFailedException($"{expression}: expected true.");
    }

    /// <summary>Fails unless <paramref name="condition"/> is false.</summary>
    /// <param name="condition">What should not hold.</param>
    /// <param name="expression">What the failure names: left out, the text of <paramref name="condition"/> in the check.</param>
    public static void False(bool condition, [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        if (condition)
            throw new CheckFailedException($"{expression}: expected false.");
    }

    /// <summary>Fails unless <paramref name="action"/> throws a <typeparamref name="TException"/>.</summary>
    /// <typeparam name="TException">The exception, or a base of it; any other goes on out of the check.</typeparam>
    /// <param name="action">What should throw.</param>
    /// <param name="expression">What the failure names: left out, the text of <paramref name="action"/> in the check.</param>
    public static void Throws<TException>(Action action, [CallerArgumentExpression(nameof(action))] string expression = "")
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new CheckFailedException($"{expression}: expected {typeof(TException).Name} to be thrown.");
    }
}
