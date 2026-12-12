using System.Globalization;
using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Was der Dialog einer Quelle am Schlüssel ändern will. Den Wert hält er nur, bis er beim Dienst ist.</summary>
/// <param name="Key">Der neu eingegebene Schlüssel; null: das Feld blieb leer.</param>
/// <param name="Clear">Der gespeicherte Schlüssel soll weg; gilt nur, wenn kein neuer eingegeben ist.</param>
public sealed record SourceKeyEdit(string? Key, bool Clear)
{
    public static SourceKeyEdit None { get; } = new(null, Clear: false);
}

/// <summary>Wozu der Dialog nach einem Passwort fragt.</summary>
public enum SecretPrompt
{
    /// <summary>Der Speicher ist zu; ein Feld.</summary>
    Unlock,

    /// <summary>Es gibt noch keinen Speicher; das neue Passwort zweimal.</summary>
    Create,

    /// <summary>Das bisherige Passwort und das neue zweimal.</summary>
    Change,
}

/// <summary>Die Zeile über der Liste in „Quellen": der Stand des Schlüsselspeichers und was sich damit tun lässt.</summary>
/// <param name="Locked">Zu: die Zeile mahnt, und es gibt „Aufschließen …"; sonst „Zuschließen" und „Passwort ändern …".</param>
public sealed record StoreBand(string Title, string Detail, bool Locked)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Title}, {Detail}";
}

/// <summary>
/// Wie die Oberfläche den Schlüsselspeicher nennt (Vertrag 0009, „Oberfläche"). An einer Stelle, damit es im
/// Dialog der Quelle, auf ihrer Karte und über der Liste gleich heißt. Kein Text von hier trägt einen
/// Schlüssel oder ein Passwort.
/// </summary>
public static class SecretText
{
    /// <summary>Der Satz unter dem Feld „Schlüssel".</summary>
    public const string StoredNote =
        "Der Schlüssel liegt verschlüsselt im Datenordner. Eine Sitzung über diese Quelle bekommt ihn; die CLI und was sie startet, können ihn lesen.";

    /// <summary>Der Satz unter einem neuen Passwort.</summary>
    public const string PasswordNote = "Dieses Passwort kann niemand zurückholen. Ist es weg, trägst du die Schlüssel neu ein.";

    /// <summary>Was unter dem Feld zum Aufschließen steht: der einzige Weg ohne Passwort.</summary>
    public const string ForgottenNote =
        "Passwort vergessen? Zurückholen lässt es sich nicht. „tirnanog secrets reset“ leert den Speicher; die Schlüssel trägst du danach neu ein.";

    public const string LockedTitle = "Der Schlüsselspeicher ist zu";

    public const string OpenTitle = "Schlüsselspeicher offen";

    /// <summary>Was der Dialog der Quelle sagt, wenn der Nutzer das Passwort nicht gegeben hat.</summary>
    public const string StoreNeeded = "Ohne offenen Schlüsselspeicher lässt sich der Schlüssel nicht speichern. Es wurde nichts geändert.";

    /// <summary>Der Stand am Feld, nachdem „Schlüssel entfernen" gedrückt ist und bevor der Dialog übernimmt.</summary>
    public const string PendingClear = "wird beim Übernehmen entfernt";

    public const string Mismatch = "Die beiden Eingaben stimmen nicht überein.";

