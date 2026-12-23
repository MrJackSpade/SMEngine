using Godot;

namespace Engine.Content;

/// <summary>
/// A file the player chose in the system's chooser, read as it is asked for and never held whole: a plain file as it is, or,
/// where the chooser names it by an address only the engine's own file access can open, as Android's does, through that.
/// </summary>
public sealed class ChosenFile : Stream
{
    /// <summary>The file as the engine opened it, closed as this is disposed of.</summary>
    private readonly Godot.FileAccess _file;

    /// <summary>Its length in bytes, asked once as it is opened.</summary>
    private readonly long _length;

    /// <summary>The file the engine has opened, read through it.</summary>
    /// <param name="file">The open file, which is this stream's from here on.</param>
    private ChosenFile(Godot.FileAccess file) => (_file, _length) = (file, (long)file.GetLength());

    /// <summary>Opens the file the chooser named <paramref name="address"/> for reading.</summary>
    /// <param name="address">A path on the disk, or an address of the system's own, as Android's "content://" ones.</param>
    /// <exception cref="IOException">The file could not be opened.</exception>
    public static Stream Open(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        return File.Exists(address) ? File.OpenRead(address) : new ChosenFile(Godot.FileAccess.Open(address, Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException($"{Godot.FileAccess.GetOpenError()}"));
    }

    /// <summary>
    /// The name, with its ending, of the file the chooser named <paramref name="address"/>. Android's address need not hold
    /// it: a file chosen from Downloads or Images may be a number there (#5632), so Android is asked for it.
    /// </summary>
    /// <param name="address">A path on the disk, or an address of the system's own, as Android's "content://" ones.</param>
    /// <exception cref="IOException">Android would not say the file's name.</exception>
    public static string NameOf(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        return address.StartsWith("content://", StringComparison.Ordinal) ? NameOnAndroid(address) : Path.GetFileName(address);
    }

    /// <summary>The name Android shows for the file at <paramref name="address"/> (<c>OpenableColumns.DISPLAY_NAME</c>), which every file its chooser gives has.</summary>
    /// <param name="address">The "content://" address the chooser gave.</param>
    private static string NameOnAndroid(string address)
    {
        GodotObject context = Asked(Godot.Engine.GetSingleton("AndroidRuntime"), "getApplicationContext");
        GodotObject uri = Asked(JavaClassWrapper.Wrap("android.net.Uri"), "parse", address);
        // Nothing is selected or sorted by: the address is one file's. The words for that are empty, as Godot passes no null
        // for a Java string.
        GodotObject rows = Asked(Asked(context, "getContentResolver"), "query", uri, new[] { "_display_name" }, "", System.Array.Empty<string>(), "");
        try
        {
            string name = rows.Call("moveToFirst").AsBool() ? rows.Call("getString", 0).AsString() : "";
            return name.Length > 0 ? name : throw new IOException($"Android gives no name for {address}.");
        }
        finally
        {
            rows.Call("close");
        }
    }

    /// <summary>The Java object <paramref name="of"/> answers <paramref name="method"/> with.</summary>
    /// <param name="of">A Java object or class.</param>
    /// <param name="method">The method's name.</param>
    /// <param name="given">What the method is given.</param>
    /// <exception cref="IOException">It answered with none, for the reason Java gives, if any.</exception>
    private static GodotObject Asked(GodotObject of, string method, params Variant[] given) =>
        of.Call(method, given).AsGodotObject()
        ?? throw new IOException($"Android answered {method} with nothing. {JavaClassWrapper.GetException()?.Call("toString").AsString()}".TrimEnd());

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        int left = (int)Math.Min(count, _length - Position);
        if (left <= 0)
            return 0;
        byte[] read = _file.GetBuffer(left);
        if (read.Length == 0)
            throw new IOException($"The chosen file could not be read: {_file.GetError()}.");
        read.CopyTo(buffer, offset);
        return read.Length;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = offset + origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Position, SeekOrigin.End => _length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
        return Position;
    }

    /// <inheritdoc/>
    public override long Position
    {
        get => (long)_file.GetPosition();
        set => _file.Seek((ulong)value);
    }

    /// <inheritdoc/>
    public override long Length => _length;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => true;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _file.Dispose();
        base.Dispose(disposing);
    }
}
