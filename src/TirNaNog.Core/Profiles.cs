using System.Collections.ObjectModel;

namespace TirNaNog.Core;

/// <summary>
/// Regeln für Profile ohne Ein- und Ausgabe (Vertrag 0004, Regeln 19 und 22 bis 24). Was hier abgelehnt
/// wird, kommt nie in die Ablage und damit nie in den Start einer Sitzung.
/// </summary>
public static class ProfileRules
{
    public const int MaxNameLength = 60;

    public const int MaxModelLength = 200;

    public const int MaxArguments = 64;

    public const int MaxVariables = 64;

    /// <summary>Längster Text eines Arguments oder eines Variablenwerts.</summary>
    public const int MaxTextLength = 2000;

    /// <summary>
    /// Was in einer Antwort an der Stelle eines Wertes steht, den der Dienst nicht herausgibt: der Wert hinter
    /// einem Schalter für Zugangsdaten in den Argumenten eines gespeicherten Profils (Vertrag 0004, N46).
    /// </summary>
    public const string Redacted = "***";

    /// <summary>Die leere Umgebung; ein gemeinsames Exemplar, damit zwei Profile ohne Umgebung gleich sind.</summary>
    public static IReadOnlyDictionary<string, string?> NoEnvironment { get; } =
        ReadOnlyDictionary<string, string?>.Empty;

    /// <summary>
    /// Schalter, mit denen eine CLI nicht mehr fragt, bevor sie etwas tut (Regel 22). Dazu zählt jeder
    /// Schalter, der mit <see cref="DangerousPrefix"/> beginnt.
    /// </summary>
    public static IReadOnlyList<string> ConsentSwitches { get; } =
        ["--allow-dangerously-skip-permissions", "--yolo", "--auto"];

    /// <summary>So beginnen bei allen vier CLIs die Schalter, die Rückfragen oder Schutz abschalten.</summary>
    public const string DangerousPrefix = "--dangerously-";

    /// <summary>Schalter, die erst mit diesem Wert die Zustimmung überspringen.</summary>
    public static IReadOnlyList<(string Switch, string Value)> ConsentValues { get; } =
    [
        ("--permission-mode", "bypassPermissions"),
        ("--ask-for-approval", "never"),
        ("-a", "never"),
    ];

    /// <summary>
    /// Schalter, mit denen eine CLI ihre Konfiguration für den Start bekommt (Vertrag 0004, F2 a). Darüber
    /// ließe sich abschalten, wann sie fragt (<c>-c approval_policy="never"</c>), oder die Bindung an die
    /// Quelle umlenken; der Adapter setzt sie selbst. <c>-c</c> heißt bei Claude Code „letzte Unterhaltung
    /// fortsetzen": auch das gehört nicht in ein Profil, das Fortsetzen macht der Hub.
    /// </summary>
    public static IReadOnlyList<string> ConfigSwitches { get; } = ["-c", "--config", "--settings"];

    /// <summary>Schalter, die einen Anfangstext mitgeben; der ginge ohne Tastendruck als Zug ab.</summary>
    public static IReadOnlyList<string> PromptSwitches { get; } = ["-i", "--prompt-interactive"];

    /// <summary>Das Modell steht im Feld <c>model</c> des Profils, nicht in seinen Argumenten (Regel 24).</summary>
    public static IReadOnlyList<string> ModelSwitches { get; } = ["-m", "--model"];

    /// <summary>Endungen von Variablennamen, hinter denen Zugangsdaten stehen (Regel 23).</summary>
    public static IReadOnlyList<string> SecretEndings { get; } = ["KEY", "TOKEN", "SECRET", "PASSWORD", "PASSWD"];

    /// <summary>Die Variablen, die der Hub jeder Sitzung selbst setzt, beginnen so.</summary>
    public const string HubPrefix = "TIRNANOG_";

    /// <summary>Die Kennung eines Profils aus seinem Namen.</summary>
    public static string Slug(string name) => ProjectRules.Squeeze(name, 40) is { Length: > 0 } slug ? slug : "profil";

    /// <summary>
    /// Worüber ein Profil läuft (Regel 19): ohne Quelle das Abo der CLI, bei der Shell nichts; mit Quelle
    /// dieser Rechner oder, wenn die Quelle das Modell ins Netz weiterreicht, das Netz (E4). Eine CLI, die zu
    /// keinem Anbieter mit Abo gehört (<paramref name="ownLogin"/>: jede beschriebene und OpenCode), läuft ohne
    /// Quelle über ihre eigene Anmeldung, und die kennt der Hub nicht (Vertrag 0008, Regel 6; Vertrag 0004,
    /// N44): „Abo" heißen nur Claude Code, Codex und AGY.
    /// </summary>
    public static Billing BillingOf(bool shell, bool hasSource, bool remoteModel, bool ownLogin = false)
    {
        if (hasSource)
        {
            return remoteModel ? Billing.Remote : Billing.Local;
        }

        if (shell)
        {
            return Billing.Local;
        }

        return ownLogin ? Billing.Unknown : Billing.Subscription;
    }

