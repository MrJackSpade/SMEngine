using System.Net;
using System.Net.Sockets;
using System.Text;
using Engine.Scripting;
using Engine.Values;
using Godot;
using HttpClient = Godot.HttpClient;

namespace Engine.Mods;

/// <summary>
/// A mod's connection to the one host its manifest names (#5923): the game holds it, and the mod's code never touches a
/// socket. It reaches <c>wss://</c> and <c>https://</c> on that host alone, on port 443, its certificates checked; it follows no
/// redirect, giving a request's answer as it came; and it reaches nothing until the host's addresses are found to be none of
/// the device's own, its network's or its link's. It holds the mod to the caps its manifest gives (#5924): a message or a
/// request's body over its size, or more sent in a second than the mod may send, fails as the mod's code asks for it, and one
/// received over its size, or more received in a second than the mod may be sent, fails as it is received. It moves on only as
/// it is polled (<see cref="Poll"/>), once each update on the game's own clock, in every mode (#5925), and gives what came of it
/// then (<see cref="Heard"/>), for the mod's code to be told.
/// </summary>
/// <remarks>
/// The host's addresses are found once, as it is first reached; Godot finds them again as it connects, and those are not
/// checked again.
/// </remarks>
public sealed class ModConnection
{
    /// <summary>What came of the connection since it was last polled, to tell the mod's code, in order.</summary>
    public abstract record Heard;

    /// <summary>The socket is open, and may be sent messages.</summary>
    public sealed record Opened : Heard;

    /// <summary>A message came over the socket.</summary>
    /// <param name="Text">The message.</param>
    public sealed record Message(string Text) : Heard;

    /// <summary>The answer to a request came.</summary>
    /// <param name="Request">The request's number, as it was given when it was made.</param>
    /// <param name="Status">The answer's HTTP status, a redirect's among them; 0 where the host could not be reached.</param>
    /// <param name="Text">The answer's body, or why there is none.</param>
    public sealed record Reply(int Request, int Status, string Text) : Heard;

    /// <summary>The socket closed, or could not be opened.</summary>
    /// <param name="Reason">Why, as the host or the game says.</param>
    public sealed record Closed(string Reason) : Heard;

    /// <summary>The port the host is reached on, which is the only one.</summary>
    private const int Port = 443;

    /// <summary>The mod's folder, which its failures name.</summary>
    private readonly string _mod;

    /// <summary>The host.</summary>
    private readonly string _host;

    /// <summary>What the mod may send and be sent.</summary>
    private readonly ModCapsData _caps;

    /// <summary>What came of the connection since it was last polled.</summary>
    private readonly List<Heard> _heard = [];

    /// <summary>When each of the messages and requests sent in the last second was sent, in milliseconds of the game's running, the earliest first.</summary>
    private readonly Queue<ulong> _sent = new();

    /// <summary>When each of the messages and replies received in the last second was received, the earliest first.</summary>
    private readonly Queue<ulong> _received = new();

    /// <summary>The requests under way, in the order they were made.</summary>
    private readonly List<Request> _requests = [];

    /// <summary>The number the next request is given.</summary>
    private int _nextRequest = 1;

    /// <summary>The socket; none while none is open or opening.</summary>
    private WebSocketPeer? _socket;

    /// <summary>The path the socket is to be opened at, while its opening waits for the host's addresses; none otherwise.</summary>
    private string? _socketPath;

    /// <summary>Whether the socket has been told open to the mod.</summary>
    private bool _socketOpen;

    /// <summary>The finding of the host's addresses under way; -1 while none is.</summary>
    private int _resolving = -1;

    /// <summary>Whether the host's addresses were found and are none of the device's, its network's or its link's; null until they are found.</summary>
    private bool? _reachable;

    /// <summary>Why the host cannot be reached, once its addresses are found to be ones it may not reach; none otherwise.</summary>
    private string? _unreachable;

    /// <summary>A connection of the mod laid from <paramref name="mod"/> to <paramref name="host"/>, held to <paramref name="caps"/>.</summary>
    /// <param name="mod">The mod's folder, which its failures name.</param>
    /// <param name="host">The host its manifest names.</param>
    /// <param name="caps">What its manifest says it may send and be sent.</param>
    public ModConnection(string mod, string host, ModCapsData caps)
    {
        ArgumentException.ThrowIfNullOrEmpty(mod);
        ArgumentException.ThrowIfNullOrEmpty(host);
        ArgumentNullException.ThrowIfNull(caps);
        (_mod, _host, _caps) = (mod, host, caps);
    }