    /// <summary>
    /// Der Stand des Schlüssels einer Quelle in einer Zeile: „gespeichert am 12.12.2026", „aus der Variable
    /// MAMMOUTH_API_KEY", „Speicher ist zu", „nicht lesbar – neu eintragen" oder „kein Schlüssel". Eine
    /// genannte Variable, die der Dienst nicht sieht, steht dabei (Vertrag 0009, N16).
    /// </summary>
    /// <param name="source">null: die Quelle wird gerade erst eingetragen.</param>
    /// <param name="zone">In welcher Zeit das Datum steht; null: die dieses Rechners.</param>
    public static string KeyState(ModelSource? source, TimeZoneInfo? zone = null) => source?.Key switch
    {
        SourceKeyOrigin.Store when source.KeyProblem is null => source.KeySetAt is { } at
            ? "gespeichert am " + TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : "gespeichert",
        SourceKeyOrigin.Store when source.KeyProblem == SecretRules.LockedProblem => "Speicher ist zu",
        SourceKeyOrigin.Store => "nicht lesbar – neu eintragen",
        SourceKeyOrigin.Variable when source.KeyProblem is null => $"aus der Variable {source.KeyVariable}",
        SourceKeyOrigin.Variable => $"aus der Variable {source.KeyVariable} – sie ist nicht gesetzt",
        _ => "kein Schlüssel",
    };

    /// <summary>
    /// Die Beschriftung des Feldes im Dialog der Quelle. Das Feld ist nie vorbelegt: liegt schon ein Schlüssel
    /// im Speicher, sagt sie, dass ein leeres Feld ihn nicht löscht.
    /// </summary>
    public static string KeyCaption(ModelSource? source) => HasStoredKey(source)
        ? "Schlüssel (leer lässt den gespeicherten, wie er ist)"
        : "Schlüssel (freiwillig)";

    /// <summary>
    /// Der Stand am Feld im Dialog der Quelle: was der Dienst zuletzt sagte, oder was der Dialog gleich daran
    /// ändert. Ein eingegebener Schlüssel geht vor „entfernen".
    /// </summary>
    /// <param name="entered">Im Feld steht etwas.</param>
    /// <param name="clear">„Schlüssel entfernen" ist gedrückt.</param>
    public static string DialogKeyState(ModelSource? source, bool entered, bool clear, TimeZoneInfo? zone = null) =>
        entered ? HasStoredKey(source) ? "der eingegebene ersetzt den gespeicherten" : "der eingegebene wird gespeichert"
        : clear ? PendingClear
        : KeyState(source, zone);

    /// <summary>true: an der Quelle liegt ein gespeicherter Schlüssel, lesbar oder nicht; nur dann gibt es „Schlüssel entfernen".</summary>
    public static bool HasStoredKey(ModelSource? source) => source?.Key == SourceKeyOrigin.Store;

    /// <summary>Was an einem eingegebenen Schlüssel nicht taugt; null, wenn das Feld leer ist oder der Wert hinausdarf.</summary>
    public static string? KeyProblem(string? entered)
    {
        if (string.IsNullOrEmpty(entered))
        {
            return null;
        }

        SecretRules.NormalizeKey(entered, out var problem);
        return problem;
    }

    /// <summary>„kein Schlüssel", „1 Schlüssel", „3 Schlüssel".</summary>
    public static string KeyCount(int keys) => keys <= 0
        ? "kein Schlüssel"
        : string.Create(CultureInfo.InvariantCulture, $"{keys} Schlüssel");

    /// <summary>Die Zeile über der Liste der Quellen; null, solange es keinen Speicher gibt oder der Stand unbekannt ist.</summary>
    public static StoreBand? Band(SecretStoreStatus? status) => status?.State switch
    {
        SecretStoreState.Locked => new StoreBand(
            LockedTitle,
            status.Keys == 0
                ? "Er ist leer; aufschließen musst du ihn erst, wenn du einen Schlüssel speicherst."
                : $"{KeyCount(status.Keys)} darin. Profile an diesen Quellen fragen beim Start nach dem Passwort.",
            Locked: true),
        SecretStoreState.Open => new StoreBand(
            OpenTitle,
            $"{KeyCount(status.Keys)} darin. Er bleibt offen, bis du ihn zuschließt oder der Dienst endet.",
            Locked: false),
        _ => null,
    };

