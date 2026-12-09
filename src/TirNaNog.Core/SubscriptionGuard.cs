namespace TirNaNog.Core;

/// <summary>
/// Der Abo-Schutz aus ADR 0001: keine API-Schlüssel in Abo-Sitzungen, keine Headless-Aufrufe für Modell-Arbeit.
/// </summary>
public static class SubscriptionGuard
{
    /// <summary>Variablen, mit denen eine CLI still auf API-Abrechnung umstellen würde.</summary>
    public static IReadOnlyList<string> KeyVariables { get; } =
        ["ANTHROPIC_API_KEY", "OPENAI_API_KEY", "GEMINI_API_KEY", "GOOGLE_API_KEY"];

    /// <summary>
    /// Schalter, die eine CLI ohne Terminal laufen lassen oder ohne Tastendruck einen Zug abschicken; an
    /// jeder Stelle der Argumente verboten, auch in der Form <c>--schalter=wert</c> (Vertrag 0003, B4).
    /// </summary>
    public static IReadOnlyList<string> HeadlessSwitches { get; } = ["-p", "--print", "--prompt"];

    /// <summary>Unterbefehle für den Headless-Betrieb; als erstes Argument verboten (Vertrag 0003, B4).</summary>
    public static IReadOnlyList<string> HeadlessCommands { get; } =
        ["exec", "e", "run", "review", "acp", "serve", "api", "queue", "app-server", "exec-server", "mini"];

    /// <summary>
    /// Trägt für Abo-Profile jede Schlüsselvariable als "entfernen" (null) ein und nennt die tatsächlich
    /// gesetzten. Lokale Profile bleiben unberührt.
    /// </summary>
    public static IReadOnlyList<string> Scrub(
        Billing billing, IDictionary<string, string?> environment, Func<string, string?> current)
    {
        var removed = new List<string>();
        if (billing != Billing.Subscription)
        {
            return removed;
        }

        foreach (var name in KeyVariables)
        {
            var set = environment.TryGetValue(name, out var planned) ? planned : current(name);
            if (!string.IsNullOrEmpty(set))
            {
                removed.Add(name);
            }

            environment[name] = null;
        }

        return removed;
    }

    /// <summary>Liefert den ersten Headless-Schalter in den Argumenten, sonst null.</summary>
    public static string? FindHeadlessSwitch(IReadOnlyList<string> arguments)
    {
        if (arguments.Count > 0 && HeadlessCommands.Contains(arguments[0], StringComparer.Ordinal))
        {
            return arguments[0];
        }

        foreach (var argument in arguments)
        {
            foreach (var forbidden in HeadlessSwitches)
            {
                if (argument.Equals(forbidden, StringComparison.Ordinal)
                    || (argument.Length > forbidden.Length
                        && argument[forbidden.Length] == '='
                        && argument.StartsWith(forbidden, StringComparison.Ordinal)))
                {
                    return forbidden;
                }
            }
        }

        return null;
    }
}