    /// <summary>Opens the socket at <paramref name="path"/> on the host, in place of any open: it is told open as it opens.</summary>
    /// <param name="path">The path, beginning with '/'.</param>
    /// <exception cref="ArgumentException">The path is no path on the host.</exception>
    public void Open(string path)
    {
        Checked(path);
        Close("opened again");
        _socketPath = path;
        Reach();
    }

    /// <summary>Sends <paramref name="text"/> over the open socket.</summary>
    /// <param name="text">The message.</param>
    /// <exception cref="ArgumentException">It is over the mod's cap, the mod has sent all it may this second, or no socket is open.</exception>
    public void Send(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_socket is null || !_socketOpen)
            throw new ArgumentException("No socket is open to send over.");
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        CountSent(bytes.Length);
        if (_socket.Send(bytes, WebSocketPeer.WriteMode.Text) is var sent and not Error.Ok)
            throw new ArgumentException($"The message could not be sent: {sent}.");
    }

    /// <summary>Closes the socket, where one is open or opening; it is told closed.</summary>
    /// <param name="reason">Why, as the mod is told.</param>
    public void Close(string reason)
    {
        _socketPath = null;
        if (_socket is null)
            return;
        _socket.Close(1000, reason);
        _socket = null;
        _socketOpen = false;
        _heard.Add(new Closed(reason));
    }

    /// <summary>Asks the host <paramref name="method"/> <paramref name="path"/> over https, with <paramref name="body"/>; its answer is told as it comes.</summary>
    /// <param name="method">GET, POST, PUT, PATCH or DELETE.</param>
    /// <param name="path">The path, beginning with '/'.</param>
    /// <param name="body">What is sent, as JSON text; none to send none.</param>
    /// <returns>The request's number, which its answer is told with.</returns>
    /// <exception cref="ArgumentException">The method or path is wrong, the body is over the mod's cap, or the mod has sent all it may this second.</exception>
    public int Ask(string method, string path, string? body)
    {
        HttpClient.Method asked = method switch
        {
            "GET" => HttpClient.Method.Get,
            "POST" => HttpClient.Method.Post,
            "PUT" => HttpClient.Method.Put,
            "PATCH" => HttpClient.Method.Patch,
            "DELETE" => HttpClient.Method.Delete,
            _ => throw new ArgumentException($"\"{method}\" is none of GET, POST, PUT, PATCH and DELETE."),
        };
        Checked(path);
        byte[] bytes = body is null ? [] : Encoding.UTF8.GetBytes(body);
        CountSent(bytes.Length);
        var request = new Request(_nextRequest++, asked, path, bytes);
        _requests.Add(request);
        Reach();
        return request.Number;
    }

    /// <summary>Moves the connection on, and gives what came of it since it was last polled.</summary>
    /// <returns>What came of it, in order, for the mod's code to be told.</returns>
    /// <exception cref="ModCodeException">The host sent more than the mod may be sent.</exception>
    public IReadOnlyList<Heard> Poll()
    {
        Resolve();
        if (_reachable == true && _socketPath is not null && _socket is null)
        {
            _socket = new WebSocketPeer { InboundBufferSize = Math.Max(_caps.MessageIn + 1024, 65536), OutboundBufferSize = Math.Max(_caps.MessageOut + 1024, 65536) };
            if (_socket.ConnectToUrl($"wss://{_host}{_socketPath}", TlsOptions.Client()) is var connecting and not Error.Ok)
            {
                _socket = null;
                _socketPath = null;
                _heard.Add(new Closed($"could not connect: {connecting}"));
            }
        }

        PollSocket();
        foreach (Request request in _requests.ToArray())
        {
            if (request.Poll(this) is { } reply)
            {
                _requests.Remove(request);
                if (reply.Status != 0)
                    CountReceived(Encoding.UTF8.GetByteCount(reply.Text));
                _heard.Add(reply);
            }
        }

        Heard[] heard = [.. _heard];
        _heard.Clear();
        return heard;
    }

    /// <summary>Lets go of everything, the socket closed and every request given up, untold: as the mod's code is let go of.</summary>
    public void LetGo()
    {
        _socket?.Close(1001, "the game let go of the mod's code");
        _socket = null;
        foreach (Request request in _requests)
            request.LetGo();
        _requests.Clear();
        _heard.Clear();
    }

    /// <summary>Moves the socket on, telling what came of it.</summary>
    /// <exception cref="ModCodeException">The host sent more than the mod may be sent.</exception>
    private void PollSocket()
    {
        if (_socket is null)
            return;
        _socket.Poll();
        switch (_socket.GetReadyState())
        {
            case WebSocketPeer.State.Open:
                if (!_socketOpen)
                {
                    _socketOpen = true;
                    _heard.Add(new Opened());
                }

                while (_socket.GetAvailablePacketCount() > 0)
                {
                    byte[] packet = _socket.GetPacket();
                    CountReceived(packet.Length);
                    _heard.Add(new Message(Encoding.UTF8.GetString(packet)));
                }

                break;
            case WebSocketPeer.State.Closed:
                string reason = _socket.GetCloseReason() is { Length: > 0 } said ? said : $"closed ({_socket.GetCloseCode()})";
                (_socket, _socketOpen, _socketPath) = (null, false, null);
                _heard.Add(new Closed(reason));
                break;
        }
    }

    /// <summary>Begins finding the host's addresses, where they have not been found and are not being found.</summary>
    private void Reach()
    {
        if (_reachable is null && _resolving < 0)
            _resolving = IP.ResolveHostnameQueueItem(_host);
    }

    /// <summary>Takes the host's addresses once they are found, and fails what waits on them where the host may not be reached.</summary>
    private void Resolve()
    {
        if (_resolving < 0)
            return;
        IP.ResolverStatus status = IP.GetResolveItemStatus(_resolving);
        if (status is IP.ResolverStatus.Waiting)
            return;
        string[] addresses = status == IP.ResolverStatus.Done ? [.. IP.GetResolveItemAddresses(_resolving).Select(static each => each.AsString())] : [];
        IP.EraseResolveItem(_resolving);
        _resolving = -1;
        _unreachable = addresses.Length == 0 ? $"{_host} could not be found"
            : addresses.FirstOrDefault(static each => !IPAddress.TryParse(each, out IPAddress? parsed) || IsOwn(parsed)) is { } own ? $"{_host} is at {own}, which is the device's own, its network's or its link's"
            : null;
        _reachable = _unreachable is null;

        // A host found unreachable is tried again as it is next reached, as it may be found then.
        if (_reachable == false)
        {
            if (_socketPath is not null)
            {
                _socketPath = null;
                _heard.Add(new Closed(_unreachable!));
            }

            foreach (Request request in _requests)
                _heard.Add(new Reply(request.Number, 0, _unreachable!));
            _requests.Clear();
            _reachable = null;
        }
    }

    /// <summary>Whether <paramref name="address"/> is the device's own, its network's or its link's, which a mod may not reach.</summary>
    /// <param name="address">An address the host was found at.</param>
    private static bool IsOwn(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
            return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal;
        byte[] parts = address.GetAddressBytes();
        return parts[0] == 10 || parts[0] == 0
            || (parts[0] == 172 && parts[1] >= 16 && parts[1] <= 31)
            || (parts[0] == 192 && parts[1] == 168)
            || (parts[0] == 169 && parts[1] == 254);
    }

    /// <summary>Checks that <paramref name="path"/> is a path on the host and nothing more: it begins with one '/', and holds no space, no control character, no '\' and no '#'.</summary>
    /// <param name="path">What the mod's code gave.</param>
    /// <exception cref="ArgumentException">It is not.</exception>
    private static void Checked(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.Any(static each => char.IsControl(each) || char.IsWhiteSpace(each) || each is '\\' or '#'))
            throw new ArgumentException($"\"{path}\" is not a path on the host: one beginning with a single '/', with no space, '\\' or '#'.");
    }

    /// <summary>Counts a message or request of <paramref name="bytes"/> sent now.</summary>
    /// <param name="bytes">How many bytes it holds.</param>
    /// <exception cref="ArgumentException">It is over the mod's cap, or the mod has sent all it may this second.</exception>
    private void CountSent(int bytes)
    {
        if (bytes > _caps.MessageOut)
            throw new ArgumentException($"What is sent holds {bytes} bytes, and the mod may send {_caps.MessageOut} at once.");
        if (Counted(_sent) >= _caps.PerSecondOut)
            throw new ArgumentException($"The mod may send {_caps.PerSecondOut} a second, and has sent them.");
        _sent.Enqueue(Time.GetTicksMsec());
    }

    /// <summary>Counts a message or reply of <paramref name="bytes"/> received now.</summary>
    /// <param name="bytes">How many bytes it holds.</param>
    /// <exception cref="ModCodeException">It is over the mod's cap, or the mod has been sent all it may be this second.</exception>
    private void CountReceived(int bytes)
    {
        if (bytes > _caps.MessageIn)
            throw new ModCodeException(_mod, $"{_host} sent {bytes} bytes at once, and the mod may be sent {_caps.MessageIn}.");
        if (Counted(_received) >= _caps.PerSecondIn)
            throw new ModCodeException(_mod, $"{_host} sent more than the {_caps.PerSecondIn} a second the mod may be sent.");
        _received.Enqueue(Time.GetTicksMsec());
    }

    /// <summary>How many of <paramref name="times"/> fell in the last second, those before it forgotten.</summary>
    /// <param name="times">When each was, in milliseconds of the game's running, the earliest first.</param>
    private static int Counted(Queue<ulong> times)
    {
        ulong now = Time.GetTicksMsec();
        while (times.Count > 0 && now - times.Peek() >= 1000)
            times.Dequeue();
        return times.Count;
    }

    /// <summary>One request under way, on a client of its own.</summary>
    /// <param name="number">Its number, which its answer is told with.</param>
    /// <param name="method">How it asks.</param>
    /// <param name="path">What it asks for.</param>
    /// <param name="body">What it sends.</param>
    private sealed class Request(int number, HttpClient.Method method, string path, byte[] body)
    {
        /// <summary>The client, once the host may be reached; none before.</summary>
        private HttpClient? _client;

        /// <summary>Whether the request has been sent.</summary>
        private bool _asked;

        /// <summary>The answer's body as it comes.</summary>
        private readonly MemoryStream _body = new();

        /// <summary>Its number.</summary>
        public int Number => number;

        /// <summary>Moves it on; its answer once it has come.</summary>
        /// <param name="connection">The connection it is of.</param>
        /// <returns>The answer; none while it has not come.</returns>
        /// <exception cref="ModCodeException">The answer is over the mod's cap.</exception>
        public Reply? Poll(ModConnection connection)
        {
            if (connection._reachable != true)
                return null;
            if (_client is null)
            {
                _client = new HttpClient();
                if (_client.ConnectToHost($"https://{connection._host}", Port, TlsOptions.Client()) is var connecting and not Error.Ok)
                    return Failed($"could not connect: {connecting}");
            }

            _client.Poll();
            switch (_client.GetStatus())
            {
                case HttpClient.Status.Resolving or HttpClient.Status.Connecting or HttpClient.Status.Requesting:
                    return null;
                case HttpClient.Status.Connected when !_asked:
                    _asked = true;
                    string[] headers = body.Length > 0 ? ["Content-Type: application/json; charset=utf-8"] : [];
                    return _client.RequestRaw(method, path, headers, body) is var sent and not Error.Ok ? Failed($"could not be sent: {sent}") : null;
                case HttpClient.Status.Body:
                    for (byte[] part = _client.ReadResponseBodyChunk(); part.Length > 0; part = _client.ReadResponseBodyChunk())
                    {
                        _body.Write(part);
                        if (_body.Length > connection._caps.MessageIn)
                            throw new ModCodeException(connection._mod, $"{connection._host} answered with more than the {connection._caps.MessageIn} bytes the mod may be sent at once.");
                    }

                    return null;
                case HttpClient.Status.Connected or HttpClient.Status.Disconnected when _asked && _client.HasResponse():
                    var reply = new Reply(number, _client.GetResponseCode(), Encoding.UTF8.GetString(_body.ToArray()));
                    LetGo();
                    return reply;
                default:
                    return Failed($"failed: {_client.GetStatus()}");
            }
        }

        /// <summary>The answer of a request that could not be made, its client let go of.</summary>
        /// <param name="why">Why.</param>
        private Reply Failed(string why)
        {
            LetGo();
            return new Reply(number, 0, why);
        }

        /// <summary>Lets go of its client.</summary>
        public void LetGo()
        {
            _client?.Close();
            _client?.Dispose();
            _client = null;
        }
    }
}
