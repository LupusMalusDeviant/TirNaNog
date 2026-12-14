using TirNaNog.Dienst;
using TirNaNog.Protocol;

namespace TirNaNog;

/// <summary>
/// Was ein Befehl von seiner Umgebung braucht: Pipe, Ordner, Standardeingabe, Variablen und den Weg, den
/// Dienst zu starten. Im Programm kommt das vom Rechner, in Tests von der Vorrichtung.
/// </summary>
internal sealed record CliHost
{
    public required string PipeName { get; init; }

    public required string DataDir { get; init; }

    /// <summary>Der Ordner, in dem der Befehl aufgerufen wurde.</summary>
    public required string Cwd { get; init; }

    public TextReader Input { get; init; } = TextReader.Null;

    /// <summary>Nur dann wird die Standardeingabe gelesen; an einer Tastatur würde das Lesen hängen.</summary>
    public bool InputRedirected { get; init; }

    /// <summary>
    /// Fragt am Terminal nach einem Schlüssel oder Passwort, ohne die Eingabe anzuzeigen (Vertrag 0009):
    /// bekommt die Frage, liefert die Eingabe oder null, wenn der Nutzer abbricht. Fehlt das, gibt es kein
    /// Terminal; dann liest der Befehl eine Zeile von der Standardeingabe.
    /// </summary>
    public Func<string, string?>? ReadHidden { get; init; }

    public Func<string, string?> GetVariable { get; init; } = _ => null;

    /// <summary>Die Uhr für Altersangaben („5 min"); im Test die des Dienstes aus der Vorrichtung.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Startet den Dienst abgekoppelt. Fehlt das, meldet ein Befehl den fehlenden Dienst nur.</summary>
    public Action? StartService { get; init; }

    public Func<HubOptions, string, Hub> OpenHub { get; init; } = Hub.OpenDefault;

    /// <summary>Beendet <c>serve</c>; im Programm sind das Strg+C und das Schließen der Sitzung.</summary>
    public CancellationToken Stop { get; init; }

    /// <summary>
    /// Die Frist der Befehle, die eine CLI als Hook ruft (<c>signal</c>, <c>statusline</c>), wenn sie nicht die
    /// des Befehls sein soll. Das Programm setzt sie nie: dort gelten die Fristen der Verträge 0003 und 0005.
    /// Tests geben damit dem Dienst ihrer Vorrichtung Zeit, wo nicht die Frist selbst geprüft wird.
    /// </summary>
    public TimeSpan? HookBudget { get; init; }

    /// <summary>Der Rechner, wie er ist. Die Standardeingabe reicht das Programm herein.</summary>
    public static CliHost System(TextReader input, bool inputRedirected)
    {
        var options = HubOptions.Default();
        return new CliHost
        {
            PipeName = options.PipeName,
            DataDir = options.DataDir,
            Cwd = Environment.CurrentDirectory,
            Input = input,
            InputRedirected = inputRedirected,
            ReadHidden = inputRedirected ? null : HiddenInput.Read,
            GetVariable = Environment.GetEnvironmentVariable,
            StartService = Environment.ProcessPath is { } self ? () => HubLauncher.StartDetached(self) : null,
        };
    }
}
