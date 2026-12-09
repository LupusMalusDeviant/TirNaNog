namespace TirNaNog.Protocol;

/// <summary>Liest Zeilen (bis \n) aus einem Strom und verweigert Zeilen über einer festen Größe.</summary>
public sealed class LineReader
{
    private readonly Stream _stream;
    private readonly int _maxLineBytes;
    private byte[] _buffer = new byte[8192];
    private int _start;
    private int _end;

    public LineReader(Stream stream, int maxLineBytes)
    {
        _stream = stream;
        _maxLineBytes = maxLineBytes;
    }

    /// <summary>
    /// Die nächste Zeile ohne Zeilenende, oder null am Ende des Stroms. Der Speicher gilt nur bis zum
    /// nächsten Aufruf. Eine zu lange Zeile ist eine <see cref="InvalidDataException"/>.
    /// </summary>
    public async ValueTask<ReadOnlyMemory<byte>?> ReadLineAsync(CancellationToken cancellationToken)
    {
        var scanned = _start;
        while (true)
        {
            var newline = Array.IndexOf(_buffer, (byte)'\n', scanned, _end - scanned);
            if (newline >= 0)
            {
                var length = newline - _start;
                if (length > _maxLineBytes)
                {
                    // Auch eine zu lange Zeile, die in einem Stück ankam, gilt nicht.
                    throw new InvalidDataException($"Zeile länger als {_maxLineBytes} Bytes.");
                }

                if (length > 0 && _buffer[newline - 1] == (byte)'\r')
                {
                    length--;
                }

                var line = new ReadOnlyMemory<byte>(_buffer, _start, length);
                _start = newline + 1;
                return line;
            }

            if (_end - _start > _maxLineBytes)
            {
                throw new InvalidDataException($"Zeile länger als {_maxLineBytes} Bytes.");
            }

            scanned = Compact();
            var read = await _stream.ReadAsync(_buffer.AsMemory(_end), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                // Ein Rest ohne Zeilenende ist keine Nachricht.
                return null;
            }

            _end += read;
        }
    }

    /// <summary>Schiebt den Rest an den Anfang und schafft Platz; liefert, ab wo weiterzusuchen ist.</summary>
    private int Compact()
    {
        var pending = _end - _start;
        if (_start > 0)
        {
            Buffer.BlockCopy(_buffer, _start, _buffer, 0, pending);
            _start = 0;
            _end = pending;
        }

        if (_end == _buffer.Length)
        {
            Array.Resize(ref _buffer, _buffer.Length * 2);
        }

        return pending;
    }
}
