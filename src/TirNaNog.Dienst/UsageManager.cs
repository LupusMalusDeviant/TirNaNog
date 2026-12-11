using System.Text;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Der Stand der Abos (Vertrag 0005). Der Dienst fragt dafür keinen Anbieter und öffnet keine Anmeldedatei:
/// er nimmt an, was eine Sitzung über ihre Statuszeile übergibt, liest das Ende der Sitzungsdateien, die eine
/// CLI ohnehin schreibt, und startet den einen Auskunftsbefehl, den ein Adapter nennt. Je CLI gilt genau
/// eine dieser Quellen; gerechnet und gemischt wird nichts.
/// </summary>
public sealed class UsageManager
{
    /// <summary>So oft liest der Dienst Sitzungsdateien, solange eine Sitzung dieser CLI läuft (Regel 4).</summary>
    public static readonly TimeSpan FileInterval = TimeSpan.FromSeconds(60);

    /// <summary>So oft läuft ein Auskunftsbefehl, solange eine Sitzung dieser CLI läuft (V3 b).</summary>
    public static readonly TimeSpan CommandInterval = TimeSpan.FromMinutes(10);

    /// <summary>Öfter läuft ein Auskunftsbefehl nie, auch nicht auf Wunsch (Regel 5).</summary>
    public static readonly TimeSpan CommandFloor = TimeSpan.FromSeconds(60);

    /// <summary>So lange gilt, was der Dienst über eine eigene Statuszeile des Nutzers gelesen hat.</summary>
    public static readonly TimeSpan SettingsCacheFor = TimeSpan.FromSeconds(30);

    /// <summary>So viele der jüngsten Dateien sieht der Dienst an, bis eine einen Stand nennt.</summary>
    public const int NewestFiles = 5;

    private readonly Lock _lock = new();

    // Gelesen wird nie zweimal zugleich: ein Auskunftsbefehl soll nicht doppelt beim Anbieter anfragen.
    private readonly Lock _readGate = new();

    // Gemeldet wird nacheinander: sonst könnte ein älterer Stand einen neueren überholen.
    private readonly Lock _publishGate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _published = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionState> _states = new(StringComparer.Ordinal);
    private readonly SqliteUsageStore _store;
    private readonly Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> _harnesses;
    private readonly HubOptions _options;
    private readonly IHost? _host;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private Task? _start;
    private (string HarnessId, DateTimeOffset At, string? File)? _ownStatusLine;

    /// <param name="host">Womit Auskunftsbefehle laufen und Variablen gelesen werden; ohne ihn läuft keiner.</param>
    public UsageManager(
        SqliteUsageStore store,
        Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> harnesses,
        HubOptions options,
        IHost? host,
        TimeProvider time,
        HubLog log)
    {
        _store = store;
        _harnesses = harnesses;
        _options = options;
        _host = host;
        _time = time;
        _log = log;
        foreach (var stored in store.LoadAll())
        {
            if (stored.AsOf is { } asOf && stored.Windows.Count > 0)
            {
                _entries[stored.HarnessId] = new Entry
                {
                    Reading = new UsageReading(stored.Windows, stored.Plan, asOf),
                    ReadAt = asOf,
                };
            }
        }
    }

    /// <summary>Gerufen, wenn sich Zahlen, Fenster oder Zustand einer CLI geändert haben.</summary>
    public Action<UsageReport>? OnUsageChanged { get; set; }

    /// <summary>Der Stand aller installierten CLIs, wie er jetzt gilt; die Shell steht nicht darin.</summary>
    public IReadOnlyList<UsageReport> List()
    {
        var now = _time.GetUtcNow();
        var reports = new List<UsageReport>();
        foreach (var (adapter, info) in _harnesses())
        {
            if (!info.Installed || adapter.Id == AdapterCatalog.GenericId)
            {
                continue;
            }

            if (adapter.Usage is not { } source)
            {
                reports.Add(UsageRules.Unsupported(adapter.Id, adapter.Name));
                continue;
            }

            UsageReading? reading;
            DateTimeOffset readAt;
            string? problem;
            lock (_lock)
            {
                var entry = _entries.GetValueOrDefault(adapter.Id);
                reading = entry?.Reading;
                readAt = entry?.ReadAt ?? now;
                problem = entry?.Problem;
            }

            reports.Add(UsageRules.Current(
                adapter.Id, source.Origin, reading, readAt, problem ?? (reading is null ? Waiting(adapter, source) : null), now));
        }

        return reports;
    }

