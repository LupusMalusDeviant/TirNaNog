using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Der Schlüsselspeicher am Dienst (Vertrag 0009, „Methoden"): setzt und löscht den Schlüssel einer Quelle,
/// schließt den Speicher auf und zu und sagt den Clients, was sich geändert hat. Keine Methode für den
/// Steuerkanal gibt einen Schlüssel oder ein Passwort zurück, und keine Zeile im Protokoll des Dienstes
/// nennt einen Wert. Den Schlüssel liest nur <see cref="ReadForStart"/>, für den Start einer Sitzung.
/// </summary>
public sealed class SecretManager : IDisposable
{
    private readonly SecretStore _store;
    private readonly SourceManager _sources;
    private readonly HubLog _log;

    public SecretManager(SecretStore store, SourceManager sources, HubLog log)
    {
        _store = store;
        _sources = sources;
        _log = log;
        _sources.StoredKey = _store.Probe;
        _sources.ForgetKey = Forget;
    }

    /// <summary>Gerufen, wenn sich Stand oder Zahl der Schlüssel geändert haben; trägt nie einen Wert.</summary>
    public Action<SecretStoreStatus>? OnSecretsChanged { get; set; }

    public SecretStoreStatus Status() => _store.Status();

    /// <summary>Legt den Speicher an oder ändert das Passwort; danach ist er offen.</summary>
    public SecretStoreStatus SetPassword(string? password, string? current) =>
        Change(() => _store.SetPassword(password, current), "Passwort des Schlüsselspeichers gesetzt.");

    public SecretStoreStatus Unlock(string? password) =>
        Change(() => _store.Unlock(password), "Schlüsselspeicher aufgeschlossen.");

    public SecretStoreStatus Lock() => Change(_store.Lock, "Schlüsselspeicher zugeschlossen.");

    /// <summary>Leert den Speicher: alle Schlüssel und das Passwort. Ohne Bestätigung geschieht nichts.</summary>
    public SecretStoreStatus Reset(bool confirm)
    {
        if (!confirm)
        {
            throw Refused(SecretErrorKinds.Unconfirmed, "Leeren löscht alle gespeicherten Schlüssel und das Passwort; das braucht confirm: true.");
        }

        return Change(_store.Reset, "Schlüsselspeicher geleert.");
    }

    /// <summary>Speichert den Schlüssel einer Quelle der Art <c>compatible</c>; zurück kommt die Quelle, nie der Wert.</summary>
    public ModelSource SetKey(string sourceId, string? key)
    {
        SecretStoreStatus before;
        try
        {
            // Geprüft wird die Quelle einmal, unter der Sperre, und dort wird auch gespeichert: der Schlüssel
            // geht an die geprüfte Quelle – nicht an eine, die inzwischen unter ihrer Kennung entstanden ist
            // (N29 d). Den Stand des Speichers liest der Dienst erst danach: was an der Anfrage falsch ist,
            // erfährt der Aufrufer auch dann, wenn der Speicher nicht antwortet. Auch der Stand der Quelle
            // wird dafür nicht gelesen: er fragt die Tabelle der Schlüssel (N29 g).
            before = _sources.WhileKeyed(sourceId, () =>
            {
                if (SecretRules.NormalizeKey(key, out var problem) is null)
                {
                    throw InvalidKey(problem);
                }

                var status = _store.Status();
                _store.SetKey(sourceId, key);
                return status;
            });
        }
        catch (SecretStoreException e)
        {
            throw Translate(e);
        }

        _log.Write($"Schlüssel der Quelle {sourceId} gespeichert.");
        Tell(before);
        return _sources.Announce(sourceId);
    }

    /// <summary>Löscht den gespeicherten Schlüssel einer Quelle; ohne einen ändert sich nichts.</summary>
    public ModelSource ClearKey(string sourceId)
    {
        // Der Stand des Speichers erst nach der Prüfung der Quelle, aber vor dem Löschen: scheitert das Lesen,
        // ist noch nichts gelöscht.
        var (source, before, cleared) = _sources.WhileKeyed(sourceId, found =>
        {
            var status = _store.Status();
            return (found, status, _store.ClearKey(sourceId));
        });
        if (!cleared)
        {
            return source;
        }

        _log.Write($"Schlüssel der Quelle {sourceId} gelöscht.");
        Tell(before);
        return _sources.Announce(sourceId);
    }

    /// <summary>
    /// Der gespeicherte Schlüssel einer Quelle – nur für den Start einer Sitzung, deren Profil an diese Quelle
    /// gebunden ist (Vertrag 0009, Regel 4). Der Wert geht von hier nur in die Umgebung des gestarteten
    /// Prozesses.
    /// </summary>
    internal StoredKeyState ReadForStart(string sourceId, out string? value) => _store.TryRead(sourceId, out value);

    public void Dispose() => _store.Dispose();

    private static RpcException Refused(string kind, string message) => new(
        ErrorCodes.SecretStore, message, JsonSerializer.SerializeToElement(new SecretErrorData(kind), ProtocolJson.Default.SecretErrorData));

    private static RpcException InvalidKey(string? problem) => new(
        ErrorCodes.SourceInvalid,
        problem ?? "Der Schlüssel hat nicht die verlangte Form.",
        JsonSerializer.SerializeToElement(new FieldData("key"), ProtocolJson.Default.FieldData));

    /// <summary>Die Ablehnung des Speichers als Fehler des Protokolls; die Meldung nennt nie einen Wert.</summary>
    private static RpcException Translate(SecretStoreException e) => e.Error switch
    {
        SecretStoreError.InvalidKey => InvalidKey(e.Message),
        SecretStoreError.NoStore => Refused(SecretErrorKinds.None, e.Message),
        SecretStoreError.Locked => Refused(SecretErrorKinds.Locked, e.Message),
        SecretStoreError.WrongPassword => Refused(SecretErrorKinds.WrongPassword, e.Message),
        SecretStoreError.Wait => Refused(SecretErrorKinds.Wait, e.Message),
        SecretStoreError.InvalidPassword => Refused(SecretErrorKinds.InvalidPassword, e.Message),
        SecretStoreError.CurrentRequired => Refused(SecretErrorKinds.CurrentRequired, e.Message),
        _ => Refused(SecretErrorKinds.Unavailable, e.Message),
    };

    /// <summary>Der Schlüssel einer entfernten Quelle geht mit ihr (Regel 9).</summary>
    private void Forget(string sourceId)
    {
        var before = _store.Status();
        if (_store.ClearKey(sourceId))
        {
            _log.Write($"Schlüssel der Quelle {sourceId} gelöscht.");
            Tell(before);
        }
    }

    /// <summary>Führt eine Änderung am Speicher aus und sagt weiter, was sich für die Clients geändert hat.</summary>
    private SecretStoreStatus Change(Action change, string note)
    {
        var sources = _sources.List();
        var before = _store.Status();
        try
        {
            change();
        }
        catch (SecretStoreException e)
        {
            throw Translate(e);
        }

        _log.Write(note);
        var status = Tell(before);
        _sources.AnnounceKeys(sources);
        return status;
    }

    private SecretStoreStatus Tell(SecretStoreStatus before)
    {
        var status = _store.Status();
        if (status != before)
        {
            OnSecretsChanged?.Invoke(status);
        }

        return status;
    }
}
