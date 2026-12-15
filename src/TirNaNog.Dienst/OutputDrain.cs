using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TirNaNog.Dienst;

/// <summary>
/// Liest weiter, was die zurückgelassenen Kinder eines Befehls in dessen Ausgabe schreiben, und wirft es weg
/// (Vertrag 0006, N37). Solange jemand liest, merkt das Kind nichts; schlösse der Dienst sein Ende, träfe das
/// nächste Schreiben des Kindes eine Leitung ohne Leser. Gelesen wird abseits der Fäden, die der Dienst für
/// alles andere braucht: unter Windows auf einem eigenen Faden je Leitung, sonst ohne Faden. Mehr als
/// <paramref name="limit"/> Befehle zugleich bedient der Abfluss nicht – darüber schließt er die Leitungen des
/// ältesten.
/// </summary>
internal sealed partial class OutputDrain(int limit)
{
    /// <summary>
    /// So lange wartet ein Aufruf höchstens darauf, dass die Leser enden, die er verdrängt – auf alle
    /// zusammen, nicht auf jeden für sich (Vertrag 0006, N37 g).
    /// </summary>
    private const int ClosingMilliseconds = 2000;

    private readonly Lock _gate = new();

    /// <summary>Wer sie hält, verdrängt gerade; immer nur ein Aufruf zugleich (Vertrag 0006, N37 h).</summary>
    private readonly Lock _turn = new();
    private readonly LinkedList<Leftover> _leftovers = [];

    /// <summary>Verdrängte Befehle, deren Leser in der Frist nicht endeten: sie lesen noch und belegen ihren Platz.</summary>
    private readonly List<Leftover> _unstopped = [];
    private int _reads;
    private int _pending;

    /// <summary>Wie viele Leitungen der Abfluss gerade liest.</summary>
    public int Reads => Volatile.Read(ref _reads);

    /// <summary>
    /// Wie viele Leseaufträge von Aufrufen noch an den Fäden hängen, die der Dienst für alles andere braucht.
    /// Zwischen zwei Aufrufen sind es null, auch wenn ein Kind die Ausgabe noch offen hält.
    /// </summary>
    public int Pending => Volatile.Read(ref _pending);

    /// <summary>Liest die beiden Ausgaben eines Kindprozesses für einen Aufruf; mit dem Ende des Aufrufs schließen.</summary>
    public ChildOutput Follow(StreamReader output, StreamReader error) => new(this, output, error);

    /// <summary>Ein Aufruf hat begonnen, eine Ausgabe zu lesen.</summary>
    public void Began() => Interlocked.Increment(ref _pending);

    /// <summary>Das Lesen eines Aufrufs ist zu Ende, abgebrochen oder gescheitert.</summary>
    public void Finished() => Interlocked.Decrement(ref _pending);

    /// <summary>Übernimmt die noch offenen Ausgaben eines Befehls; die Leser gehören von hier an dem Abfluss.</summary>
    public void Take(IReadOnlyList<StreamReader> readers)
    {
        Interlocked.Add(ref _reads, readers.Count);
        var leftover = new Leftover(this, readers);
        Leftover[] unstopped;
        lock (_gate)
        {
            _leftovers.AddLast(leftover);
            unstopped = [.. _unstopped];
        }

        foreach (var late in unstopped)
        {
            // Ein Abbruch, der einen Leser verfehlt hat, wird mit jedem weiteren Befehl wiederholt.
            late.Urge();
        }

        // Eine Frist für alles, was dieser Aufruf verdrängt. Wer in ihr nicht endet, bleibt gezählt, und dann
        // weicht der nächstälteste – zuletzt der neue Befehl selbst, bevor jemand seine Leitungen liest.
        var until = Environment.TickCount64 + ClosingMilliseconds;

        // Verdrängt wird der Reihe nach: wer gerade verdrängt wird, steht in keiner der beiden Listen, und
        // ein zweiter Aufruf zählte ihn sonst nicht mit (N37 h). Das Warten auf die Reihe gehört zur Frist.
        if (_turn.TryEnter(TimeSpan.FromMilliseconds(ClosingMilliseconds)))
        {
            try
            {
                while (Oldest() is { } oldest)
                {
                    if (!oldest.Close(until))
                    {
                        Keep(oldest);
                    }
                }
            }
            finally
            {
                _turn.Exit();
            }
        }
        else
        {
            // Die Frist ist um, und andere verdrängen noch: dann weicht dieser Befehl selbst.
            lock (_gate)
            {
                _leftovers.Remove(leftover);
            }

            leftover.Close(until);
        }

        leftover.Start();
    }

    /// <summary>Nimmt den ältesten Befehl aus der Reihe, solange mehr lesen, als die Grenze erlaubt.</summary>
    private Leftover? Oldest()
    {
        lock (_gate)
        {
            if (_leftovers.Count == 0 || _leftovers.Count + _unstopped.Count <= limit)
            {
                return null;
            }

            var oldest = _leftovers.First!.Value;
            _leftovers.RemoveFirst();
            return oldest;
        }
    }