    /// <summary>
    /// Liest neu, was sich lesen lässt: Dateien und Auskunftsbefehle, diese höchstens einmal in
    /// <see cref="CommandFloor"/>. Eine Statuszeile lässt sich nicht anstoßen. Eine unbekannte CLI oder eine
    /// ohne Kontingent ist kein Fehler.
    /// </summary>
    public async Task<IReadOnlyList<UsageReport>> RefreshAsync(string? harnessId, CancellationToken cancellationToken)
    {
        var due = _harnesses()
            .Where(h => h.Info.Installed && (harnessId is null || h.Adapter.Id == harnessId))
            .Where(h => h.Adapter.Usage is FileUsage or CommandUsage)
            .ToList();
        if (due.Count > 0)
        {
            await Task.Run(
                () =>
                {
                    lock (_readGate)
                    {
                        Read(due);
                    }
                },
                cancellationToken).ConfigureAwait(false);
        }

        Publish();
        return List();
    }

    /// <summary>
    /// true, wenn eine Sitzung dieser CLI die Statuszeile des Hubs bekommen soll: die CLI nennt ihren Stand
    /// dort, und der Nutzer hat keine eigene Statuszeile gesetzt – weder in seinem Benutzerordner noch im
    /// Ordner der Sitzung (V1 a). Der Dienst liest die Einstellungsdateien dafür, er ändert sie nie.
    /// </summary>
    public bool WantsStatusLine(IHarnessAdapter adapter, string cwd) =>
        adapter.Usage is StatusLineUsage statusLine && OwnStatusLine(statusLine, cwd) is null;

    /// <summary>
    /// Was eine Sitzung über ihre Statuszeile übergibt (Regel 3). Übernommen wird es nur aus Sitzungen, die
    /// über das Abo laufen; ohne Kontingent in den Angaben bleibt der letzte Stand stehen.
    /// </summary>
    public void ReportStatusLine(IHarnessAdapter adapter, Billing? billing, JsonElement? payload)
    {
        if (billing != Billing.Subscription
            || adapter.Usage is not StatusLineUsage statusLine
            || statusLine.Read(payload) is not { } reading)
        {
            return;
        }

        // Eine abgeschaltete CLI hat keinen Verbrauch im Hub, auch wenn eine ihrer Sitzungen noch läuft
        // und ihn meldet (Vertrag 0008, Regel 14).
        if (_harnesses().Any(h => h.Adapter.Id == adapter.Id && h.Info.Disabled))
        {
            return;
        }

        Accept(adapter, reading, _time.GetUtcNow());
        Publish();
    }

    /// <summary>
    /// Das Lesen beim Start des Dienstes, genau einmal: die Dateien, die eine CLI ohnehin schreibt. Ein
    /// Auskunftsbefehl läuft dabei nicht (V3 b). Der Stand von vor dem Start ist keine Änderung und wird nicht
    /// gemeldet; was das Lesen daran ändert, schon.
    /// </summary>
    public Task StartAsync()
    {
        lock (_lock)
        {
            return _start ??= Task.Run(() =>
            {
                Publish(silent: true);
                var due = _harnesses().Where(h => h.Info.Installed && h.Adapter.Usage is FileUsage).ToList();
                if (due.Count > 0)
                {
                    lock (_readGate)
                    {
                        Read(due);
                    }
                }

                Publish();
            });
        }
    }