    /// <summary>true: das Profil startet nur deshalb nicht, weil der Speicher zu ist; „Starten" fragt dann nach dem Passwort.</summary>
    public static bool WaitsForUnlock(Profile profile) => !profile.Startable && SecretRules.WaitsForUnlock(profile.Reason);

    /// <summary>true: das Profil lässt sich wählen und starten, gleich oder nach dem Aufschließen.</summary>
    public static bool CanStart(Profile profile) => profile.Startable || WaitsForUnlock(profile);

    /// <summary>Was an einem Profil steht, das am geschlossenen Speicher hängt, statt „nicht startbar".</summary>
    public const string StartAsks = "Schlüsselspeicher zu: Passwort beim Start";

    /// <summary>Derselbe Hinweis als Satz, auf der Seite des Profils.</summary>
    public const string StartAsksSentence =
        "Der Schlüsselspeicher ist zu: „Neue Sitzung“ fragt nach dem Passwort und startet dann.";

    /// <summary>Der Fenstertitel des Dialogs.</summary>
    public static string PromptTitle(SecretPrompt prompt) => prompt switch
    {
        SecretPrompt.Unlock => "Aufschließen",
        SecretPrompt.Change => "Passwort ändern",
        _ => "Passwort für den Schlüsselspeicher",
    };

    /// <summary>Der Knopf, der den Dialog abschließt.</summary>
    public static string PromptAction(SecretPrompt prompt) => prompt switch
    {
        SecretPrompt.Unlock => "Aufschließen",
        SecretPrompt.Change => "Passwort ändern",
        _ => "Speicher anlegen",
    };

    /// <summary>Der Satz über den Feldern: worum es geht.</summary>
    /// <param name="context">Wofür gerade aufgeschlossen wird, etwa das Profil, das starten soll; null ohne Anlass.</param>
    public static string PromptIntro(SecretPrompt prompt, string? context = null) => prompt switch
    {
        SecretPrompt.Unlock => (context is null ? string.Empty : context + " ")
            + "Der Schlüsselspeicher ist nach jedem Start des Dienstes zu. Mit dem Passwort schließt du ihn auf.",
        SecretPrompt.Change => "Mit dem neuen Passwort werden die gespeicherten Schlüssel neu verschlossen. Sie bleiben, wie sie sind.",
        _ => "Der Schlüsselspeicher verschließt die Schlüssel deiner Quellen mit einem Passwort, das nur du kennst. "
            + "Nach jedem Start des Dienstes schließt du ihn damit auf.",
    };

    /// <summary>Der Satz unter den Feldern.</summary>
    public static string PromptNote(SecretPrompt prompt) => prompt == SecretPrompt.Unlock ? ForgottenNote : PasswordNote;

    /// <summary>true: die Eingabe reicht, um sie zum Dienst zu schicken. Ob das Passwort stimmt, weiß nur er.</summary>
    public static bool PromptReady(SecretPrompt prompt, string current, string password, string repeat) => prompt switch
    {
        SecretPrompt.Unlock => password.Length > 0,
        SecretPrompt.Change => current.Length > 0 && NewPasswordProblem(password, repeat) is null,
        _ => NewPasswordProblem(password, repeat) is null,
    };

    /// <summary>
    /// Was der Dialog zur Eingabe sagt, bevor sie hinausgeht. Er mahnt erst, wenn auch die Wiederholung
    /// dasteht: wer noch tippt, hat nichts falsch gemacht.
    /// </summary>
    public static string? PromptProblem(SecretPrompt prompt, string password, string repeat) =>
        prompt == SecretPrompt.Unlock || repeat.Length == 0 ? null : NewPasswordProblem(password, repeat);

    /// <summary>Was an einem neuen Passwort nicht taugt: seine Form (Vertrag 0009, Regel 2) oder die Wiederholung.</summary>
    public static string? NewPasswordProblem(string password, string repeat) =>
        SecretRules.PasswordProblem(password) ?? (password == repeat ? null : Mismatch);
}
