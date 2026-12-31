using Engine.Content;

namespace Engine.Mods;

/// <summary>
/// What names one file of code for things of one kind, for one of them to be made with it by its generated <c>Of</c>: a mod's
/// online code, and a state of the player's that other code names the file of (<c>enter_state</c>).
/// </summary>
/// <param name="ofKind">The kind it names the code for, by its name to code.</param>
/// <param name="content">The library the code is read from.</param>
/// <param name="file">The file of the code.</param>
internal sealed class NamedCode(string ofKind, ContentLibrary content, string file) : INamesModCode
{
    /// <inheritdoc/>
    public (ContentLibrary Content, string File)? CodeFor(string kind) => kind == ofKind ? (content, file) : null;
}