    /// <summary>
    /// Einmal je Sekunde vom Dienst gerufen, mit den laufenden Sitzungen: stößt das Lesen an, wenn es fällig
    /// ist, und meldet, was sich geändert hat – auch, wenn nur die Zeit einen Stand alt gemacht hat.
    /// </summary>
    public Task Tick(IReadOnlyList<Session> running)
    {
        var start = StartAsync();
        if (!start.IsCompleted)
        {
            return start;
        }

        var now = _time.GetUtcNow();
        var due = new List<(IHarnessAdapter Adapter, HarnessInfo Info)>();
        var harnesses = _harnesses();
        lock (_lock)
        {
            foreach (var (adapter, info) in harnesses)
            {
                if (!info.Installed || adapter.Usage is not (FileUsage or CommandUsage))
                {
                    continue;
                }

                var sessions = running.Where(s => s.HarnessId == adapter.Id).ToList();
                var started = sessions.Any(s => !_states.ContainsKey(s.Id));
                var turnEnded = sessions.Any(s =>
                    _states.TryGetValue(s.Id, out var before)
                    && before == SessionState.Working
                    && s.State is SessionState.Done or SessionState.Idle);
                var since = now - (_entries.GetValueOrDefault(adapter.Id)?.AttemptAt ?? DateTimeOffset.MinValue);
                var wanted = adapter.Usage switch
                {
                    FileUsage => turnEnded || (sessions.Count > 0 && since >= FileInterval),
                    _ => (started || (sessions.Count > 0 && since >= CommandInterval)) && since >= CommandFloor,
                };
                if (wanted)
                {
                    due.Add((adapter, info));
                }
            }

            _states.Clear();
            foreach (var session in running)
            {
                _states[session.Id] = session.State;
            }
        }

        if (due.Count == 0)
        {
            Publish();
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            // Liest gerade schon jemand, kommt dieser Takt beim nächsten Mal wieder dran.
            if (_readGate.TryEnter())
            {
                try
                {
                    Read(due);
                }
                finally
                {
                    _readGate.Exit();
                }
            }

            Publish();
        });
    }

    private void Read(IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> due)
    {
        foreach (var (adapter, info) in due)
        {
            var now = _time.GetUtcNow();
            lock (_lock)
            {
                var entry = EntryFor(adapter.Id);
                if (adapter.Usage is CommandUsage && now - entry.AttemptAt < CommandFloor)
                {
                    continue;
                }

                entry.AttemptAt = now;
            }

            string? problem;
            var reading = adapter.Usage switch
            {
                FileUsage file => ReadFiles(adapter, file, out problem),
                CommandUsage command => ReadCommand(adapter, info, command, out problem),
                _ => Nothing(out problem),
            };
            if (reading is not null)
            {
                Accept(adapter, reading, now);
            }
            else
            {
                lock (_lock)
                {
                    EntryFor(adapter.Id).Problem = problem;
                }
            }
        }
    }

    private static UsageReading? Nothing(out string? problem)
    {
        problem = null;
        return null;
    }

    /// <summary>Das Ende der jüngsten Sitzungsdateien; die erste, die einen Stand nennt, gilt.</summary>
    private UsageReading? ReadFiles(IHarnessAdapter adapter, FileUsage source, out string? problem)
    {
        try
        {
            var folder = new DirectoryInfo(source.Folder(_options.HomeDir, Variable));
            if (!folder.Exists)
            {
                problem = $"{adapter.Name} hat auf diesem Rechner noch keine Sitzungsdateien geschrieben.";
                return null;
            }

            var newest = folder.EnumerateFiles(source.Pattern, SearchOption.AllDirectories)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(NewestFiles);
            foreach (var file in newest)
            {
                if (source.Read(Tail(file.FullName, source.TailBytes)) is { } reading)
                {
                    problem = null;
                    return reading;
                }
            }

            problem = $"In den jüngsten Sitzungsdateien von {adapter.Name} steht kein Kontingent.";
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write($"Verbrauch {adapter.Id}: Sitzungsdateien nicht lesbar ({e.GetType().Name}).");
            problem = $"Die Sitzungsdateien von {adapter.Name} lassen sich nicht lesen.";
            return null;
        }
    }

    /// <summary>Die letzten Bytes einer Datei als Text; die CLI darf dabei weiterschreiben.</summary>
    private static string Tail(string path, int bytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > bytes)
        {
            stream.Seek(-bytes, SeekOrigin.End);
        }

        var buffer = new byte[Math.Min(stream.Length, bytes)];
        stream.ReadExactly(buffer);
        return Encoding.UTF8.GetString(buffer);
    }

    private UsageReading? ReadCommand(IHarnessAdapter adapter, HarnessInfo info, CommandUsage source, out string? problem)
    {
        var call = $"{adapter.Id} {string.Join(' ', source.Arguments)}";
        if (_host is null || info.Path is null)
        {
            problem = $"„{call}“ lässt sich hier nicht ausführen.";
            return null;
        }

        var output = _host.Query(info.Path, source.Arguments, source.Timeout);
        if (output is null)
        {
            problem = $"„{call}“ hat nicht geantwortet.";
            return null;
        }

        return source.Read(output, out problem);
    }

    private void Accept(IHarnessAdapter adapter, UsageReading reading, DateTimeOffset readAt)
    {
        var stored = new UsageReport(
            adapter.Id, UsageState.Fresh, reading.Windows, reading.AsOf ?? readAt, adapter.Usage?.Origin, reading.Plan);
        bool changed;
        lock (_lock)
        {
            var entry = EntryFor(adapter.Id);
            // Nennt die Quelle selbst keine Zeit, ist jedes Lesen ein neuerer Stand, auch mit denselben Zahlen.
            changed = entry.Reading is null
                || (reading.AsOf is null && entry.ReadAt != readAt)
                || !Same(entry.Reading, reading);
            entry.Reading = reading;
            entry.ReadAt = readAt;
            entry.Problem = null;
        }

        if (changed)
        {
            _store.Save(stored);
        }
    }

    private static bool Same(UsageReading left, UsageReading right) =>
        left.Plan == right.Plan && left.AsOf == right.AsOf && left.Windows.SequenceEqual(right.Windows);

    /// <summary>Meldet jede CLI, deren Bericht anders aussieht als der zuletzt gemeldete.</summary>
    private void Publish(bool silent = false)
    {
        using var gate = _publishGate.EnterScope();
        foreach (var report in List())
        {
            // Derselbe Stand, nur später gelesen, ist keine Änderung (Vertrag 0005, usage.changed).
            var json = JsonSerializer.Serialize(report with { AsOf = null }, ProtocolJson.Default.UsageReport);
            bool changed;
            lock (_lock)
            {
                changed = !_published.TryGetValue(report.HarnessId, out var before) || before != json;
                _published[report.HarnessId] = json;
            }

            if (changed && !silent)
            {
                OnUsageChanged?.Invoke(report);
            }
        }
    }

    /// <summary>Der Satz, solange von einer CLI noch nichts gelesen ist.</summary>
    private string Waiting(IHarnessAdapter adapter, UsageSource source) => source switch
    {
        StatusLineUsage statusLine when OwnStatusLineOfUser(adapter.Id, statusLine) is { } file =>
            $"In {file} steht eine eigene Statuszeile; der Hub setzt seine dann nicht und bekommt von {adapter.Name} keinen Stand.",
        StatusLineUsage =>
            $"Noch kein Stand: er kommt mit der ersten Antwort einer {adapter.Name}-Sitzung des Hubs, die über das Abo läuft.",
        CommandUsage command => $"Noch nicht gefragt: „{adapter.Id} {string.Join(' ', command.Arguments)}“ läuft auf Wunsch und mit einer Sitzung.",
        _ => "Noch nicht gelesen.",
    };

    /// <summary>
    /// Die Einstellungsdatei, in der der Nutzer eine eigene Statuszeile gesetzt hat; null, wenn keine eine
    /// setzt. Ohne Ordner einer Sitzung zählt nur die des Benutzerordners. Genannt wird nur der Dateiname.
    /// </summary>
    private string? OwnStatusLine(StatusLineUsage source, string? cwd)
    {
        var files = source.SettingsFiles(_options.HomeDir, cwd ?? _options.HomeDir, Variable);
        foreach (var file in cwd is null ? files.Take(1) : files)
        {
            try
            {
                if (File.Exists(file) && source.HasStatusLine(File.ReadAllText(file)))
                {
                    return Path.GetFileName(file);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Was sich nicht lesen lässt, setzt für den Hub auch keine Statuszeile.
            }
        }

        return null;
    }

    /// <summary>Wie <see cref="OwnStatusLine"/> für den Benutzerordner, aber nicht bei jedem Takt neu gelesen.</summary>
    private string? OwnStatusLineOfUser(string harnessId, StatusLineUsage source)
    {
        var now = _time.GetUtcNow();
        lock (_lock)
        {
            if (_ownStatusLine is { } known && known.HarnessId == harnessId && now - known.At < SettingsCacheFor)
            {
                return known.File;
            }
        }

        var file = OwnStatusLine(source, cwd: null);
        lock (_lock)
        {
            _ownStatusLine = (harnessId, now, file);
        }

        return file;
    }

    private string? Variable(string name) => _host?.GetVariable(name);

    private Entry EntryFor(string harnessId)
    {
        if (!_entries.TryGetValue(harnessId, out var entry))
        {
            _entries[harnessId] = entry = new Entry();
        }

        return entry;
    }

    private sealed class Entry
    {
        public UsageReading? Reading { get; set; }

        public DateTimeOffset ReadAt { get; set; }

        public DateTimeOffset AttemptAt { get; set; } = DateTimeOffset.MinValue;

        public string? Problem { get; set; }
    }
}
