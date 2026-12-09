using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace TirNaNog.Protocol;

/// <summary>Ein Fehler, der als JSON-RPC-Fehler über die Leitung geht oder von dort kam.</summary>
public sealed class RpcException : Exception
{
    public RpcException()
        : this(ErrorCodes.InternalError, "Interner Fehler.")
    {
    }

    public RpcException(string message)
        : this(ErrorCodes.InternalError, message)
    {
    }

    public RpcException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = ErrorCodes.InternalError;
    }

    public RpcException(int code, string message, JsonElement? data = null)
        : base(message)
    {
        Code = code;
        Data = data;
    }

    public int Code { get; }

    public new JsonElement? Data { get; }
}

/// <summary>
/// Eine Verbindung auf dem Steuerkanal: JSON-RPC 2.0, eine Nachricht je Zeile. Beide Seiten benutzen
/// dieselbe Klasse; wer Aufrufe annimmt, gibt einen Handler mit.
/// </summary>
public sealed class RpcConnection : IAsyncDisposable
{
    /// <summary>Eine längere Zeile beendet die Verbindung (Vertrag 0002).</summary>
    public const int MaxLineBytes = 1024 * 1024;

    private readonly Stream _stream;
    private readonly Func<string, JsonElement?, CancellationToken, Task<JsonElement>>? _handler;
    private readonly Action<string, JsonElement?>? _onNotification;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly CancellationTokenSource _closed = new();
    private long _nextId;
    private int _disposed;

    public RpcConnection(
        Stream stream,
        Func<string, JsonElement?, CancellationToken, Task<JsonElement>>? handler = null,
        Action<string, JsonElement?>? onNotification = null)
    {
        _stream = stream;
        _handler = handler;
        _onNotification = onNotification;
    }

    /// <summary>Wird ausgelöst, sobald die Leseschleife endet, aus welchem Grund auch immer.</summary>
    public CancellationToken Closed => _closed.Token;

    public static JsonElement ToElement<T>(T value, JsonTypeInfo<T> type) =>
        JsonSerializer.SerializeToElement(value, type);

    /// <summary>Liest Parameter; fehlen sie oder passen sie nicht, ist das -32602.</summary>
    public static T ReadParams<T>(JsonElement? parameters, JsonTypeInfo<T> type)
    {
        if (parameters is not { ValueKind: JsonValueKind.Object } element)
        {
            throw new RpcException(ErrorCodes.InvalidParams, "Parameter fehlen.");
        }

        try
        {
            return element.Deserialize(type)
                ?? throw new RpcException(ErrorCodes.InvalidParams, "Parameter fehlen.");
        }
        catch (JsonException e)
        {
            throw new RpcException(ErrorCodes.InvalidParams, $"Parameter ungültig: {e.Message}");
        }
    }

    /// <summary>Liest Nachrichten, bis die Gegenseite schließt oder eine Zeile zu lang ist.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
        var reader = new LineReader(_stream, MaxLineBytes);
        try
        {
            while (await reader.ReadLineAsync(linked.Token).ConfigureAwait(false) is { } line)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                await DispatchAsync(line, linked.Token).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidDataException)
        {
            // Gegenseite weg, abgebrochen oder Zeile zu lang: die Verbindung endet.
        }
        finally
        {
            await _closed.CancelAsync().ConfigureAwait(false);
            foreach (var pending in _pending.Values)
            {
                pending.TrySetException(new IOException("Verbindung zum Dienst beendet."));
            }
        }
    }

    public async Task<TResult> CallAsync<TParams, TResult>(
        string method,
        TParams parameters,
        JsonTypeInfo<TParams> parametersType,
        JsonTypeInfo<TResult> resultType,
        CancellationToken cancellationToken)
    {
        var result = await CallAsync(method, ToElement(parameters, parametersType), cancellationToken)
            .ConfigureAwait(false);
        return result.Deserialize(resultType)
            ?? throw new RpcException(ErrorCodes.InternalError, $"Leere Antwort auf {method}.");
    }

    public async Task<JsonElement> CallAsync(string method, JsonElement? parameters, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = completion;
        try
        {
            await WriteAsync(new RpcEnvelope { Id = id, Method = method, Params = parameters }, cancellationToken)
                .ConfigureAwait(false);
            return await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    public Task NotifyAsync<T>(string method, T parameters, JsonTypeInfo<T> type, CancellationToken cancellationToken) =>
        WriteAsync(new RpcEnvelope { Method = method, Params = ToElement(parameters, type) }, cancellationToken);

    /// <summary>Schließt die Verbindung. Mehrfach und von mehreren Seiten aufrufbar.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Die Leseschleife löst _closed selbst noch einmal aus; deshalb bleibt die Quelle bestehen.
        await _closed.CancelAsync().ConfigureAwait(false);
        await _stream.DisposeAsync().ConfigureAwait(false);
    }

    private async Task DispatchAsync(ReadOnlyMemory<byte> line, CancellationToken cancellationToken)
    {
        RpcEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize(line.Span, ProtocolJson.Default.RpcEnvelope);
        }
        catch (JsonException)
        {
            await WriteErrorAsync(null, ErrorCodes.ParseError, "Kein gültiges JSON.", null, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (envelope is null)
        {
            await WriteErrorAsync(null, ErrorCodes.InvalidRequest, "Leere Nachricht.", null, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (envelope.Method is null)
        {
            // Antwort auf einen eigenen Aufruf.
            if (envelope.Id is { } answered && _pending.TryGetValue(answered, out var completion))
            {
                if (envelope.Error is { } error)
                {
                    completion.TrySetException(new RpcException(error.Code, error.Message, error.Data));
                }
                else
                {
                    completion.TrySetResult(envelope.Result ?? default);
                }
            }

            return;
        }

        if (envelope.Id is not { } id)
        {
            _onNotification?.Invoke(envelope.Method, envelope.Params);
            return;
        }

        if (_handler is null)
        {
            await WriteErrorAsync(id, ErrorCodes.MethodNotFound, $"Unbekannte Methode: {envelope.Method}", null, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        // Aufrufe laufen nebeneinander, damit ein langsamer den Kanal nicht aufhält.
        _ = Task.Run(() => HandleAsync(id, envelope.Method, envelope.Params, cancellationToken), cancellationToken);
    }

    private async Task HandleAsync(long id, string method, JsonElement? parameters, CancellationToken cancellationToken)
    {
        try
        {
            JsonElement result;
            try
            {
                result = await _handler!(method, parameters, cancellationToken).ConfigureAwait(false);
            }
            catch (RpcException e)
            {
                await WriteErrorAsync(id, e.Code, e.Message, e.Data, cancellationToken).ConfigureAwait(false);
                return;
            }

            await WriteAsync(new RpcEnvelope { Id = id, Result = result }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Die Gegenseite ist weg; es gibt niemanden mehr, dem man antworten könnte.
        }
    }

    private Task WriteErrorAsync(long? id, int code, string message, JsonElement? data, CancellationToken cancellationToken) =>
        WriteAsync(new RpcEnvelope { Id = id, Error = new RpcError(code, message) { Data = data } }, cancellationToken);

    private async Task WriteAsync(RpcEnvelope envelope, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, ProtocolJson.Default.RpcEnvelope);
        var line = new byte[bytes.Length + 1];
        bytes.CopyTo(line, 0);
        line[^1] = (byte)'\n';

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
