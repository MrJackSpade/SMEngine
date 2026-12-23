namespace Engine.Tests.Looks;

/// <summary>A throwaway mod's folder holding one look, <c>looks/&lt;name&gt;/</c>: its data and its code, and a shader of nothing.</summary>
internal sealed class LookMod : IDisposable
{
    /// <summary>The mod's folder, by its whole path.</summary>
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "engine-checks", "looks-" + Guid.NewGuid().ToString("N"));

    /// <summary>The look's own folder within it, by its whole path.</summary>
    public string Look { get; }

    /// <summary>Writes the look, its data, its code and a shader, <c>waves.gdshader</c>, that draws a picture as it is.</summary>
    /// <param name="name">The look's name, which its folder has.</param>
    /// <param name="data">Its data, which names its code and shader where it uses them.</param>
    /// <param name="code">The Luau its <c>look.luau</c> holds.</param>
    public LookMod(string name, string data, string code)
    {
        Look = Path.Combine(Folder, "looks", name);
        Directory.CreateDirectory(Path.Combine(Look, "bits"));
        File.WriteAllText(Path.Combine(Look, "look.json"), data);
        File.WriteAllText(Path.Combine(Look, "look.luau"), code);
        File.WriteAllText(Path.Combine(Look, "waves.gdshader"), "shader_type canvas_item;\nvoid fragment() {}\n");
    }

    /// <summary>Deletes the folder and everything in it.</summary>
    public void Dispose() => Directory.Delete(Folder, recursive: true);
}
