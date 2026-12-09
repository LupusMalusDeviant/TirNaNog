namespace TirNaNog.Pty;

/// <summary>
/// Die letzte Ausgabe einer Sitzung, höchstens <see cref="Capacity"/> Bytes. Daraus wird ein Terminal
/// befüllt, das sich später anhängt (Vertrag 0002, session.attach). Threadsicher.
/// </summary>
public sealed class OutputBuffer
{
    /// <summary>Die Obergrenze aus Vertrag 0002: 4 MiB.</summary>
    public const int DefaultCapacity = 4 * 1024 * 1024;

    private readonly Lock _lock = new();
    private readonly byte[] _data;
    private int _start;
    private int _length;
    private bool _dropped;

    public OutputBuffer(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _data = new byte[capacity];
    }

    public int Capacity => _data.Length;

    public void Append(ReadOnlySpan<byte> bytes)
    {
        lock (_lock)
        {
            if (bytes.Length >= _data.Length)
            {
                // Mehr als der ganze Puffer: nur das Ende bleibt.
                bytes[^_data.Length..].CopyTo(_data);
                _start = 0;
                _length = _data.Length;
                _dropped = true;
                return;
            }

            var overflow = _length + bytes.Length - _data.Length;
            if (overflow > 0)
            {
                _start = (_start + overflow) % _data.Length;
                _length -= overflow;
                _dropped = true;
            }

            var writeAt = (_start + _length) % _data.Length;
            var first = Math.Min(bytes.Length, _data.Length - writeAt);
            bytes[..first].CopyTo(_data.AsSpan(writeAt));
            bytes[first..].CopyTo(_data);
            _length += bytes.Length;
        }
    }

    /// <summary>
    /// Der Inhalt als Kopie. Ist vorn schon etwas verworfen worden, beginnt die Kopie hinter dem ersten
    /// Zeilenende, damit kein halbes Steuerzeichen am Anfang steht.
    /// </summary>
    public byte[] Snapshot()
    {
        lock (_lock)
        {
            var copy = new byte[_length];
            var first = Math.Min(_length, _data.Length - _start);
            _data.AsSpan(_start, first).CopyTo(copy);
            _data.AsSpan(0, _length - first).CopyTo(copy.AsSpan(first));

            if (!_dropped)
            {
                return copy;
            }

            var newline = Array.IndexOf(copy, (byte)'\n');
            return newline < 0 ? [] : copy[(newline + 1)..];
        }
    }
}
