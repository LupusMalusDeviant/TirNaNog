using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TirNaNog.Core;

/// <summary>
/// Der eine MCP-Eintrag, den jede CLI bekommen soll (Vertrag 0006, Regel 14): Name und Adresse des Gateways
/// und, wenn es einen Token braucht, der Name der Umgebungsvariable, in der er steht – nie der Token selbst.
/// </summary>
public sealed record McpTarget(string Name, string Url, string? TokenVariable = null);

/// <summary>Wie der Eintrag in einer CLI steht (Regel 17).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<McpState>))]
public enum McpState
{
    /// <summary>Es gibt einen Eintrag dieses Namens mit dieser Adresse.</summary>
    [JsonStringEnumMemberName("present")]
    Present,

    /// <summary>Der Name ist vergeben, die Adresse eine andere.</summary>
    [JsonStringEnumMemberName("differs")]
    Differs,

    [JsonStringEnumMemberName("absent")]
    Absent,

    /// <summary>Nicht gelesen, nicht lesbar oder nicht zu deuten; der Grund steht im Eintrag.</summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown,

    /// <summary>Die CLI kennt kein MCP.</summary>
    [JsonStringEnumMemberName("unsupported")]
    Unsupported,
}

/// <summary>Der Eintrag in einer CLI.</summary>
/// <param name="Command">Die Befehlszeile, die der Hub nach Freigabe ausführen würde; fehlt, wenn nichts zu tun ist.</param>
/// <param name="Manual">Die Befehlszeile, die der Nutzer selbst ausführen muss, weil ein Token darin stünde (Regel 16).</param>
/// <param name="Others">Die Namen der anderen MCP-Einträge dieser CLI – nur Namen.</param>
public sealed record McpEntry(
    string HarnessId,
    McpState State,
    IReadOnlyList<string>? Command,
    string? Manual,
    IReadOnlyList<string> Others,
    string? Problem = null);

public sealed record McpReport(McpTarget? Target, IReadOnlyList<McpEntry> Entries);

/// <summary>
/// Ein MCP-Eintrag, wie ein Lesebefehl ihn zeigt. Mehr als das behält der Hub von dessen Ausgabe nicht
/// (Regel 21): kein Kopf, keine Umgebung, keine Abfrage der Adresse.
/// </summary>
/// <param name="Url">Die Adresse ohne Abfrage; null, wenn der Befehl sie nicht nennt oder es keine gibt.</param>
public sealed record McpSeen(string Name, string? Url, bool Enabled = true);

/// <summary>Die Regeln des MCP-Abgleichs, die ohne Ein- und Ausgabe auskommen (Vertrag 0006, Regeln 14 bis 17).</summary>
public static partial class McpRules
{
    /// <summary>So heißt der Eintrag, wenn der Nutzer nichts anderes sagt (A4 a).</summary>
    public const string DefaultName = "mcpmcp";

    /// <summary>Steht in einem Befehl zum Selbstausführen an der Stelle des Tokens.</summary>
    public const string TokenPlaceholder = "<TOKEN>";

    public const int MaxNameLength = 32;

    /// <summary>Kleinbuchstaben, Ziffern, <c>-</c> und <c>_</c>; höchstens 32 Zeichen (Regel 15).</summary>
    public static bool ValidName(string name) => name.Length is > 0 and <= MaxNameLength && NamePattern().IsMatch(name);

