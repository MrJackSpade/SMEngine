namespace Engine.Looks;

/// <summary>A shader of a look of a mod switched on, as it is drawn before play (<see cref="LookShaders.In"/>).</summary>
/// <param name="Folder">The folder it is in, laid over the assets: a mod's own or its option's, an absolute path.</param>
/// <param name="Path">Its file's path in that folder.</param>
/// <param name="Text">Its whole text, with its parts put in.</param>
public sealed record LookShader(string Folder, string Path, string Text)
{
    /// <summary>Where it is from, for who is told of it: its folder and its path there.</summary>
    public string From => $"{Folder}: {Path}";
}