    private void Keep(Leftover leftover)
    {
        lock (_gate)
        {
            // Ist er inzwischen doch zu Ende, hat er sich schon abgemeldet und käme nie wieder heraus.
            if (!leftover.HasEnded)
            {
                _unstopped.Add(leftover);
            }
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);

    private void Ended(Leftover leftover, bool last)
    {
        Interlocked.Decrement(ref _reads);
        if (last)
        {
            lock (_gate)
            {
                _leftovers.Remove(leftover);
                _unstopped.Remove(leftover);
            }
        }
    }

    /// <summary>Die offenen Ausgaben eines Befehls: eine Leitung oder beide.</summary>
    private sealed class Leftover(OutputDrain drain, IReadOnlyList<StreamReader> readers) : IDisposable
    {
        private readonly Lock _gate = new();
        private readonly CancellationTokenSource _stop = new();
        private readonly List<(Thread Thread, SafeFileHandle? Handle)> _threads = [];
        private int _open = readers.Count;
        private volatile bool _closing;
        private volatile bool _ended;

        /// <summary>Ob der letzte Leser zu Ende ist; gesetzt, bevor der Befehl sich beim Abfluss abmeldet.</summary>
        public bool HasEnded => _ended;

        public void Start()
        {
            lock (_gate)
            {
                foreach (var reader in readers)
                {
                    if (_closing)
                    {
                        // Schon über der Grenze, bevor jemand las.
                        reader.Dispose();
                        Ended();
                    }
                    else if (OperatingSystem.IsWindows())
                    {
                        // Unter Windows blockiert das Lesen dieser Leitungen einen Faden. Der Griff wird hier
                        // geholt, solange noch niemand liest; mit ihm lässt sich das Lesen später abbrechen.
                        var handle = (reader.BaseStream as FileStream)?.SafeFileHandle;
                        var thread = new Thread(() => Read(reader), 256 * 1024)
                        {
                            IsBackground = true,
                            Name = "tirnanog-ausgabe",
                        };
                        _threads.Add((thread, handle));
                        thread.Start();
                    }
                    else
                    {
                        _ = Task.Run(() => ReadAsync(reader));
                    }
                }
            }
        }

        /// <summary>
        /// Hört auf zu lesen und schließt die Leitungen, auch wenn das Kind noch lebt. false: bis
        /// <paramref name="until"/> (in Millisekunden von <see cref="Environment.TickCount64"/>) war nicht jeder
        /// Leser zu Ende.
        /// </summary>
        public bool Close(long until)
        {
            (Thread Thread, SafeFileHandle? Handle)[] threads;
            lock (_gate)
            {
                _closing = true;
                threads = [.. _threads];
            }

            try
            {
                _stop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Schon zu Ende gelesen.
            }

            while (true)
            {
                // Abgebrochen wird nur ein Lesen, das gerade läuft; ist ein Faden eben dazwischen, noch einmal –
                // für alle Leser reihum, bis jeder zu Ende ist oder die gemeinsame Frist.
                var reading = false;
                foreach (var (thread, handle) in threads)
                {
                    if (thread.IsAlive)
                    {
                        Cancel(handle);

                        // Nach der Frist wird nur noch abgebrochen, nicht mehr gewartet: sie gilt für alles,
                        // was ein Aufruf verdrängt, auch für den zweiten bis letzten Befehl.
                        var wait = Math.Clamp(until - Environment.TickCount64, 0, 10);
                        reading |= !thread.Join(TimeSpan.FromMilliseconds(wait));
                    }
                }

                if (!reading)
                {
                    return true;
                }

                if (Environment.TickCount64 >= until)
                {
                    return false;
                }
            }
        }

        /// <summary>Bricht noch einmal ab, was beim Schließen nicht endete; gewartet wird nicht.</summary>
        public void Urge()
        {
            lock (_gate)
            {
                foreach (var (thread, handle) in _threads)
                {
                    if (thread.IsAlive)
                    {
                        Cancel(handle);
                    }
                }
            }
        }

        public void Dispose() => _stop.Dispose();

        private static void Cancel(SafeFileHandle? handle)
        {
            if (handle is null || !OperatingSystem.IsWindows())
            {
                return;
            }

            try
            {
                CancelIoEx(handle, IntPtr.Zero);
            }
            catch (ObjectDisposedException)
            {
                // Die Leitung ist schon geschlossen.
            }
        }

        private static bool Over(Exception e) =>
            e is IOException or ObjectDisposedException or OperationCanceledException or UnauthorizedAccessException
                or NotSupportedException;

        private void Read(StreamReader reader)
        {
            var buffer = new byte[4096];
            try
            {
                while (!_closing && reader.BaseStream.Read(buffer, 0, buffer.Length) > 0)
                {
                    // Was das Kind schreibt, liest niemand; es soll nur ankommen.
                }
            }
            catch (Exception e) when (Over(e))
            {
                // Abgebrochen oder gerissen: es gibt nichts mehr zu lesen.
            }
            finally
            {
                reader.Dispose();
                Ended();
            }
        }

        private async Task ReadAsync(StreamReader reader)
        {
            var buffer = new byte[4096];
            try
            {
                while (!_closing && await reader.BaseStream.ReadAsync(buffer, _stop.Token).ConfigureAwait(false) > 0)
                {
                    // Wie oben.
                }
            }
            catch (Exception e) when (Over(e))
            {
                // Abgebrochen oder gerissen: es gibt nichts mehr zu lesen.
            }
            finally
            {
                reader.Dispose();
                Ended();
            }
        }

        private void Ended()
        {
            var last = Interlocked.Decrement(ref _open) == 0;
            if (last)
            {
                _ended = true;
            }

            drain.Ended(this, last);
            if (last)
            {
                Dispose();
            }
        }
    }
}