    /// <summary>Großbuchstaben, Ziffern und <c>_</c>, nicht mit einer Ziffer vorn; keine Schlüsselvariable des Abo-Schutzes.</summary>
    public static bool ValidVariable(string name) =>
        VariablePattern().IsMatch(name) && !SubscriptionGuard.KeyVariables.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Was an einem Eintrag nicht taugt: Feld und Grund; null, wenn er taugt.</summary>
    public static (string Field, string Reason)? Problem(McpTarget target)
    {
        if (!ValidName(target.Name))
        {
            return ("name", "Der Name braucht Kleinbuchstaben, Ziffern, „-“ oder „_“ und höchstens 32 Zeichen.");
        }

        if (!Uri.TryCreate(target.Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.Host.Length == 0)
        {
            return ("url", "Die Adresse muss mit http:// oder https:// beginnen.");
        }

        // In Benutzerangabe, Abfrage und Fragment könnte ein Token stecken; der Hub nimmt sie deshalb nicht an.
        if (uri.UserInfo.Length > 0 || target.Url.Contains('@'))
        {
            return ("url", "Die Adresse darf keine Benutzerangabe tragen.");
        }

        if (target.Url.Contains('?') || target.Url.Contains('#'))
        {
            return ("url", "Die Adresse darf weder eine Abfrage („?…“) noch ein Fragment („#…“) tragen.");
        }

        if (target.Url.Any(char.IsWhiteSpace) || target.Url.Contains('"') || target.Url.Contains('%'))
        {
            return ("url", "Die Adresse darf weder Leerraum noch Anführungszeichen noch „%“ enthalten.");
        }

        if (target.TokenVariable is { } variable && !ValidVariable(variable))
        {
            return SubscriptionGuard.KeyVariables.Contains(variable, StringComparer.OrdinalIgnoreCase)
                ? ("tokenVariable", $"{variable} ist eine Schlüsselvariable des Abo-Schutzes und taugt hier nicht.")
                : ("tokenVariable", "Der Name der Variable braucht Großbuchstaben, Ziffern oder „_“.");
        }

        return null;
    }

    /// <summary>
    /// Eine gelesene Adresse, wie der Hub sie behalten darf: ohne Benutzerangabe, Abfrage und Fragment.
    /// null, wenn sie keine http-Adresse ist.
    /// </summary>
    public static string? Shown(string? url)
    {
        if (url is null
            || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        var port = uri.IsDefaultPort ? string.Empty : $":{uri.Port}";
        return $"{uri.Scheme}://{uri.Host}{port}{uri.AbsolutePath}";
    }

    /// <summary>Zeigen beide auf dasselbe? Groß und klein im Rechnernamen und ein Schrägstrich am Ende zählen nicht.</summary>
    public static bool SameAddress(string? one, string? other) =>
        Shown(one) is { } a && Shown(other) is { } b
        && string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.Ordinal);

    /// <summary>Der Zustand aus dem, was der Lesebefehl gezeigt hat (Regel 17).</summary>
    public static McpState Decide(McpTarget target, IReadOnlyList<McpSeen> seen) =>
        seen.FirstOrDefault(entry => entry.Name == target.Name) is not { } own ? McpState.Absent
        : SameAddress(own.Url, target.Url) ? McpState.Present
        : McpState.Differs;

    /// <summary>Die Namen der anderen Einträge (A6 a): der Hub nennt sie nur.</summary>
    public static IReadOnlyList<string> Others(string? ownName, IReadOnlyList<McpSeen> seen) =>
        [.. seen.Select(entry => entry.Name).Where(name => name != ownName).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    public static string Label(McpState state) => state switch
    {
        McpState.Present => "eingetragen",
        McpState.Differs => "anders eingetragen",
        McpState.Absent => "fehlt",
        McpState.Unsupported => "kennt kein MCP",
        _ => "unbekannt",
    };

    /// <summary>
    /// Eine Befehlszeile zum Lesen und Kopieren. Was Leerraum oder ein Sonderzeichen trägt, steht in einfachen
    /// Anführungszeichen: so nimmt PowerShell es wörtlich, auch <c>${VAR}</c>.
    /// </summary>
    public static string Line(IReadOnlyList<string> command) =>
        string.Join(' ', command.Select(part => PlainPattern().IsMatch(part) ? part : $"'{part.Replace("'", "''")}'"));

    [GeneratedRegex("^[a-z0-9_-]+$")]
    private static partial Regex NamePattern();

    [GeneratedRegex("^[A-Z_][A-Z0-9_]*$")]
    private static partial Regex VariablePattern();

    [GeneratedRegex(@"^[A-Za-z0-9_./:=@\\-]+$")]
    private static partial Regex PlainPattern();
}