    /// <summary>Prüft den Namen eines Modells; liefert den Grund, warum er nicht taugt, sonst null.</summary>
    public static string? ModelProblem(string model)
    {
        if (model.Length > MaxModelLength)
        {
            return $"Der Name des Modells ist länger als {MaxModelLength} Zeichen.";
        }

        // Der Name wird ein Argument der CLI: mit einem Strich vorn läse sie ihn als Schalter.
        if (model.StartsWith('-'))
        {
            return "Der Name eines Modells beginnt nicht mit einem Strich.";
        }

        return model.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
            ? "Der Name eines Modells enthält keine Leerzeichen und keine Steuerzeichen."
            : null;
    }

    /// <summary>
    /// Prüft die Argumente eines Profils (Regel 22): kein Headless-Schalter und kein Headless-Unterbefehl,
    /// kein Schalter, der die Zustimmung überspringt, keine Konfiguration, kein Anfangstext und kein Modell. Liefert den Grund
    /// für das erste Argument, das nicht geht, sonst null.
    /// </summary>
    public static string? ArgumentProblem(IReadOnlyList<string> arguments)
    {
        if (arguments.Count > MaxArguments)
        {
            return $"Mehr als {MaxArguments} Argumente.";
        }

        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            if (string.IsNullOrWhiteSpace(argument))
            {
                return "Ein Argument ist leer.";
            }

            if (argument.Length > MaxTextLength || argument.Any(char.IsControl))
            {
                return $"Ein Argument ist länger als {MaxTextLength} Zeichen oder enthält Steuerzeichen.";
            }

            if (!argument.StartsWith('-'))
            {
                if (SubscriptionGuard.HeadlessCommands.Contains(argument, StringComparer.Ordinal))
                {
                    return $"{argument} startet die CLI ohne Terminal. Tír na nÓg tippt, es ruft nicht auf.";
                }

                // Ein Wert gehört zu dem Schalter direkt davor; alles andere läse die CLI als Anfangstext.
                if (i == 0 || !arguments[i - 1].StartsWith('-') || arguments[i - 1].Contains('='))
                {
                    return $"„{Clip(argument)}“ steht ohne Schalter davor: die CLI nähme es als Anfangstext und "
                        + "schickte ohne Tastendruck einen Zug ab.";
                }

                continue;
            }

            var (name, value) = Split(argument, i + 1 < arguments.Count ? arguments[i + 1] : null);

            if (SubscriptionGuard.HeadlessSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} startet die CLI ohne Terminal. Tír na nÓg tippt, es ruft nicht auf.";
            }

