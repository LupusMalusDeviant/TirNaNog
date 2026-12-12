using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Woher der Schlüssel einer Quelle beim Start käme (Vertrag 0009). Die JSON-Namen sind Teil des Protokolls.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SourceKeyOrigin>))]
public enum SourceKeyOrigin
{
    /// <summary>Die Quelle hat keinen Schlüssel.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>Aus der Umgebungsvariable, deren Namen die Quelle nennt (Vertrag 0008, Regel 23).</summary>
    [JsonStringEnumMemberName("variable")]
    Variable,

    /// <summary>Aus dem Schlüsselspeicher des Hubs.</summary>
    [JsonStringEnumMemberName("store")]
    Store,
}

/// <summary>Stand des Schlüsselspeichers (Vertrag 0009, Regel 2). Die JSON-Namen sind Teil des Protokolls.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SecretStoreState>))]
public enum SecretStoreState
{
    /// <summary>Es gibt noch keinen Speicher: kein Passwort gesetzt.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>Zu; so steht er nach jedem Start des Dienstes.</summary>
    [JsonStringEnumMemberName("locked")]
    Locked,

    [JsonStringEnumMemberName("open")]
    Open,
}

/// <summary>Was der Hub über seinen Schlüsselspeicher sagt: nie einen Wert.</summary>
/// <param name="Keys">Wie viele Schlüssel gespeichert sind; das weiß der Dienst auch bei geschlossenem Speicher.</param>
public sealed record SecretStoreStatus(SecretStoreState State, int Keys);

/// <summary>
/// Die Regeln des Schlüsselspeichers ohne Ein- und Ausgabe (Vertrag 0009). Keine Meldung von hier nennt
/// einen Schlüssel oder ein Passwort.
/// </summary>
public static class SecretRules
{
    /// <summary>
    /// Der feste Name, unter dem eine CLI, die nur den Namen einer Variable nimmt, einen gespeicherten
    /// Schlüssel bekommt (Regel 7, V4). Er fällt aus jeder Sitzung, die nicht so gebunden ist.
    /// </summary>
    public const string SourceKeyVariable = "TIRNANOG_SOURCE_KEY";

    public const int MaxKeyLength = 4096;

    public const int MinPasswordLength = 12;

    public const int MaxPasswordLength = 256;

    /// <summary>So viele falsche Passwörter in Folge bleiben ohne Wartezeit.</summary>
    public const int FreeAttempts = 5;

    /// <summary>Länger wartet der Dienst vor einem weiteren Versuch nie.</summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(1);

    /// <summary>Was an einer Quelle steht, deren Schlüssel gespeichert, der Speicher aber zu ist (Regel 10).</summary>
    public const string LockedProblem = "Der Schlüsselspeicher ist zu.";

    /// <summary>
    /// true: ein Profil startet nur deshalb nicht, weil der Speicher zu ist. Sein Grund beginnt dann mit
    /// <see cref="LockedProblem"/>; die Oberfläche fragt in dem Fall nach dem Passwort, statt den Start zu
    /// sperren (Vertrag 0009, „Oberfläche").
    /// </summary>
    public static bool WaitsForUnlock(string? reason) =>
        reason is not null && reason.StartsWith(LockedProblem, StringComparison.Ordinal);

    /// <summary>
    /// Was an einer Quelle steht, die eine Variable nennt, die beim Start des Dienstes nicht gesetzt war
    /// (Vertrag 0008, Regel 23; in der Befehlszeile „fehlt").
    /// </summary>
    public static string VariableMissing(string variable) => $"Die Variable {variable} ist nicht gesetzt.";

    /// <summary>Was an einer Quelle steht, deren gespeicherter Wert sich nicht mehr lesen lässt (Regel 10).</summary>
    public const string UnreadableProblem = "Der gespeicherte Schlüssel ist nicht lesbar; trage ihn neu ein.";

    /// <summary>
    /// Bringt einen eingegebenen Schlüssel in Form: Leerraum an beiden Enden fällt weg (ein eingefügter
    /// Zeilenumbruch), danach 1 bis <see cref="MaxKeyLength"/> Zeichen ohne Steuerzeichen. Liefert null und
    /// den Grund, wenn das nicht passt.
    /// </summary>
    public static string? NormalizeKey(string? key, out string? problem)
    {
        var trimmed = key?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            problem = "Der Schlüssel ist leer.";
            return null;
        }

        if (trimmed.Length > MaxKeyLength)
        {
            problem = $"Der Schlüssel hat höchstens {MaxKeyLength} Zeichen.";
            return null;
        }

        if (trimmed.Any(char.IsControl))
        {
            problem = "Der Schlüssel enthält keine Steuerzeichen, auch keinen Zeilenumbruch in der Mitte.";
            return null;
        }

        problem = null;
        return trimmed;
    }

    /// <summary>
    /// Prüft ein neues Passwort: <see cref="MinPasswordLength"/> bis <see cref="MaxPasswordLength"/> Zeichen
    /// ohne Steuerzeichen; Leerraum an den Enden zählt mit. Liefert den Grund, sonst null.
    /// </summary>
    public static string? PasswordProblem(string? password)
    {
        if (password is null || password.Length < MinPasswordLength)
        {
            return $"Das Passwort hat mindestens {MinPasswordLength} Zeichen.";
        }

        if (password.Length > MaxPasswordLength)
        {
            return $"Das Passwort hat höchstens {MaxPasswordLength} Zeichen.";
        }

        return password.Any(char.IsControl) ? "Das Passwort enthält keine Steuerzeichen." : null;
    }

    /// <summary>
    /// Der Vorrang aus Regel 6: ein gespeicherter Schlüssel gilt; sonst, wenn genannt, die Variable; sonst
    /// hat die Quelle keinen Schlüssel.
    /// </summary>
    public static SourceKeyOrigin Origin(bool stored, string? keyVariable) =>
        stored ? SourceKeyOrigin.Store
        : string.IsNullOrEmpty(keyVariable) ? SourceKeyOrigin.None
        : SourceKeyOrigin.Variable;

    /// <summary>
    /// Wie lange der Dienst nach <paramref name="failedAttempts"/> falschen Passwörtern in Folge vor dem
    /// nächsten Versuch wartet: bis <see cref="FreeAttempts"/> gar nicht, dann eine Sekunde und je doppelt so
    /// lang, höchstens <see cref="MaxDelay"/>.
    /// </summary>
    public static TimeSpan DelayAfter(int failedAttempts)
    {
        if (failedAttempts < FreeAttempts)
        {
            return TimeSpan.Zero;
        }

        var doublings = Math.Min(failedAttempts - FreeAttempts, 6);
        var delay = TimeSpan.FromSeconds(1 << doublings);
        return delay < MaxDelay ? delay : MaxDelay;
    }
}
