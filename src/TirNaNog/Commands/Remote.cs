using System.Text.Json;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Der eine Protokollaufruf hinter einem Befehl (Vertrag 0002): verbinden, bei Bedarf den Dienst starten,
/// rufen, und jeden Fehler so melden, dass der Nutzer weiß, woran es liegt.
/// </summary>
internal static class Remote
{
    public const string JsonSwitch = "--json";

    public static ExitCode Call(
        string command,
        string method,
        JsonElement? parameters,
        bool json,
        TextWriter output,
        TextWriter error,
        Action<JsonElement> show)
    {
        if (Try(command, method, parameters, json ? output : null, error) is not { } result)
        {
            return ExitCode.Failed;
        }

        if (json)
        {
            output.WriteLine(result.GetRawText());
        }
        else
        {
            show(result);
        }

        return ExitCode.Ok;
    }

    /// <summary>
    /// Ruft den Dienst und liefert die Antwort, ohne sie zu zeigen: für Befehle aus mehreren Aufrufen. Bei
    /// einem Fehler steht er in <paramref name="error"/> und das Ergebnis ist null.
    /// </summary>
    /// <param name="envelope">Wohin ein Fehler des Dienstes zusätzlich als rohe Antwort geht (<c>--json</c>); null: nirgends.</param>
    public static JsonElement? Try(string command, string method, JsonElement? parameters, TextWriter? envelope, TextWriter error)
    {
        var host = Cli.Host;
        try
        {
            return CallAsync(host, method, parameters).GetAwaiter().GetResult();
        }
        catch (RpcException e) when (e.Code == ErrorCodes.ProtocolMismatch)
        {
            error.WriteLine($"{command}: {Mismatch(e)}");
        }
        catch (RpcException e)
        {
            if (envelope is { } output)
            {
                output.WriteLine(JsonSerializer.Serialize(
                    new RpcEnvelope { Error = new RpcError(e.Code, e.Message) { Data = e.Data } },
                    ProtocolJson.Default.RpcEnvelope));
            }

            error.WriteLine($"{command}: {e.Message}{Detail(e)}");
        }
        catch (HubNotAnsweringException)
        {
            error.WriteLine($"{command}: {Serve.NobodyAnswers(host)}");
        }
        catch (TimeoutException)
        {
            error.WriteLine(host.StartService is null
                ? $"{command}: Der Dienst ist nicht erreichbar (Pipe {host.PipeName}). Starten mit: {Cli.Name} serve"
                : $"{command}: Der Dienst wurde gestartet, hat aber seine Pipe nicht geöffnet ({host.PipeName}). "
                    + $"Der Grund steht in {Path.Combine(host.DataDir, "logs", "dienst.log")} oder zeigt sich mit: {Cli.Name} serve");
        }
        catch (InvalidOperationException e)
        {
            // Der Dienst ließ sich nicht starten; die Meldung nennt den Grund.
            error.WriteLine($"{command}: {e.Message}");
        }
        catch (IOException)
        {
            error.WriteLine($"{command}: Die Verbindung zum Dienst ist abgebrochen.");
        }

        return null;
    }

    private static async Task<JsonElement> CallAsync(CliHost host, string method, JsonElement? parameters)
    {
        var client = await HubLauncher.ConnectAsync(
            host.PipeName, Cli.Name, host.StartService, onNotification: null, host.Stop).ConfigureAwait(false);
        await using (client.ConfigureAwait(false))
        {
            return await client.CallAsync(method, parameters, host.Stop).ConfigureAwait(false);
        }
    }

    private static string Mismatch(RpcException e)
    {
        if (e.Data is { } data && data.Deserialize(ProtocolJson.Default.MismatchData) is { } versions)
        {
            var older = versions.Client < versions.Server ? "die Befehlszeile" : "der Dienst";
            return $"Protokollfassung passt nicht: Befehlszeile {versions.Client}, Dienst {versions.Server}. "
                + $"Älter ist {older}; beide müssen aus derselben Fassung stammen.";
        }

        return e.Message;
    }

    private static string Detail(RpcException e)
    {
        if (e.Data is not { ValueKind: JsonValueKind.Object } data)
        {
            return string.Empty;
        }

        foreach (var name in (string[])["detail", "reason"])
        {
            if (data.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text && text != e.Message)
            {
                return $" ({text})";
            }
        }

        return string.Empty;
    }
}
