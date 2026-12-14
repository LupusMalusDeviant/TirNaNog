namespace TirNaNog.Dienst;

/// <summary>
/// Die beiden Ausgaben eines Kindprozesses, solange ein Aufruf auf sie wartet (Vertrag 0006, N35 und N37;
/// Vertrag 0004, N48). Der Aufruf liest sie bis zu ihrem Ende oder bis er aufgibt; mit <see cref="Dispose"/>
/// hört sein Lesen auf. Was zu Ende gelesen ist, wird dabei geschlossen. Was noch jemand offen hält – ein
/// Kind, das der Prozess zurückgelassen hat –, geht an den Abfluss, der es abseits weiterliest.
/// </summary>
internal sealed class ChildOutput : IDisposable
{
    /// <summary>Wie lange ein Aufruf darauf wartet, dass ein abgebrochenes Lesen wirklich aufgehört hat.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

    private readonly OutputDrain _drain;
    private readonly CancellationTokenSource _stop = new();
    private readonly StreamReader _outputReader;
    private readonly StreamReader _errorReader;
    private readonly Task<string> _output;
    private readonly Task<string> _error;

    /// <summary>
    /// Die beiden Leser gehören von hier an diesem Aufruf: wer sie einmal angefasst hat, dem schließt
    /// <see cref="System.Diagnostics.Process"/> sie nicht mehr.
    /// </summary>
    public ChildOutput(OutputDrain drain, StreamReader output, StreamReader error)
    {
        _drain = drain;
        _outputReader = output;
        _errorReader = error;
        _output = Read(output);
        _error = Read(error);
    }

    /// <summary>Die Standardausgabe; erst lesen, wenn <see cref="Wait"/> wahr geliefert hat.</summary>
    public string Output => _output.Result;

    /// <summary>Die Fehlerausgabe; erst lesen, wenn <see cref="Wait"/> wahr geliefert hat.</summary>
    public string Error => _error.Result;

    /// <summary>Wartet, bis beide Ausgaben zu Ende gelesen sind; falsch, wenn sie es nach der Frist nicht sind.</summary>
    public bool Wait(TimeSpan limit) => Task.WaitAll([_output, _error], limit);

    public void Dispose()
    {
        // Das Lesen dieses Aufrufs hört hier auf (N37): sonst hinge an jedem Befehl, dessen Kind die Ausgabe
        // offen hält, unter Windows je Leitung ein Faden, den der Dienst für alles andere braucht – so lange,
        // wie das Kind lebt.
        _stop.Cancel();
        try
        {
            Task.WaitAll([_output, _error], Settle);
        }
        catch (AggregateException)
        {
            // Abgebrochen oder gescheitert: beides heißt, dass hier nicht mehr gelesen wird.
        }

        var open = new List<StreamReader>();
        foreach (var (reader, read) in new[] { (_outputReader, _output), (_errorReader, _error) })
        {
            if (read.IsCanceled)
            {
                // Diese Ausgabe hält noch jemand offen. Der Abfluss liest sie abseits weiter, damit das Kind
                // nicht in eine Leitung ohne Leser schreibt.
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

        _stop.Dispose();
    }

    /// <summary>Liest eine Ausgabe bis zu ihrem Ende oder bis zum Abbruch; der Abfluss zählt mit, solange gelesen wird.</summary>
    private Task<string> Read(StreamReader reader)
    {
        _drain.Began();
        Task<string> read;
        try
        {
            read = reader.ReadToEndAsync(_stop.Token);
        }
        catch
        {
            _drain.Finished();
            throw;
        }

        _ = read.ContinueWith(
            static (_, drain) => ((OutputDrain)drain!).Finished(),
            _drain,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return read;
    }
}