            if (PromptSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} gibt einen Anfangstext mit; der ginge ohne Tastendruck als Zug ab.";
            }

            if (name.StartsWith(DangerousPrefix, StringComparison.Ordinal)
                || ConsentSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} überspringt deine Zustimmung. Das geht in keinem Profil.";
            }

            if (value is not null && ConsentValues.Any(c => c.Switch == name && c.Value == value))
            {
                return $"{name} {value} überspringt deine Zustimmung. Das geht in keinem Profil.";
            }

            if (ConfigSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} reicht der CLI eine Konfiguration durch; damit ließe sich abschalten, wann sie fragt. "
                    + "Die Konfiguration für den Start setzt der Hub selbst.";
            }

            if (ModelSwitches.Contains(name, StringComparer.Ordinal))
            {
                return $"{name} gehört nicht in die Argumente: das Modell steht im Feld „Modell“.";
            }

            // Wie bei der Umgebung (Regel 23): der Hub speichert keine Zugangsdaten im Profil. Nur der Name
            // des Schalters steht in der Meldung, nie sein Wert.
            if (SourceRules.FindSecretArgument([argument]) is { } secret)
            {
                return $"{secret} sieht nach Zugangsdaten aus. Der Hub speichert keine im Profil; "
                    + "der Schlüssel einer Quelle gehört in den Schlüsselspeicher.";
            }
        }

        return null;
    }

    /// <summary>
    /// Der Name eines Schalters und sein Wert. Der Name endet am Gleichheitszeichen oder am ersten Leerraum
    /// (<see cref="SourceRules.SwitchEnd"/>); der Wert steht dahinter oder im nächsten Argument. Eine Meldung
    /// nennt so nie mit, was jemand hinter einen Schalter in dieselbe Zeile geschrieben hat.
    /// </summary>
    public static (string Name, string? Value) Split(string argument, string? next)
    {
        var cut = SourceRules.SwitchEnd(argument);
        if (cut == argument.Length)
        {
            return (argument, next);
        }

        var value = argument[(cut + 1)..];
        return (argument[..cut], argument[cut] == '=' ? value : value.Trim());
    }

    /// <summary>
    /// Die Argumente eines Profils, wie der Dienst sie herausgibt (Vertrag 0004, N46): der Wert hinter einem
    /// Schalter für Zugangsdaten ist durch <see cref="Redacted"/> ersetzt – im selben Argument hinter dem
    /// Gleichheitszeichen oder dem Leerraum, sonst das ganze nächste Argument. Der Schalter selbst bleibt
    /// stehen, damit der Nutzer sieht, was er entfernen muss. Ohne solchen Schalter kommt dieselbe Liste zurück.
    /// </summary>
    public static IReadOnlyList<string> Redact(IReadOnlyList<string> arguments)
    {
        List<string>? shown = null;

        // Ob das Argument davor ein Schalter für Zugangsdaten ohne eigenen Wert war. Entschieden wird das an
        // der Liste, wie sie gespeichert ist – nicht an dem, was schon ersetzt wurde.
        var afterSwitch = false;
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            var name = SourceRules.FindSecretArgument([argument]);
            var isValue = afterSwitch;
            afterSwitch = name is not null && name.Length == argument.Length;
            if (isValue)
            {
                // Auch ein Wert, der mit einem Strich beginnt, ist ein Wert. Sieht er selbst aus wie ein
                // Schalter für Zugangsdaten, gilt zusätzlich das Argument dahinter als dessen Wert.
                shown ??= [.. arguments.Take(i)];
                shown.Add(Redacted);
                continue;
            }

            if (name is null)
            {
                shown?.Add(argument);
                continue;
            }

            shown ??= [.. arguments.Take(i)];
            shown.Add(name.Length < argument.Length ? name + argument[name.Length] + Redacted : argument);
        }

        return shown ?? arguments;
    }

    /// <summary>
    /// Die Umgebung eines Profils, wie der Dienst sie herausgibt (Vertrag 0004, N47): der Wert einer Variable,
    /// deren Name nach Zugangsdaten aussieht (<see cref="IsSecretName"/>), ist durch <see cref="Redacted"/>
    /// ersetzt. Der Name bleibt stehen, damit der Nutzer sieht, was er entfernen muss; ein Eintrag ohne Wert
    /// („entfernen“) bleibt, wie er ist. Ohne solche Variable kommt dieselbe Umgebung zurück.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> RedactEnvironment(IReadOnlyDictionary<string, string?> environment)
    {
        if (!environment.Any(variable => variable.Value is not null && IsSecretName(variable.Key)))
        {
            return environment;
        }

        var shown = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in environment)
        {
            shown[name] = value is not null && IsSecretName(name) ? Redacted : value;
        }

        return shown;
    }

    /// <summary>
    /// Prüft die Umgebung eines Profils (Regel 23): keine Zugangsdaten, keine Variable des Hubs, keine, die
    /// eine CLI auf einen anderen Anbieter oder Endpunkt umstellt. Entfernen (null) ist bei den ersten und
    /// den letzten erlaubt. Liefert den Grund für die erste Variable, die nicht geht, sonst null.
    /// </summary>
    public static string? EnvironmentProblem(IReadOnlyDictionary<string, string?> environment)
    {
        if (environment.Count > MaxVariables)
        {
            return $"Mehr als {MaxVariables} Variablen.";
        }

        foreach (var (name, value) in environment)
        {
            if (!IsVariableName(name))
            {
                return $"„{Clip(name)}“ ist kein Name einer Variablen: Buchstaben, Ziffern und Unterstrich, vorn keine Ziffer.";
            }

            if (name.StartsWith(HubPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return $"{name} setzt der Hub selbst; ein Profil darf sie weder setzen noch entfernen.";
            }

            if (value is null)
            {
                continue;
            }

            if (value.Length > MaxTextLength || value.Any(char.IsControl))
            {
                return $"Der Wert von {name} ist länger als {MaxTextLength} Zeichen oder enthält Steuerzeichen.";
            }

            if (IsSecretName(name))
            {
                return $"{name} sieht nach Zugangsdaten aus. Der Hub speichert keine; entfernen darf ein Profil sie.";
            }

            if (IsRoutingName(name))
            {
                return $"{name} stellt die CLI auf einen anderen Anbieter oder Endpunkt um. Dafür wählt das Profil eine Quelle.";
            }
        }

        return null;
    }

    /// <summary>Schlüsselvariable, oder ein Name, der auf KEY, TOKEN, SECRET, PASSWORD oder PASSWD endet.</summary>
    public static bool IsSecretName(string name) =>
        SubscriptionGuard.KeyVariables.Contains(name, StringComparer.OrdinalIgnoreCase)
        || SecretEndings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Variablen, mit denen eine CLI still woanders hin spräche als angezeigt: eine andere Adresse
    /// (<c>…_BASE_URL</c>, <c>…_API_BASE</c>), ein anderer Anbieter (<c>CLAUDE_CODE_USE_…</c>,
    /// <c>GOOGLE_GENAI_USE_…</c>) oder eine ganze Konfiguration (<c>OPENCODE_CONFIG…</c>).
    /// </summary>
    public static bool IsRoutingName(string name) =>
        name.EndsWith("_BASE_URL", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("_API_BASE", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("CLAUDE_CODE_USE_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("GOOGLE_GENAI_USE_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("OPENCODE_CONFIG", StringComparison.OrdinalIgnoreCase);

    private static bool IsVariableName(string name) =>
        name.Length is > 0 and <= 120
        && !char.IsAsciiDigit(name[0])
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static string Clip(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
