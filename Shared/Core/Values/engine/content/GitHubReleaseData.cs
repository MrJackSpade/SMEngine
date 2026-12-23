namespace Engine.Values;

/// <summary>A release as GitHub lists it: its tag and its page, of all it gives.</summary>
[Engine.Json.JsonSerializable]
[Engine.Json.JsonTolerant]
[Engine.Shared.NotForMods("What GitHub answers.")]
public sealed partial class GitHubReleaseData
{
    /// <summary>Its tag.</summary>
    public string TagName { get; set; } = "";

    /// <summary>Its page.</summary>
    public string HtmlUrl { get; set; } = "";
}
