using System.ComponentModel;
using System.Diagnostics;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Der wirkliche Rechner für die Adapter: PATH durchsuchen, Auskunftsbefehle ausführen.</summary>
public sealed class SystemHost : IHost
{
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
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeout))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            // Der Prozess ist zu Ende, seine Ausgabe nicht unbedingt: ein Kindprozess, den er zurücklässt, erbt sie
            // und hält sie offen. Auf sie wartet der Dienst noch einmal so lange und dann nicht mehr – eine
            // Ausgabe, die nicht zu Ende gelesen ist, gibt er nicht heraus (Vertrag 0006, N35).
            if (!Task.WaitAll([output, error], timeout))
            {
                return null;
            }

            return new CommandResult(output.Result.Length > 0 ? output.Result : error.Result, process.ExitCode);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            return null;
        }
    }
}
