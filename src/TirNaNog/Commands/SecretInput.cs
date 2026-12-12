using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Was die Befehle <c>source key</c> und <c>secrets</c> teilen (Vertrag 0009, „Befehlszeile"): Schlüssel und
/// Passwort kommen nie als Argument, sondern verdeckt vom Terminal oder als eine Zeile der Standardeingabe.
/// Kein Befehl schreibt einen der beiden Werte in eine Ausgabe.
/// </summary>
internal static class SecretInput
{
    public const string PasswordQuestion = "Passwort für den Schlüsselspeicher: ";

    /// <summary>Am Terminal fragt der Befehl verdeckt; sonst liest er eine Zeile von der Standardeingabe.</summary>
    public static bool Terminal => Cli.Host.ReadHidden is not null;

    /// <summary>
    /// Ein Schlüssel oder Passwort: am Terminal verdeckt gefragt, sonst die nächste Zeile der Standardeingabe.
    /// null: abgebrochen, oder es gibt weder Terminal noch Eingabe.
    /// </summary>
    public static string? Ask(string question)
    {
        var host = Cli.Host;
        if (host.ReadHidden is { } hidden)
        {
            return hidden(question);
        }

        return host.InputRedirected ? host.Input.ReadLine() : null;
    }

    /// <summary>Der Stand des Schlüsselspeichers; bei einem Fehler steht er in <paramref name="error"/>.</summary>
    public static SecretStoreStatus? Status(string command, TextWriter? envelope, TextWriter error) =>
        Remote.Try(command, Methods.SecretsStatus, null, envelope, error) is { } answer
            ? answer.Deserialize(ProtocolJson.Default.SecretStoreStatus)
            : null;

    /// <summary>Fragt nach dem Passwort und schließt auf; false: abgebrochen oder abgelehnt, der Grund steht in <paramref name="error"/>.</summary>
    public static bool Unlock(string command, TextWriter? envelope, TextWriter error, out JsonElement status)
    {
        status = default;
        if (Ask(PasswordQuestion) is not { } password)
        {
            error.WriteLine($"{command}: Abgebrochen; der Schlüsselspeicher bleibt zu.");
            return false;
        }

        var parameters = RpcConnection.ToElement(new SecretsUnlockParams(password), ProtocolJson.Default.SecretsUnlockParams);
        if (Remote.Try(command, Methods.SecretsUnlock, parameters, envelope, error) is not { } answer)
        {
            return false;
        }

        status = answer;
        return true;
    }

    /// <summary>„kein Schlüssel", „1 Schlüssel", „3 Schlüssel".</summary>
    public static string Count(int keys) => keys == 0 ? "kein Schlüssel" : $"{keys} Schlüssel";
}
