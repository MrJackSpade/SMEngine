using System.Threading.Tasks;
using Godot;
using HttpClient = Godot.HttpClient;

namespace Engine.Core;

/// <summary>
/// Asks GitHub for what a game reads of it: the releases of the game's own repository (<see cref="ReleaseCheck"/>), and the mods a
/// repository holds and their files (<see cref="Engine.Content.ModRepository"/>, #4860). The game says which repository is its own and what it calls itself
/// (<see cref="GameDefinition.Repository"/>, <see cref="GameDefinition.UserAgent"/>). Each request goes through Godot's own HTTP and TLS, not .NET's: on Android the game is .NET
/// compiled for linux-bionic, whose TLS loads OpenSSL's libssl, which Android gives no app, and it aborts the game where
/// it finds none (#4794). It is worked on as each of the tree's frames is drawn, as Godot's own HTTP requests are, so
/// nothing waits for it. A redirect, as GitHub answers for a repository renamed, is followed to where it points.
/// </summary>
/// <param name="project">The game's own repository, as <c>owner/name</c>.</param>
/// <param name="userAgent">What the game calls itself to GitHub.</param>
/// <param name="frames">The tree the game runs in, on each of whose frames a request is worked on.</param>
public sealed class GitHub(string project, string userAgent, SceneTree frames)
{
    /// <summary>GitHub as <paramref name="definition"/>'s game asks it.</summary>
    /// <param name="definition">The game, which names its repository and itself.</param>
    /// <param name="frames">The tree the game runs in, on each of whose frames a request is worked on.</param>
    public static GitHub Of(GameDefinition definition, SceneTree frames)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(frames);
        return new GitHub(definition.Repository, definition.UserAgent, frames);
    }

    /// <summary>GitHub's API.</summary>
    public const string Api = "https://api.github.com";

    /// <summary>The game's own repository: its releases, and its base mods (<see cref="Engine.Content.ModRepository"/>).</summary>
    public string Project { get; } = project;

    /// <summary>What the game says of itself and of the answer it wants.</summary>
    private readonly string[] _headers = [$"User-Agent: {userAgent}", "Accept: application/vnd.github+json"];

    /// <summary>
    /// The body of the answer to a GET of <paramref name="url"/>, an <c>https://</c> address, following the redirects it
    /// answers with.
    /// </summary>
    /// <param name="url">The address asked first.</param>
    /// <exception cref="IOException">It could not be reached, answered other than OK, redirected in a circle, or its answer was cut off.</exception>
    public Task<byte[]> Get(string url) => Get(url, static _ => { });

    /// <summary>
    /// The body of the answer to a GET of <paramref name="url"/>, as <see cref="Get(string)"/>, telling
    /// <paramref name="received"/> the length of each part of the body as it comes (#4926).
    /// </summary>
    /// <param name="url">The address asked first.</param>
    /// <param name="received">Called with a part's length in bytes, not the length so far; a redirect's own body counts too.</param>
    /// <exception cref="IOException">It could not be reached, answered other than OK, redirected in a circle, or its answer was cut off.</exception>
    public async Task<byte[]> Get(string url, Action<int> received)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentNullException.ThrowIfNull(received);
        var asked = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            if (!asked.Add(url))
                throw new IOException($"GitHub redirected back to {url}.");
            (int code, string? location, byte[] body) = await Ask(url, received);
            if (code is (int)HttpClient.ResponseCode.MovedPermanently or (int)HttpClient.ResponseCode.Found
                or (int)HttpClient.ResponseCode.TemporaryRedirect or (int)HttpClient.ResponseCode.PermanentRedirect)
            {
                url = location ?? throw new IOException($"{url} redirected with no Location.");
                continue;
            }

            if (code != (int)HttpClient.ResponseCode.Ok)
                throw new IOException($"{url} answered {code}.");
            return body;
        }
    }

    /// <summary>One request: the answer's code, where a redirect points, and its body, each part's length told to <paramref name="received"/>.</summary>
    /// <param name="url">The address asked; one that is not <c>https://</c> is an error.</param>
    /// <param name="received">Called with each part's length in bytes as it comes.</param>
    /// <returns>The answer's code, whatever it is; where its Location header points, null where it has none; and its body, whole.</returns>
    private async Task<(int Code, string? Location, byte[] Body)> Ask(string url, Action<int> received)
    {
        var address = new Uri(url);
        if (address.Scheme != Uri.UriSchemeHttps)
            throw new IOException($"{url} is not an https:// address.");
        using var client = new HttpClient();
        Expect(client.ConnectToHost($"https://{address.Host}", address.Port, TlsOptions.Client()), $"connect to {address.Host}");
        while (client.GetStatus() is HttpClient.Status.Resolving or HttpClient.Status.Connecting)
            await NextFrame(client, frames);
        if (client.GetStatus() != HttpClient.Status.Connected)
            throw new IOException($"{address.Host} could not be reached: {client.GetStatus()}.");
        Expect(client.Request(HttpClient.Method.Get, address.PathAndQuery, _headers), $"ask {address.Host}");
        while (client.GetStatus() == HttpClient.Status.Requesting)
            await NextFrame(client, frames);
        if (!client.HasResponse())
            throw new IOException($"{address.Host} gave no answer: {client.GetStatus()}.");
        int code = client.GetResponseCode();
        string? location = client.GetResponseHeadersAsDictionary() is { } headers
            ? headers.Keys.Select(key => key.AsString()).FirstOrDefault(key => key.Equals("Location", StringComparison.OrdinalIgnoreCase)) is { } name
                ? headers[name].AsString()
                : null
            : null;
        using var body = new MemoryStream();
        while (client.GetStatus() == HttpClient.Status.Body)
        {
            byte[] part = client.ReadResponseBodyChunk();
            if (part.Length == 0)
                await NextFrame(client, frames);
            else
            {
                body.Write(part);
                received(part.Length);
            }
        }

        if (client.GetStatus() is not (HttpClient.Status.Connected or HttpClient.Status.Disconnected))
            throw new IOException($"{address.Host}'s answer was cut off: {client.GetStatus()}.");
        return (code, location, body.ToArray());
    }

    /// <summary>Waits for the tree's next frame, then works <paramref name="client"/> on.</summary>
    /// <param name="client">The connection, which moves on only as it is polled here.</param>
    /// <param name="frames">The tree whose next frame is waited for.</param>
    /// <exception cref="IOException">The connection failed.</exception>
    private static async Task NextFrame(HttpClient client, SceneTree frames)
    {
        await client.ToSignal(frames, SceneTree.SignalName.ProcessFrame);
        Expect(client.Poll(), "hear from GitHub");
    }

    /// <summary>Throws where Godot says <paramref name="doing"/> failed.</summary>
    /// <param name="error">What Godot answered.</param>
    /// <param name="doing">What was tried, as the error's words go on from "could not".</param>
    /// <exception cref="IOException"><paramref name="error"/> is a failure.</exception>
    private static void Expect(Error error, string doing)
    {
        if (error != Error.Ok)
            throw new IOException($"The game could not {doing}: {error}.");
    }
}
