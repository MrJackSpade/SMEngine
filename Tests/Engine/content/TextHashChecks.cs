using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Engine.Content;

namespace Engine.Tests.Content;

/// <summary>Checks the hash of a text, and that nothing the game runs asks .NET for one, which aborts it on Android (#5090).</summary>
public sealed class TextHashChecks
{
    /// <summary>The hash is the SHA-256 .NET gives: of no text, of letters beyond ASCII, of a null between two texts and of a long text.</summary>
    [Check]
    public void ATextHasItsSha256()
    {
        foreach (string text in (string[])["", "16x16:a.png@0,0~0", "é日𝄞", "one\0two", new string('x', (1 << 20) + 7)])
            Expect.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))), Convert.ToHexString(TextHash.Of(text)));
    }

    /// <summary>
    /// No code of the engine's that a game runs uses .NET's cryptography, nor the hashes of a text that Godot's C# library
    /// works out with it (<c>Sha256Text</c> and its like): it loads OpenSSL, which Android gives no app, and there the
    /// game is aborted where every other system plays on, so no other check would see it.
    /// </summary>
    [Check]
    public void NoCodeOfTheEnginesUsesDotNetsCryptography()
    {
        // The engine is the repository itself, or its folder in a game's.
        string engine = Directory.Exists(RepositoryFolder.Of("Engine", "Godot")) ? RepositoryFolder.Of("Engine") : RepositoryFolder.Root;
        string[] code = [.. new[] { Path.Combine(engine, "Godot"), Path.Combine(engine, "Shared", "Core"), Path.Combine(engine, "Shared", "Scripting") }
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))];
        Expect.True(code.Length > 100, "the engine's code is found");
        Expect.Equal("", string.Join(", ", code.Where(file => Regex.IsMatch(File.ReadAllText(file), @"System\.Security\.Cryptography|\b(Sha1|Sha256|Md5)(Text|Buffer)\b"))
            .Select(file => Path.GetRelativePath(engine, file))));
    }
}
