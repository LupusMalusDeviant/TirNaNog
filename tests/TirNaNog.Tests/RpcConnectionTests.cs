using System.Text;
using System.Text.Json;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>Tests für RpcConnection: JSON-RPC 2.0, eine Nachricht je Zeile, beide Richtungen (Vertrag 0002).</summary>
public sealed class RpcConnectionTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Ein Server, der "echo" beantwortet, bei "fehler" einen Fehler mit Daten wirft und sonst ablehnt.</summary>
    private static Task<JsonElement> Serve(string method, JsonElement? parameters, CancellationToken cancellationToken) =>
        method switch
        {
            "echo" => Task.FromResult(parameters ?? Json("{}")),
            "fehler" => throw new RpcException(ErrorCodes.StateForbids, "geht gerade nicht", Json("""{"reason":"darum"}""")),
            "langsam" => SlowAsync(cancellationToken),
            _ => throw new RpcException(ErrorCodes.MethodNotFound, $"Unbekannte Methode: {method}"),
        };

    private static async Task<JsonElement> SlowAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        return Json("\"langsam\"");
    }

    private static (RpcConnection Client, RpcConnection Server, Task ClientLoop, Task ServerLoop) Connect(
        Action<string, JsonElement?>? onNotification = null)
    {
        var (left, right) = DuplexStream.CreatePair();
        var client = new RpcConnection(left, handler: null, onNotification);
        var server = new RpcConnection(right, Serve);
        return (client, server, client.RunAsync(Cancel), server.RunAsync(Cancel));
    }

    /// <summary>Schreibt eine rohe Zeile an einen Server und liest dessen Antwortzeile.</summary>
    private static async Task<JsonElement> RawAsync(string line)
    {
        var (left, right) = DuplexStream.CreatePair();
        await using var server = new RpcConnection(right, Serve);
        _ = server.RunAsync(Cancel);
        await left.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), Cancel);
        await left.FlushAsync(Cancel);
        var reader = new LineReader(left, RpcConnection.MaxLineBytes);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limit);
        var answer = await reader.ReadLineAsync(timeout.Token);
        return Json(Encoding.UTF8.GetString(answer!.Value.Span));
    }

    [Fact]
    public async Task A_call_gets_its_result()
    {
        var (client, server, _, _) = Connect();
        await using var c = client;
        await using var s = server;

        var result = await client.CallAsync("echo", Json("""{"text":"Tír na nÓg"}"""), Cancel);

        result.GetProperty("text").GetString().ShouldBe("Tír na nÓg");
    }

    [Fact]
    public async Task An_error_comes_back_with_code_message_and_data()
    {
        var (client, server, _, _) = Connect();
        await using var c = client;
        await using var s = server;

        var failure = await Should.ThrowAsync<RpcException>(() => client.CallAsync("fehler", null, Cancel));

        failure.Code.ShouldBe(ErrorCodes.StateForbids);
        failure.Message.ShouldBe("geht gerade nicht");
        failure.Data!.Value.GetProperty("reason").GetString().ShouldBe("darum");
    }

    [Fact]
    public async Task Answers_find_their_call_even_when_they_arrive_out_of_order()
    {
        var (client, server, _, _) = Connect();
        await using var c = client;
        await using var s = server;

        var slow = client.CallAsync("langsam", null, Cancel);
        var fast = await client.CallAsync("echo", Json("""{"n":2}"""), Cancel);

        slow.IsCompleted.ShouldBeFalse();
        fast.GetProperty("n").GetInt32().ShouldBe(2);
        (await slow).GetString().ShouldBe("langsam");
    }

    [Fact]
    public async Task A_notification_reaches_the_other_side_and_gets_no_answer()
    {
        var received = new TaskCompletionSource<(string, JsonElement?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (client, server, _, _) = Connect((method, parameters) => received.TrySetResult((method, parameters)));
        await using var c = client;
        await using var s = server;

        await server.NotifyAsync(
            Methods.SessionRemoved, new SessionRemovedNotice("01JE"), ProtocolJson.Default.SessionRemovedNotice, Cancel);

        var (method, parameters) = await received.Task.WaitAsync(Limit, Cancel);
        method.ShouldBe(Methods.SessionRemoved);
        parameters!.Value.GetProperty("sessionId").GetString().ShouldBe("01JE");
    }

    [Fact]
    public async Task A_side_without_handler_refuses_calls()
    {
        var (client, server, _, _) = Connect();
        await using var c = client;
        await using var s = server;

        var failure = await Should.ThrowAsync<RpcException>(() => server.CallAsync("echo", null, Cancel));

        failure.Code.ShouldBe(ErrorCodes.MethodNotFound);
    }

    [Fact]
    public async Task Invalid_json_is_answered_with_a_parse_error()
    {
        var answer = await RawAsync("das ist kein json");

        answer.GetProperty("error").GetProperty("code").GetInt32().ShouldBe(ErrorCodes.ParseError);
        answer.GetProperty("jsonrpc").GetString().ShouldBe("2.0");
    }

    [Fact]
    public async Task The_answer_carries_the_id_of_the_call()
    {
        var answer = await RawAsync("""{"jsonrpc":"2.0","id":42,"method":"echo","params":{"a":1}}""");

        answer.GetProperty("id").GetInt64().ShouldBe(42);
        answer.GetProperty("result").GetProperty("a").GetInt32().ShouldBe(1);
        answer.TryGetProperty("error", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task A_line_over_one_mebibyte_ends_the_connection()
    {
        var (left, right) = DuplexStream.CreatePair();
        await using var server = new RpcConnection(right, Serve);
        var loop = server.RunAsync(Cancel);

        var writing = left.WriteAsync(new byte[RpcConnection.MaxLineBytes + 16 * 1024], Cancel).AsTask();

        await loop.WaitAsync(Limit, Cancel);
        server.Closed.IsCancellationRequested.ShouldBeTrue();
        await left.DisposeAsync();
        await Task.WhenAny(writing, Task.Delay(Limit, Cancel));
    }

    [Fact]
    public async Task Pending_calls_fail_when_the_connection_ends()
    {
        var (client, server, _, _) = Connect();
        await using var c = client;

        var call = client.CallAsync("langsam", null, Cancel);
        await server.DisposeAsync();

        await Should.ThrowAsync<IOException>(() => call.WaitAsync(Limit, Cancel));
    }

    [Fact]
    public void Missing_or_wrong_parameters_are_invalid_params()
    {
        Should.Throw<RpcException>(() => RpcConnection.ReadParams(null, ProtocolJson.Default.SessionIdParams))
            .Code.ShouldBe(ErrorCodes.InvalidParams);
        Should.Throw<RpcException>(() => RpcConnection.ReadParams(Json("""{"sessionId":7}"""), ProtocolJson.Default.SessionIdParams))
            .Code.ShouldBe(ErrorCodes.InvalidParams);
    }

    [Fact]
    public async Task Closing_twice_is_harmless()
    {
        var (client, server, clientLoop, _) = Connect();
        await using var s = server;

        await client.DisposeAsync();
        await client.DisposeAsync();

        await clientLoop.WaitAsync(Limit, Cancel);
    }
}
