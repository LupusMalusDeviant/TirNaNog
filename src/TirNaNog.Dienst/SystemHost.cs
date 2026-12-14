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

    /// <summary>Wie lange ein Aufruf darauf wartet, dass ein abgebrochenes Lesen wirklich aufgehört hat.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    private readonly OutputDrain _drain;
    private int _openReads;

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
    public int OpenReads => Volatile.Read(ref _openReads);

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

            // Die beiden Leser gehören diesem Aufruf: wer sie einmal angefasst hat, dem schließt Process sie
            // nicht mehr. Am Ende schließt er sie selbst oder gibt sie an den Abfluss.
            var outputReader = process.StandardOutput;
            var errorReader = process.StandardError;
            using var stop = new CancellationTokenSource();
            var output = Read(outputReader, stop.Token);
            var error = Read(errorReader, stop.Token);
            try
            {
                if (!process.WaitForExit(timeout))
                {
                    process.Kill(entireProcessTree: true);
                    return null;
                }

                // Der Prozess ist zu Ende, seine Ausgabe nicht unbedingt: ein Kindprozess, den er zurücklässt,
                // erbt sie und hält sie offen. Auf sie wartet der Dienst noch einmal so lange und dann nicht
                // mehr – eine Ausgabe, die nicht zu Ende gelesen ist, gibt er nicht heraus (Vertrag 0006, N35).
                if (!Task.WaitAll([output, error], timeout))
                {
                    return null;
                }

                return new CommandResult(output.Result.Length > 0 ? output.Result : error.Result, process.ExitCode);
            }
            finally
            {
                // Das Lesen dieses Aufrufs hört hier auf (N37): sonst hinge an jedem Befehl, dessen Kind die
                // Ausgabe offen hält, unter Windows je Leitung ein Faden, den der Dienst für alles andere
                // braucht – so lange, wie das Kind lebt.
                stop.Cancel();
                try
                {
                    Task.WaitAll([output, error], Settle);
                }
                catch (AggregateException)
                {
                    // Abgebrochen oder gescheitert: beides heißt, dass hier nicht mehr gelesen wird.
                }

                Release([(outputReader, output), (errorReader, error)]);
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            return null;
        }
    }

    /// <summary>
    /// Schließt, was zu Ende gelesen ist. Eine Ausgabe, deren Lesen abgebrochen wurde, hält noch jemand offen:
    /// sie geht an den Abfluss, der sie abseits weiterliest, damit das Kind nicht in eine Leitung ohne Leser
    /// schreibt.
    /// </summary>
    private void Release((StreamReader Reader, Task<string> Read)[] ends)
    {
        var open = new List<StreamReader>();
        foreach (var (reader, read) in ends)
        {
            if (read.IsCanceled)
            {
                open.Add(reader);
            }
            else
            {
                // Zu Ende gelesen oder gescheitert. Ließ sich das Lesen in der Frist nicht abbrechen, liest noch
                // ein Faden; dann schließt die Leitung, sobald er zurückkommt.
                reader.Dispose();
            }
        }

        if (open.Count > 0)
        {
            _drain.Take(open);
        }
    }

    /// <summary>Liest eine Ausgabe bis zu ihrem Ende oder bis zum Abbruch und zählt mit, solange gelesen wird.</summary>
    private Task<string> Read(StreamReader reader, CancellationToken stop)
    {
        Interlocked.Increment(ref _openReads);
        Task<string> read;
        try
        {
            read = reader.ReadToEndAsync(stop);
        }
        catch
        {
            Interlocked.Decrement(ref _openReads);
            throw;
        }

        _ = read.ContinueWith(
            static (_, host) => Interlocked.Decrement(ref ((SystemHost)host!)._openReads),
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return read;
    }
}
