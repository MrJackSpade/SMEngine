using System.Text;

namespace Engine.Content;

/// <summary>
/// The SHA-256 of a text, worked out by Godot and not by .NET: on Android .NET's cryptography loads OpenSSL, which
/// Android gives no app, and aborts the game (#5090). The hashes of a text in Godot's C# library are .NET's as well.
/// </summary>
internal static class TextHash
{
    /// <summary>The SHA-256 of <paramref name="text"/> as UTF-8, its 32 bytes.</summary>
    /// <param name="text">The text, which may be empty and may hold any character, a null among them.</param>
    public static byte[] Of(string text)
    {
        using var hash = new Godot.HashingContext();
        hash.Start(Godot.HashingContext.HashType.Sha256);
        // Godot refuses to add nothing to a hash.
        if (text.Length > 0)
            hash.Update(Encoding.UTF8.GetBytes(text));
        return hash.Finish();
    }
}
