using System.IO.Pipes;

namespace TirNaNog.Dienst;

/// <summary>
/// Ein Datenkanal zu einem angehängten Terminal (Vertrag 0002): erst der Puffer der Sitzung, dann die
/// laufende Ausgabe; in der Gegenrichtung die Tastatureingabe. Ein langsamer Client hält nie die CLI auf:
/// stauen sich mehr als 4 MiB, fallen die ältesten Bytes weg.
/// </summary>
internal sealed class DataChannel : IDisposable
{
    public const int MaxPendingBytes = 4 * 1024 * 1024;

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly Queue<byte[]> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly NamedPipeServerStream _pipe;
    private readonly Func<ReadOnlyMemory<byte>, Task> _onInput;
    private long _pendingBytes;
    private bool _completed;

    public DataChannel(string pipeName, object owner, byte[] replay, Func<ReadOnlyMemory<byte>, Task> onInput)
    {
        PipeName = pipeName;
        Owner = owner;
        _onInput = onInput;
        _pipe = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        if (replay.Length > 0)
        {
            _queue.Enqueue(replay);
            _pendingBytes = replay.Length;
        }
    }

    public string PipeName { get; }

    /// <summary>Die Verbindung, die angehängt hat; mit ihr endet der Kanal.</summary>
    public object Owner { get; }

    /// <summary>Laufende Ausgabe für diesen Client.</summary>
    public void Enqueue(ReadOnlySpan<byte> bytes)
    {
        lock (_lock)
        {
            if (_completed)
            {
                return;
            }

            _queue.Enqueue(bytes.ToArray());
            _pendingBytes += bytes.Length;
            while (_pendingBytes > MaxPendingBytes && _queue.Count > 1)
            {
                _pendingBytes -= _queue.Dequeue().Length;
            }
        }

        _signal.Release();
    }

    /// <summary>Die Sitzung ist beendet: den Rest noch ausliefern, dann schließen.</summary>
    public void Complete()
    {
        lock (_lock)
        {
            _completed = true;
        }

        _signal.Release();
    }

    /// <summary>Sofort schließen, ohne Rest.</summary>
    public void Close() => _stop.Cancel();

    /// <summary>Erst aufrufen, wenn der Kanal aus der Sitzung ausgetragen und <see cref="RunAsync"/> zu Ende ist.</summary>
    public void Dispose()
    {
        _pipe.Dispose();
        _signal.Dispose();
        _stop.Dispose();
    }

    /// <summary>Wartet auf den Client und bedient ihn, bis eine Seite schließt.</summary>
    public async Task RunAsync()
    {
        try
        {
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
            {
                connect.CancelAfter(ConnectTimeout);
                await _pipe.WaitForConnectionAsync(connect.Token).ConfigureAwait(false);
            }

            var input = PumpInputAsync();
            await PumpOutputAsync().ConfigureAwait(false);
            await _stop.CancelAsync().ConfigureAwait(false);
            await input.ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Client weg, nie gekommen oder Kanal geschlossen.
        }
        finally
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            await _pipe.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task PumpOutputAsync()
    {
        while (true)
        {
            byte[]? chunk;
            bool finished;
            lock (_lock)
            {
                finished = !_queue.TryDequeue(out chunk) && _completed;
                if (chunk is not null)
                {
                    _pendingBytes = Math.Max(0, _pendingBytes - chunk.Length);
                }
            }

            if (chunk is not null)
            {
                await _pipe.WriteAsync(chunk, _stop.Token).ConfigureAwait(false);
                continue;
            }

            if (finished)
            {
                await _pipe.FlushAsync(_stop.Token).ConfigureAwait(false);
                return;
            }

            await _signal.WaitAsync(_stop.Token).ConfigureAwait(false);
        }
    }

    private async Task PumpInputAsync()
    {
        var buffer = new byte[4096];
        try
        {
            while (true)
            {
                var read = await _pipe.ReadAsync(buffer, _stop.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                await _onInput(buffer.AsMemory(0, read)).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Der Client hat geschlossen.
        }

        // Ohne Client gibt es niemanden mehr, dem die Ausgabe gälte.
        await _stop.CancelAsync().ConfigureAwait(false);
    }
}
