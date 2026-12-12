using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Commands;

/// <summary>
/// Befehl secrets: der Schlüsselspeicher des Hubs (Vertrag 0009) – Stand zeigen, Passwort setzen oder ändern,
/// auf- und zuschließen, leeren. Das Passwort fragt der Befehl verdeckt am Terminal ab oder liest es als
/// Zeile von der Standardeingabe; als Argument weist er es ab. Schreibt nur in die übergebenen Writer, nie
/// direkt auf die Console, und nie ein Passwort.
/// </summary>
internal static class Secrets
{
    public const string YesSwitch = "--yes";

    public const string NoInput = "Keine Eingabe; nichts geändert.";

    public static ExitCode Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        var parsed = Arguments.Parse(args, [Remote.JsonSwitch, YesSwitch], [], out var problem);
        if (parsed is null)
        {
            error.WriteLine($"secrets: {problem}");
            return ExitCode.Usage;
        }

        var json = parsed.Has(Remote.JsonSwitch);
        var yes = parsed.Has(YesSwitch);
        if (yes && parsed.Rest is not ["reset"])
        {
            error.WriteLine($"secrets: {YesSwitch} gibt es nur bei reset");
            return ExitCode.Usage;
        }

        switch (parsed.Rest)
        {
            case []:
                return Remote.Call("secrets", Methods.SecretsStatus, null, json, output, error, status => output.WriteLine(Describe(Read(status))));

            case ["password"]:
                return Password(json, output, error);

            case ["unlock"]:
                return Unlock(json, output, error);

            case ["lock"]:
                return Remote.Call(
                    "secrets lock", Methods.SecretsLock, null, json, output, error,
                    status => output.WriteLine(Read(status) is { State: SecretStoreState.None }
                        ? "Es gibt noch keinen Schlüsselspeicher."
                        : $"Schlüsselspeicher zu, {SecretInput.Count(Read(status).Keys)}."));

            case ["reset"]:
                return Reset(yes, json, output, error);

            case ["password" or "unlock", ..]:
                error.WriteLine(
                    $"secrets {parsed.Rest[0]}: Das Passwort gehört nicht auf die Befehlszeile: es stünde im Verlauf der Shell. "
                    + "Der Befehl fragt danach.");
                return ExitCode.Usage;

            default:
                error.WriteLine("secrets: erwartet nichts, password, unlock, lock oder reset");
                return ExitCode.Usage;
        }
    }

    /// <summary>Der Stand in einem Satz, mit dem Befehl, der als Nächstes hilft.</summary>
    public static string Describe(SecretStoreStatus status) => status.State switch
    {
        SecretStoreState.None => $"Schlüsselspeicher: noch nicht angelegt. Anlegen mit: {Cli.Name} secrets password",
        SecretStoreState.Locked =>
            $"Schlüsselspeicher: zu, {SecretInput.Count(status.Keys)}. Aufschließen mit: {Cli.Name} secrets unlock",
        _ => $"Schlüsselspeicher: offen, {SecretInput.Count(status.Keys)}.",
    };

    private static SecretStoreStatus Read(JsonElement status) =>
        status.Deserialize(ProtocolJson.Default.SecretStoreStatus) ?? new SecretStoreStatus(SecretStoreState.None, 0);

    /// <summary>Legt den Speicher an oder ändert das Passwort; ein vorhandenes braucht das bisherige (Regel 2).</summary>
    private static ExitCode Password(bool json, TextWriter output, TextWriter error)
    {
        const string Command = "secrets password";
        if (SecretInput.Status(Command, json ? output : null, error) is not { } status)
        {
            return ExitCode.Failed;
        }

        var exists = status.State != SecretStoreState.None;
        string? current = null;
        if (exists && (current = SecretInput.Ask("Bisheriges Passwort: ")) is null)
        {
            error.WriteLine($"{Command}: {NoInput}");
            return ExitCode.Failed;
        }

        if (SecretInput.Ask($"Neues Passwort für den Schlüsselspeicher (mindestens {SecretRules.MinPasswordLength} Zeichen): ") is not { } password)
        {
            error.WriteLine($"{Command}: {NoInput}");
            return ExitCode.Failed;
        }

        if (SecretRules.PasswordProblem(password) is { } wrong)
        {
            error.WriteLine($"{Command}: {wrong}");
            return ExitCode.Failed;
        }

        // Am Terminal sieht niemand, was er tippt: ein Tippfehler wäre ein Passwort, das keiner kennt.
        if (SecretInput.Terminal && SecretInput.Ask("Neues Passwort wiederholen: ") != password)
        {
            error.WriteLine($"{Command}: Die beiden Eingaben stimmen nicht überein; nichts geändert.");
            return ExitCode.Failed;
        }

        var parameters = RpcConnection.ToElement(
            new SecretsSetPasswordParams(password, current), ProtocolJson.Default.SecretsSetPasswordParams);
        return Remote.Call(
            Command, Methods.SecretsSetPassword, parameters, json, output, error,
            _ => output.WriteLine(exists
                ? "Passwort geändert; der Schlüsselspeicher ist offen."
                : "Schlüsselspeicher angelegt; er ist offen. Das Passwort steht nirgends: wer es vergisst, muss den Speicher leeren."));
    }

    private static ExitCode Unlock(bool json, TextWriter output, TextWriter error)
    {
        const string Command = "secrets unlock";
        var envelope = json ? output : null;
        if (SecretInput.Status(Command, envelope, error) is not { } status)
        {
            return ExitCode.Failed;
        }

        switch (status.State)
        {
            case SecretStoreState.None:
                error.WriteLine($"{Command}: Es gibt noch keinen Schlüsselspeicher. Anlegen mit: {Cli.Name} secrets password");
                return ExitCode.Failed;

            case SecretStoreState.Open:
                output.WriteLine(json
                    ? JsonSerializer.Serialize(status, ProtocolJson.Default.SecretStoreStatus)
                    : "Der Schlüsselspeicher ist schon offen.");
                return ExitCode.Ok;
        }

        if (!SecretInput.Unlock(Command, envelope, error, out var opened))
        {
            return ExitCode.Failed;
        }

        output.WriteLine(json ? opened.GetRawText() : $"Schlüsselspeicher offen, {SecretInput.Count(Read(opened).Keys)}.");
        return ExitCode.Ok;
    }

    /// <summary>Leert den Speicher nach Rückfrage: alle Schlüssel und das Passwort (Regel 10).</summary>
    private static ExitCode Reset(bool yes, bool json, TextWriter output, TextWriter error)
    {
        const string Command = "secrets reset";
        if (json && !yes)
        {
            error.WriteLine($"{Command}: mit {Remote.JsonSwitch} wird nicht nachgefragt; zum Leeren {YesSwitch} angeben");
            return ExitCode.Usage;
        }

        if (SecretInput.Status(Command, json ? output : null, error) is not { } status)
        {
            return ExitCode.Failed;
        }

        if (status.State == SecretStoreState.None)
        {
            output.WriteLine(json
                ? JsonSerializer.Serialize(status, ProtocolJson.Default.SecretStoreStatus)
                : "Es gibt keinen Schlüsselspeicher; nichts zu leeren.");
            return ExitCode.Ok;
        }

        if (!yes)
        {
            output.WriteLine(
                $"Das löscht alle gespeicherten Schlüssel ({status.Keys}) und das Passwort des Schlüsselspeichers. "
                + "Die Quellen bleiben. Zurückholen lässt sich nichts.");
            var host = Cli.Host;
            if (host.InputRedirected)
            {
                error.WriteLine($"{Command}: Nichts geleert. Ohne Terminal braucht das {YesSwitch}.");
                return ExitCode.Failed;
            }

            output.Write("Leeren? [j/N] ");
            output.Flush();
            if ((host.Input.ReadLine() ?? string.Empty).Trim().ToLowerInvariant() is not ("j" or "ja" or "y" or "yes"))
            {
                output.WriteLine("Nichts geleert.");
                return ExitCode.Ok;
            }
        }

        var parameters = RpcConnection.ToElement(new SecretsResetParams(Confirm: true), ProtocolJson.Default.SecretsResetParams);
        return Remote.Call(
            Command, Methods.SecretsReset, parameters, json, output, error, _ => output.WriteLine("Schlüsselspeicher geleert."));
    }
}
