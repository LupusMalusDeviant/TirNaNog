using System.ComponentModel;
using System.Diagnostics;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Der wirkliche Rechner für die Adapter: PATH durchsuchen, Auskunftsbefehle ausführen.</summary>
public sealed class SystemHost : IHost
{
    /// <summary>
    /// Für so viele Befehle zugleich liest der Rechnerzugang weiter, was ihre zurückgelassenen Kinder schreiben
    /// (Vertrag 0006, N37). Darüber schließt er die Leitungen des ältesten.
    /// </summary>
    public const int LeftoverLimit = 16;

    private readonly OutputDrain _drain;

    public SystemHost()
        : this(LeftoverLimit)
    {
    }

    /// <param name="leftoverLimit">Die Grenze, wenn sie nicht <see cref="LeftoverLimit"/> sein soll.</param>
    public SystemHost(int leftoverLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(leftoverLimit);
        _drain = new OutputDrain(leftoverLimit);
    }

    /// <summary>
    /// Wie viele Leseaufträge noch an den Fäden hängen, die der Dienst für alles andere braucht. Zwischen zwei
    /// Aufrufen sind es null, auch wenn ein Kind eines Befehls dessen Ausgabe noch offen hält (Plan 0006,
    /// Schritt 24).
    /// </summary>
    public int OpenReads => _drain.Pending;

    /// <summary>
    /// Wie viele Leitungen gerade abseits weitergelesen werden, weil ein zurückgelassenes Kind sie offen hält:
    /// je Befehl eine oder zwei, und zusammen nie mehr, als die Grenze an Befehlen zulässt.
    /// </summary>
    public int LeftoverReads => _drain.Reads;

    public string? Resolve(string program) =>
        CommandLine.Resolve(program, GetVariable("PATH"), GetVariable("PATHEXT"));

    public string? GetVariable(string name) => Environment.GetEnvironmentVariable(name);

    public string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout) =>
        Run(path, arguments, timeout)?.Output;

    public CommandResult? Run(string path, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        var start = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        // Skripte laufen über ihren Interpreter, wie im Pseudo-Terminal auch.
        if (CommandLine.IsBatch(path))
        {
            // cmd.exe liest seine Zeile nach eigenen Regeln; die Zeile baut dieselbe Stelle wie für Sitzungen.
            // Ein Argument, das sich so nicht wörtlich übergeben lässt, startet nichts.
            start.FileName = "cmd.exe";
            try
            {
                start.Arguments = CommandLine.BatchArguments(path, arguments);
            }
            catch (PtyStartException)
            {
                return null;
            }
        }
        else
        {
            if (Path.GetExtension(path).Equals(".ps1", StringComparison.OrdinalIgnoreCase))
            {
                start.FileName = "powershell.exe";
                start.ArgumentList.Add("-NoLogo");
                start.ArgumentList.Add("-ExecutionPolicy");
                start.ArgumentList.Add("Bypass");
                start.ArgumentList.Add("-File");
                start.ArgumentList.Add(path);
            }
            else
            {
                start.FileName = path;
            }

            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }
        }

        // Auch ein Auskunftsbefehl bekommt keine Schlüsselvariable: mit ihr spräche die CLI unter einem
        // API-Schlüssel statt unter ihrer eigenen Anmeldung (Vertrag 0005, Regel 5).
        foreach (var name in SubscriptionGuard.KeyVariables)
        {
            start.Environment.Remove(name);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            process.StandardInput.Close();

            // Mit dem Ende des Aufrufs hört sein Lesen auf; was ein Kind noch offen hält, liest der Abfluss
            // abseits weiter (N37).
            using var reads = _drain.Follow(process.StandardOutput, process.StandardError);
            if (!process.WaitForExit(timeout))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            // Der Prozess ist zu Ende, seine Ausgabe nicht unbedingt: ein Kindprozess, den er zurücklässt,
            // erbt sie und hält sie offen. Auf sie wartet der Dienst noch einmal so lange und dann nicht
            // mehr – eine Ausgabe, die nicht zu Ende gelesen ist, gibt er nicht heraus (Vertrag 0006, N35).
            // Womit der Befehl geendet hat, weiß er aber, und das sagt er (N38).
            if (!reads.Wait(timeout))
            {
                return new CommandResult(null, process.ExitCode);
            }

            return new CommandResult(reads.Output.Length > 0 ? reads.Output : reads.Error, process.ExitCode);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            return null;
        }
    }
}
