using System.Globalization;
using System.Text;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Womit der Dienst Quellen fragt, startet und findet. Fehlt es, gibt es Quellen nur als Liste.</summary>
/// <param name="Host">Sucht beim Start nach installierten Quellen (Regel 11); null: es wird nicht gesucht.</param>
public sealed record SourceServices(ISourceProbe Probe, ISourceProcesses Processes, IHost? Host);

/// <summary>
/// Führt die Modell-Quellen (Vertrag 0004, Regeln 11 bis 17): merkt sie, fragt ihren Stand lesend ab und
/// startet oder stoppt ihren Prozess auf ausdrücklichen Wunsch. Der Dienst startet eine Quelle nie von
/// selbst, stoppt nur, was er selbst gestartet hat (E2 a), und ruft an keiner Quelle ein Modell auf.
/// </summary>
public sealed class SourceManager : IDisposable
{
    /// <summary>So oft fragt der Dienst eine Quelle, die er gerade gestartet hat.</summary>
    public static readonly TimeSpan StartingInterval = TimeSpan.FromSeconds(2);

    public const int MaxNameLength = 60;

    private const string OllamaMark = "ollama-gefunden";

    private readonly SqliteSourceStore _store;
    private readonly ISourceProbe _probe;
    private readonly ISourceProcesses _processes;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private readonly string _logDir;
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _asking = new(1, 1);
    private readonly Dictionary<string, Entry> _sources = new(StringComparer.Ordinal);
    private DateTimeOffset _lastRound = DateTimeOffset.MinValue;
    private DateTimeOffset _lastStartingRound = DateTimeOffset.MinValue;

    public SourceManager(SqliteSourceStore store, SourceServices services, HubOptions options, TimeProvider time, HubLog log)
    {
        _store = store;
        _probe = services.Probe;
        _processes = services.Processes;
        _time = time;
        _log = log;
        _logDir = Path.Combine(options.DataDir, "logs");

        var processes = _store.LoadProcesses();
        foreach (var source in _store.LoadSources())
        {
            // Die Art bestimmt, was eine Quelle spricht; das steht fest im Programm, nicht in der Ablage. Nur
            // bei compatible nennt es der Nutzer – dort gilt, was abgelegt ist, wenn es die Prüfung besteht.
            if (SourceCatalog.Find(source.Kind) is not { } kind || Loaded(source, kind) is not { } loaded)
            {
                continue;
            }

            var entry = new Entry(loaded);
            if (processes.TryGetValue(source.Id, out var process))
            {
                if (_processes.IsAlive(process))
                {
                    entry.Process = process;
                }
                else
                {
                    _store.DeleteProcess(source.Id);
                }
            }

            _sources[source.Id] = entry;
        }

        if (services.Host is { } host)
        {
            Detect(host);
        }
    }

    public Action<ModelSource>? OnSourceChanged { get; set; }

    public Action<string>? OnSourceRemoved { get; set; }

    /// <summary>Nennt ein Profil diese Quelle? Dann lässt sie sich nicht entfernen (Planschritt 19).</summary>
    public Func<string, bool>? UsedByProfile { get; set; }

    /// <summary>
    /// Was der Schlüsselspeicher zum Schlüssel einer Quelle sagt und seit wann er dort liegt (Vertrag 0009);
    /// nie der Wert. Ohne das hat keine Quelle einen gespeicherten Schlüssel.
    /// </summary>
    public Func<string, (StoredKeyState State, DateTimeOffset? SetAt)>? StoredKey { get; set; }

    /// <summary>
    /// Liest eine Variable, wie der Dienst sie sieht: damit eine Quelle sagen kann, dass ihre Schlüsselvariable
    /// nicht gesetzt ist. Nur ob sie gesetzt ist, zählt hier; der Wert bleibt, wo er ist.
    /// </summary>
    public Func<string, string?>? ReadVariable { get; set; }

    /// <summary>
    /// Löscht den gespeicherten Schlüssel unter einer Kennung (Vertrag 0009, Regel 9 und N29): gerufen, bevor
    /// eine Quelle aus der Ablage geht, und bevor eine neue unter dieser Kennung hineinkommt. Scheitert es,
    /// geschieht keins von beiden.
    /// </summary>
    public Action<string>? ForgetKey { get; set; }

    /// <summary>Die Datei, in die eine Quelle schreibt (Regel 15).</summary>
    public string LogFile(string sourceId) => Path.Combine(_logDir, $"quelle-{sourceId}.log");

    public IReadOnlyList<ModelSource> List()
    {
        lock (_lock)
        {
            return [.. _sources.Values.Select(Snapshot).OrderBy(s => s.Id, StringComparer.Ordinal)];
        }
    }

    /// <summary>
    /// Die Quellen für <c>source.list</c>: nie mit einem Stand, der älter ist als der Takt aus Regel 13. Ohne
    /// verbundenen Client fragt der Dienst nicht; der erste Aufruf danach fragt deshalb zuerst.
    /// </summary>
    public async Task<IReadOnlyList<ModelSource>> ListAsync(CancellationToken cancellationToken)
    {
        // Auch ohne eigene Abfrage wartet die Liste eine laufende Runde ab: nie ein halber Stand.
        await _asking.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var stale = false;
            lock (_lock)
            {
                var now = _time.GetUtcNow();
                if (now - _lastRound >= SourceRules.Interval)
                {
                    _lastRound = now;
                    _lastStartingRound = now;
                    stale = true;
                }
            }

            if (stale)
            {
                await AskAllAsync(Entries(), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _asking.Release();
        }

        return List();
    }

    public ModelSource Add(SourceAddParams parameters)
    {
        var kind = SourceCatalog.Find(parameters.Kind ?? string.Empty)
            ?? throw Invalid("kind", $"Unbekannte Art: {parameters.Kind}. Es gibt {string.Join(", ", SourceCatalog.All.Select(k => k.Id))}.");
        var name = CheckName(parameters.Name);
        var endpoint = kind.Declared ? CheckCompatibleEndpoint(parameters.Endpoint) : CheckEndpoint(parameters.Endpoint);
        var program = CheckProgram(parameters.Program);
        var arguments = CheckArguments(parameters.Arguments ?? []);
        var source = New(string.Empty, kind, name, endpoint, program, arguments);
        if (kind.Declared)
        {
            source = source with
            {
                BasePath = CheckBasePath(parameters.BasePath),
                KeyVariable = CheckKeyVariable(parameters.KeyVariable),
                Apis = CheckApis(parameters.Apis ?? []),
                ToolCalls = parameters.ToolCalls ?? true,
            };
        }
        else
        {
            RequireNoDeclaredFields(parameters.BasePath, parameters.KeyVariable, parameters.Apis, parameters.ToolCalls);
        }

        RequireNoProgramInNetwork(source);

        Entry entry;
        lock (_lock)
        {
            RequireFreeEndpoint(source, except: null);
            var id = ProjectRules.Unique(SourceRules.Slug(name, kind.Id), _sources.Keys);
            entry = new Entry(source with { Id = id });

            // Eine neue Quelle beginnt ohne gespeicherten Schlüssel (Vertrag 0009, N29). Liegt unter ihrer
            // Kennung noch einer – von einer Quelle, die es nicht mehr gibt oder die der Dienst nicht mehr
            // lesen kann –, gehört er nicht ihr. Lässt er sich nicht löschen, entsteht die Quelle nicht.
            // Alles unter der Sperre, und zu sehen ist die Quelle erst danach: sonst fände ein Start, der
            // gerade läuft, die neue Adresse und noch den alten Schlüssel.
            ForgetKey?.Invoke(id);
            _store.SaveSource(entry.Stored);
            _sources[id] = entry;
        }

        return Publish(entry);
    }

    public ModelSource Update(SourceUpdateParams parameters)
    {
        var entry = Require(parameters.SourceId);
        bool declared;
        lock (_lock)
        {
            declared = SourceCatalog.Find(entry.Stored.Kind)!.Declared;
        }

        var name = parameters.Name is null ? null : CheckName(parameters.Name);
        var endpoint = parameters.Endpoint is null
            ? null
            : declared ? CheckCompatibleEndpoint(parameters.Endpoint) : CheckEndpoint(parameters.Endpoint);
        var program = string.IsNullOrEmpty(parameters.Program) ? null : CheckProgram(parameters.Program);
        var arguments = parameters.Arguments is null ? null : CheckArguments(parameters.Arguments);
        string? basePath = null;
        string? keyVariable = null;
        IReadOnlyList<string>? apis = null;
        if (declared)
        {
            basePath = parameters.BasePath is null ? null : CheckBasePath(parameters.BasePath);
            keyVariable = CheckKeyVariable(parameters.KeyVariable);
            apis = parameters.Apis is null ? null : CheckApis(parameters.Apis);
        }
        else
        {
            RequireNoDeclaredFields(parameters.BasePath, parameters.KeyVariable, parameters.Apis, parameters.ToolCalls);
        }

        lock (_lock)
        {
            var stored = entry.Stored;
            var next = stored with
            {
                Name = name ?? stored.Name,
                Endpoint = endpoint ?? stored.Endpoint,
                Program = parameters.Program is null ? stored.Program : program,
                Arguments = arguments ?? stored.Arguments,
            };
            if (declared)
            {
                next = next with
                {
                    BasePath = basePath ?? stored.BasePath,
                    KeyVariable = parameters.KeyVariable is null ? stored.KeyVariable : keyVariable,
                    Apis = apis ?? stored.Apis,
                    ToolCalls = parameters.ToolCalls ?? stored.ToolCalls,
                    Scope = SourceRules.ScopeOf(next.Endpoint),
                };
            }

            RequireNoProgramInNetwork(next);
            var restart = next.Endpoint != stored.Endpoint
                || next.Program != stored.Program
                || !next.Arguments.SequenceEqual(stored.Arguments);
            if (restart && entry.Process is not null)
            {
                // Sonst liefe der Prozess auf der alten Adresse weiter, und der Hub sähe ihn nicht mehr.
                throw Control("Der Hub hat diese Quelle gestartet: erst stoppen, dann Adresse, Programm oder Argumente ändern.");
            }

            if (next.Endpoint != stored.Endpoint || next.BasePath != stored.BasePath)
            {
                RequireFreeEndpoint(next, except: stored.Id);
                entry.Forget();
            }

            entry.Stored = next;
        }

        _store.SaveSource(entry.Stored);
        return Publish(entry);
    }

    public void Remove(string sourceId)
    {
        var entry = Require(sourceId);
        if (UsedByProfile?.Invoke(sourceId) == true)
        {
            throw new RpcException(ErrorCodes.SourceInvalid, $"Ein Profil benutzt die Quelle {sourceId}; erst das Profil ändern.");
        }

        lock (_lock)
        {
            // Noch einmal unter der Sperre: ein anderer Aufruf kann die Quelle inzwischen entfernt und unter
            // ihrer Kennung eine neue angelegt haben; die bekäme sonst das Ende dieses Entfernens ab.
            if (!ReferenceEquals(Require(sourceId), entry))
            {
                throw new RpcException(ErrorCodes.SourceInvalid, $"Die Quelle {sourceId} hat sich gerade geändert. Sieh noch einmal nach.");
            }

            if (entry.Process is not null)
            {
                // Sonst bliebe ein Prozess zurück, den niemand mehr als den des Hubs erkennt.
                throw Control("Der Hub hat diese Quelle gestartet: erst stoppen, dann entfernen.");
            }

            // Erst der Schlüssel, dann die Quelle (Vertrag 0009, N29). Bricht der Dienst dazwischen ab, bleibt
            // eine Quelle ohne Schlüssel: das sieht der Nutzer. Andersherum bliebe ein Schlüssel, den niemand
            // mehr sieht und den die nächste Quelle mit dieser Kennung bekäme. Die Kennung wird erst frei, wenn
            // beides geschehen ist: scheitert eines, ist nichts entfernt, und bis dahin entsteht unter ihr
            // keine neue Quelle.
            ForgetKey?.Invoke(sourceId);
            _store.DeleteSource(sourceId);
            _sources.Remove(sourceId);
        }

        _log.Write($"Quelle {sourceId} entfernt.");
        OnSourceRemoved?.Invoke(sourceId);
    }

    /// <summary>
    /// Die Quelle, wenn sie einen gespeicherten Schlüssel haben kann: nur die Art <c>compatible</c>
    /// (Vertrag 0009, „Methoden"). Sonst der Fehler -32011 mit <c>field: "sourceId"</c>.
    /// </summary>
    public ModelSource RequireKeyed(string sourceId)
    {
        lock (_lock)
        {
            return Snapshot(KeyedEntry(sourceId));
        }
    }

    /// <summary>
    /// Die Prüfung allein, ohne den Stand der Quelle: für ihn fragte der Dienst die Tabelle der Schlüssel,
    /// und scheitert das, ginge es jeder weiteren Prüfung der Anfrage vor (Vertrag 0009, N29 g).
    /// </summary>
    private Entry KeyedEntry(string sourceId)
    {
        var entry = Require(sourceId);
        return entry.Stored.Kind == SourceRules.CompatibleKind
            ? entry
            : throw Invalid("sourceId", "Einen gespeicherten Schlüssel kann nur eine Quelle der Art „kompatibel“ haben.");
    }

    /// <summary>
    /// Wie <see cref="RequireKeyed"/>, und führt <paramref name="change"/> aus, solange die Quelle sicher die
    /// geprüfte ist: bis es fertig ist, wird sie nicht entfernt, und unter ihrer Kennung entsteht keine andere
    /// (Vertrag 0009, N29 d). Für das Speichern und Löschen ihres Schlüssels.
    /// </summary>
    public T WhileKeyed<T>(string sourceId, Func<ModelSource, T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            return change(RequireKeyed(sourceId));
        }
    }

    /// <summary>
    /// Wie oben, für eine Änderung, die den Stand der Quelle nicht braucht: geprüft wird die Quelle, gelesen
    /// wird für sie nichts. Was <paramref name="change"/> an der Anfrage prüft, kommt so vor jedem Lesen der
    /// Ablage (Vertrag 0009, N29 f und g).
    /// </summary>
    public T WhileKeyed<T>(string sourceId, Func<T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            _ = KeyedEntry(sourceId);
            return change();
        }
    }

    /// <summary>Sagt den Stand einer Quelle weiter, etwa nachdem sich ihr gespeicherter Schlüssel geändert hat.</summary>
    public ModelSource Announce(string sourceId) => Publish(Require(sourceId));

    /// <summary>
    /// Sagt jede Quelle weiter, an der sich seit <paramref name="before"/> etwas am Schlüssel geändert hat:
    /// nach dem Auf- und Zuschließen und nach dem Leeren des Schlüsselspeichers.
    /// </summary>
    public void AnnounceKeys(IReadOnlyList<ModelSource> before)
    {
        foreach (var now in List())
        {
            var was = before.FirstOrDefault(s => s.Id == now.Id);
            if (was is null || was.Key != now.Key || was.KeySetAt != now.KeySetAt || was.KeyProblem != now.KeyProblem)
            {
                OnSourceChanged?.Invoke(now);
            }
        }
    }

    /// <summary>Fragt eine Quelle oder alle sofort neu (<c>source.refresh</c>).</summary>
    public async Task<IReadOnlyList<ModelSource>> RefreshAsync(string? sourceId, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(sourceId))
        {
            var entry = Require(sourceId);
            await AskAsync([entry], cancellationToken).ConfigureAwait(false);
            lock (_lock)
            {
                return [Snapshot(entry)];
            }
        }

        await AskAsync(Entries(), cancellationToken).ConfigureAwait(false);
        return List();
    }

    /// <summary>Startet das Programm der Quelle (<c>source.start</c>); sie ist danach <c>starting</c>.</summary>
    public async Task<ModelSource> StartAsync(string sourceId, CancellationToken cancellationToken)
    {
        var entry = Require(sourceId);
        string program;
        IReadOnlyList<string> arguments;
        string endpoint;
        lock (_lock)
        {
            if (entry.Stored.Scope == SourceScopes.Network)
            {
                // Vertrag 0008, Regel 24.
                throw Control(NetworkControl);
            }

            program = entry.Stored.Program
                ?? throw Control("Die Quelle hat kein Programm: der Hub kann sie anzeigen, aber nicht starten.");
            arguments = entry.Stored.Arguments;
            endpoint = entry.Stored.Endpoint;
            if (entry.StartingSince is not null)
            {
                throw Control("Die Quelle startet bereits.");
            }
        }

        if (!File.Exists(program))
        {
            throw Control($"Programm fehlt: {program}");
        }

        // Erst nachsehen, was auf der Adresse gerade ist: ein zweiter Prozess auf demselben Port nützt nichts.
        await AskAsync([entry], cancellationToken).ConfigureAwait(false);
        var port = SourceRules.Port(endpoint);
        lock (_lock)
        {
            if (entry.StartingSince is not null)
            {
                throw Control("Die Quelle startet bereits.");
            }

            if (entry.State is SourceState.Running or SourceState.Starting)
            {
                throw Control("Die Quelle läuft bereits.");
            }
        }

        if (_processes.PortOwner(port) is { } owner)
        {
            var reason = $"Port {port.ToString(CultureInfo.InvariantCulture)} belegt von {owner}";
            Change(entry, () => entry.Detail = reason);
            throw Control(reason);
        }

        var logFile = LogFile(sourceId);
        var offset = Length(logFile);
        SourceProcess process;
        try
        {
            process = _processes.Start(program, arguments, logFile);
        }
        catch (IOException e)
        {
            Change(entry, () =>
            {
                entry.State = SourceState.Failed;
                entry.Detail = e.Message;
                entry.StartFailed = true;
            });
            _log.Write($"Quelle {sourceId}: Start gescheitert ({e.Message}).");
            throw Control(e.Message);
        }

        _store.SaveProcess(sourceId, process);
        _log.Write($"Quelle {sourceId} gestartet, Prozess {process.Pid.ToString(CultureInfo.InvariantCulture)}.");
        return Change(entry, () =>
        {
            entry.Process = process;
            entry.StartingSince = _time.GetUtcNow();
            entry.LogOffset = offset;
            entry.State = SourceState.Starting;
            entry.Detail = null;
            entry.Models = [];
            entry.StartFailed = false;
        });
    }

    /// <summary>Was <c>source.start</c> und <c>source.stop</c> bei einer Quelle im Netz sagen (Vertrag 0008, Regel 24).</summary>
    public const string NetworkControl = "Eine Quelle im Netz startet und stoppt der Hub nicht.";

    /// <summary>Beendet den Prozess, den der Hub für die Quelle gestartet hat (<c>source.stop</c>, E2 a).</summary>
    public ModelSource Stop(string sourceId)
    {
        var entry = Require(sourceId);
        SourceProcess process;
        lock (_lock)
        {
            if (entry.Stored.Scope == SourceScopes.Network)
            {
                // Vertrag 0008, Regel 24.
                throw Control(NetworkControl);
            }

            process = entry.Process
                ?? throw Control("Der Hub hat diese Quelle nicht gestartet und stoppt sie deshalb nicht.");
        }

        _processes.Terminate(process);
        _store.DeleteProcess(sourceId);
        _log.Write($"Quelle {sourceId} gestoppt.");
        return Change(entry, () =>
        {
            entry.Process = null;
            entry.StartingSince = null;
            entry.State = SourceState.Stopped;
            entry.Detail = null;
            entry.Models = [];
            entry.StartFailed = false;
            entry.CheckedAt = _time.GetUtcNow();
        });
    }

    /// <summary>
    /// Der Takt des Dienstes, einmal je Sekunde: fragt alle Quellen alle 15 Sekunden, solange ein Client
    /// verbunden ist (Regel 13), und eine gerade gestartete alle zwei Sekunden, bis sie antwortet oder ihre
    /// Frist um ist (Regel 14) – das auch ohne Client, denn die Frist läuft so oder so.
    /// </summary>
    public async Task Tick(bool clientConnected)
    {
        // Läuft gerade eine Runde, ist dieser Takt nicht dran; der nächste kommt in einer Sekunde.
        if (!_asking.Wait(0))
        {
            return;
        }

        try
        {
            var now = _time.GetUtcNow();
            List<Entry> due;
            lock (_lock)
            {
                if (clientConnected && now - _lastRound >= SourceRules.Interval)
                {
                    _lastRound = now;
                    _lastStartingRound = now;
                    due = [.. _sources.Values];
                }
                else if (now - _lastStartingRound >= StartingInterval)
                {
                    _lastStartingRound = now;
                    due = [.. _sources.Values.Where(e => e.StartingSince is not null)];
                }
                else
                {
                    return;
                }
            }

            if (due.Count > 0)
            {
                await AskAllAsync(due, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            _log.Write($"Quellen: Abfrage gescheitert ({e.GetType().Name}).");
        }
        finally
        {
            _asking.Release();
        }
    }

    public void Dispose() => _asking.Dispose();

    /// <summary>Regel 11: legt für ein installiertes Ollama einmal eine Quelle an.</summary>
    private void Detect(IHost host)
    {
        if (_store.HasMark(OllamaMark) || host.Resolve("ollama") is not { } program)
        {
            return;
        }

        // Einmal reicht: nimmt der Nutzer die Quelle aus der Liste, kommt sie nicht beim nächsten Start wieder.
        _store.SetMark(OllamaMark);
        var kind = SourceCatalog.Find(OllamaSource.KindId)!;
        lock (_lock)
        {
            if (_sources.Values.Any(e => e.Stored.Kind == kind.Id))
            {
                return;
            }

            var id = ProjectRules.Unique(kind.Id, _sources.Keys);
            var entry = new Entry(New(id, kind, kind.Name, OllamaSource.DefaultEndpoint, program, ["serve"]));
            _sources[id] = entry;
            _store.SaveSource(entry.Stored);
        }

        _log.Write("Quelle ollama angelegt: Ollama ist installiert.");
    }

    private static ModelSource New(
        string id, SourceKind kind, string name, string endpoint, string? program, IReadOnlyList<string> arguments) =>
        new(id, kind.Id, name, endpoint, program, arguments, kind.Apis, kind.ToolCalls,
            SourceState.Unknown, null, null, false, [], null)
        {
            Scope = SourceRules.ScopeOf(endpoint),
        };

    /// <summary>
    /// Eine Quelle aus der Ablage in der Form, in der der Dienst sie führt; null, wenn sie die Prüfung nicht
    /// mehr besteht. Wo sie liegt, wird hier neu aus der Adresse abgeleitet.
    /// </summary>
    private static ModelSource? Loaded(ModelSource stored, SourceKind kind)
    {
        if (!kind.Declared)
        {
            return stored with
            {
                Apis = kind.Apis,
                ToolCalls = kind.ToolCalls,
                BasePath = null,
                KeyVariable = null,
                Scope = SourceScopes.Machine,
            };
        }

        if (SourceRules.NormalizeCompatibleEndpoint(stored.Endpoint, out _) is not { } endpoint
            || SourceRules.NormalizeBasePath(stored.BasePath, out _) is not { } basePath
            || SourceRules.ApisProblem(stored.Apis) is not null
            || (stored.KeyVariable is { } key && SourceRules.KeyVariableProblem(key) is not null
                && !SourceRules.KeptKeyVariable(key)))
        {
            return null;
        }

        var scope = SourceRules.ScopeOf(endpoint);
        return stored with
        {
            Endpoint = endpoint,
            BasePath = basePath,
            Scope = scope,
            Program = scope == SourceScopes.Network ? null : stored.Program,
            Arguments = scope == SourceScopes.Network ? [] : stored.Arguments,
        };
    }

    private List<Entry> Entries()
    {
        lock (_lock)
        {
            return [.. _sources.Values];
        }
    }

    /// <summary>Fragt die Quellen nebeneinander; immer nur eine Runde zur selben Zeit.</summary>
    private async Task AskAsync(IReadOnlyList<Entry> entries, CancellationToken cancellationToken)
    {
        await _asking.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await AskAllAsync(entries, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _asking.Release();
        }
    }

    /// <summary>Nur mit der Sperre <see cref="_asking"/> in der Hand aufrufen.</summary>
    private Task AskAllAsync(IReadOnlyList<Entry> entries, CancellationToken cancellationToken) =>
        Task.WhenAll(entries.Select(entry => AskOneAsync(entry, cancellationToken)));

    private async Task AskOneAsync(Entry entry, CancellationToken cancellationToken)
    {
        string endpoint;
        string? basePath;
        SourceKind kind;
        lock (_lock)
        {
            if (entry.Stored.Scope != SourceScopes.Machine)
            {
                // Vertrag 0008, Regel 20: eine Quelle im Netz bekommt keine Anfrage vom Hub.
                return;
            }

            endpoint = entry.Stored.Endpoint;
            basePath = entry.Stored.BasePath;
            kind = SourceCatalog.Find(entry.Stored.Kind)!;
        }

        var answers = new Dictionary<string, SourceAnswer>(StringComparer.Ordinal);
        foreach (var path in kind.PathsOf(basePath))
        {
            var answer = await _probe.GetAsync(endpoint, path, cancellationToken).ConfigureAwait(false);
            if (answer is null)
            {
                if (answers.Count == 0)
                {
                    // Der erste Pfad entscheidet: wer dort stumm bleibt, wird nicht weiter gefragt.
                    break;
                }

                continue;
            }

            answers[path] = answer;
        }

        var reading = kind.Read(answers);
        var process = entry.Process;
        var alive = process is not null && _processes.IsAlive(process);
        var owner = reading.Alive ? null : _processes.PortOwner(SourceRules.Port(endpoint));
        var gone = process is not null && !alive;
        if (gone)
        {
            _store.DeleteProcess(entry.Stored.Id);
        }

        var ended = false;
        Change(entry, () =>
        {
            // Inzwischen hat jemand die Adresse geändert: diese Antwort gilt der alten.
            if (entry.Stored.Endpoint != endpoint || entry.Stored.BasePath != basePath)
            {
                return;
            }

            var now = _time.GetUtcNow();
            var wasStarting = entry.StartingSince is not null;
            if (gone && ReferenceEquals(entry.Process, process))
            {
                entry.Process = null;
                entry.StartingSince = null;
            }

            entry.CheckedAt = now;
            if (reading.Ready)
            {
                entry.State = SourceState.Running;
                entry.Detail = null;
                entry.Version = reading.Version;
                entry.Models = reading.Models;
                entry.StartingSince = null;
                entry.StartFailed = false;
            }
            else if (reading.Alive)
            {
                entry.State = reading.Loading ? SourceState.Starting : SourceState.Failed;
                entry.Detail = reading.Detail;
                entry.Models = [];
                entry.StartFailed = false;
                if (!reading.Loading)
                {
                    entry.StartingSince = null;
                }
            }
            else if (wasStarting && gone)
            {
                entry.State = SourceState.Failed;
                entry.Detail = WithTail("Der Prozess hat sich beendet", entry);
                entry.Models = [];
                entry.StartFailed = true;
                ended = true;
            }
            else if (entry.StartingSince is { } since)
            {
                if (now - since > SourceRules.StartLimit)
                {
                    var seconds = ((int)SourceRules.StartLimit.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                    entry.State = SourceState.Failed;
                    entry.Detail = WithTail($"antwortet nach {seconds} Sekunden nicht", entry);
                    entry.StartingSince = null;
                    entry.StartFailed = true;
                    ended = true;
                }
            }
            else if (entry.StartFailed)
            {
                // Der Grund des gescheiterten Starts bleibt stehen, bis jemand neu startet oder die Quelle antwortet.
            }
            else
            {
                entry.State = SourceState.Stopped;
                entry.Detail = owner is null
                    ? null
                    : $"antwortet nicht; Port {SourceRules.Port(endpoint).ToString(CultureInfo.InvariantCulture)} hält {owner}";
                entry.Version = null;
                entry.Models = [];
            }
        });

        if (ended)
        {
            _log.Write($"Quelle {entry.Stored.Id}: Start gescheitert.");
        }
    }

    /// <summary>Ändert eine Quelle und sagt es weiter, wenn sich für einen Client etwas geändert hat.</summary>
    private ModelSource Change(Entry entry, Action change)
    {
        ModelSource before, after;
        lock (_lock)
        {
            before = Snapshot(entry);
            change();
            after = Snapshot(entry);
        }

        if (!Same(before, after))
        {
            OnSourceChanged?.Invoke(after);
        }

        return after;
    }

    private ModelSource Publish(Entry entry)
    {
        ModelSource snapshot;
        lock (_lock)
        {
            snapshot = Snapshot(entry);
        }

        OnSourceChanged?.Invoke(snapshot);
        return snapshot;
    }

    private ModelSource Snapshot(Entry entry)
    {
        var snapshot = entry.Stored with
        {
            State = entry.State,
            StateDetail = entry.Stored.Scope == SourceScopes.Network ? SourceRules.NetworkDetail : entry.Detail,
            Version = entry.Version,
            Managed = entry.Process is not null,
            Models = entry.Models,
            CheckedAt = entry.CheckedAt,
        };
        if (snapshot.Kind != SourceRules.CompatibleKind)
        {
            return snapshot;
        }

        // Vertrag 0009, Regel 6: ein gespeicherter Schlüssel geht der Variable vor. Den Wert sieht diese Klasse nie.
        var (state, setAt) = StoredKey?.Invoke(snapshot.Id) ?? (StoredKeyState.Missing, null);
        var stored = state != StoredKeyState.Missing;
        var origin = SecretRules.Origin(stored, snapshot.KeyVariable);
        return snapshot with
        {
            Key = origin,
            KeySetAt = stored ? setAt : null,
            KeyProblem = state switch
            {
                StoredKeyState.Locked => SecretRules.LockedProblem,
                StoredKeyState.Unreadable => SecretRules.UnreadableProblem,
                _ when origin == SourceKeyOrigin.Variable
                    && snapshot.KeyVariable is { } variable
                    && ReadVariable is { } read
                    && string.IsNullOrEmpty(read(variable)) => SecretRules.VariableMissing(variable),
                _ => null,
            },
        };
    }

    /// <summary>Gleich für einen Client? Der Zeitpunkt der letzten Abfrage zählt nicht (Mitteilung source.changed).</summary>
    private static bool Same(ModelSource a, ModelSource b) =>
        a.Name == b.Name
        && a.Endpoint == b.Endpoint
        && a.BasePath == b.BasePath
        && a.Scope == b.Scope
        && a.KeyVariable == b.KeyVariable
        && a.Key == b.Key
        && a.KeySetAt == b.KeySetAt
        && a.KeyProblem == b.KeyProblem
        && a.ToolCalls == b.ToolCalls
        && a.Apis.SequenceEqual(b.Apis)
        && a.Program == b.Program
        && a.Arguments.SequenceEqual(b.Arguments)
        && a.State == b.State
        && a.StateDetail == b.StateDetail
        && a.Version == b.Version
        && a.Managed == b.Managed
        && a.Models.SequenceEqual(b.Models);

    private Entry Require(string sourceId)
    {
        lock (_lock)
        {
            return _sources.TryGetValue(sourceId, out var entry)
                ? entry
                : throw new RpcException(ErrorCodes.SourceInvalid, $"Quelle unbekannt: {sourceId}");
        }
    }

    /// <summary>
    /// Eine Adresse trägt eine Quelle; nur zwei der Art <c>compatible</c> dürfen sie teilen, wenn ihr
    /// Grundpfad verschieden ist (ein Dienst mit mehreren Sprachen unter eigenen Pfaden).
    /// </summary>
    private void RequireFreeEndpoint(ModelSource source, string? except)
    {
        if (_sources.Values.FirstOrDefault(e =>
                e.Stored.Id != except
                && e.Stored.Endpoint == source.Endpoint
                && (e.Stored.BasePath is null || source.BasePath is null || e.Stored.BasePath == source.BasePath)) is { } other)
        {
            var where = source.BasePath is null || other.Stored.BasePath is null
                ? source.Endpoint
                : SourceRules.BaseUrl(source.Endpoint, source.BasePath);
            throw Invalid("endpoint", $"Auf {where} steht schon die Quelle {other.Stored.Id}.");
        }
    }

    private static void RequireNoDeclaredFields(string? basePath, string? keyVariable, IReadOnlyList<string>? apis, bool? toolCalls)
    {
        var field = basePath is not null ? "basePath"
            : keyVariable is not null ? "keyVariable"
            : apis is not null ? "apis"
            : toolCalls is not null ? "toolCalls"
            : null;
        if (field is not null)
        {
            throw Invalid(field, $"{field} gibt es nur bei der Art {SourceRules.CompatibleKind}; bei den anderen steht fest, was sie sprechen.");
        }
    }

    /// <summary>Vertrag 0008, Regel 24: eine Quelle im Netz hat kein Programm.</summary>
    private static void RequireNoProgramInNetwork(ModelSource source)
    {
        if (source.Scope == SourceScopes.Network && (source.Program is not null || source.Arguments.Count > 0))
        {
            throw Invalid("program", "Eine Quelle im Netz startet der Hub nicht: sie hat kein Programm und keine Argumente.");
        }
    }

    private static string CheckCompatibleEndpoint(string? endpoint) =>
        SourceRules.NormalizeCompatibleEndpoint(endpoint, out var problem) ?? throw Invalid("endpoint", problem!);

    private static string CheckBasePath(string? basePath) =>
        SourceRules.NormalizeBasePath(basePath, out var problem) ?? throw Invalid("basePath", problem!);

    /// <summary>Der Name der Schlüsselvariable; leer oder fehlend heißt: ohne Schlüssel.</summary>
    private static string? CheckKeyVariable(string? keyVariable)
    {
        if (string.IsNullOrWhiteSpace(keyVariable))
        {
            return null;
        }

        var name = keyVariable.Trim();
        return SourceRules.KeyVariableProblem(name) is { } problem ? throw Invalid("keyVariable", problem) : name;
    }

    private static IReadOnlyList<string> CheckApis(IReadOnlyList<string> apis) =>
        SourceRules.ApisProblem(apis) is { } problem ? throw Invalid("apis", problem) : [.. apis];

    private static string CheckName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length is > 0 and <= MaxNameLength
            ? trimmed
            : throw Invalid("name", $"Der Name braucht 1 bis {MaxNameLength.ToString(CultureInfo.InvariantCulture)} Zeichen.");
    }

    private static string CheckEndpoint(string? endpoint) =>
        SourceRules.NormalizeEndpoint(endpoint, out var problem) ?? throw Invalid("endpoint", problem!);

    private static string? CheckProgram(string? program)
    {
        if (string.IsNullOrWhiteSpace(program))
        {
            return null;
        }

        var path = program.Trim();
        if (!Path.IsPathFullyQualified(path))
        {
            throw Invalid("program", $"Das Programm braucht seinen vollständigen Pfad: {path}");
        }

        return File.Exists(path) ? path : throw Invalid("program", $"Programm fehlt: {path}");
    }

    private static IReadOnlyList<string> CheckArguments(IReadOnlyList<string> arguments)
    {
        if (SourceRules.FindSecretArgument(arguments) is { } secret)
        {
            throw Invalid("arguments", $"Das Argument {secret} trägt einen Zugang; der Hub speichert keine Zugangsdaten.");
        }

        return [.. arguments];
    }

    private static RpcException Invalid(string field, string message) =>
        new(ErrorCodes.SourceInvalid, message, JsonSerializer.SerializeToElement(new FieldData(field), ProtocolJson.Default.FieldData));

    private static RpcException Control(string reason) =>
        new(ErrorCodes.SourceControl, reason, JsonSerializer.SerializeToElement(new ReasonData(reason), ProtocolJson.Default.ReasonData));

    private static long Length(string file)
    {
        try
        {
            return File.Exists(file) ? new FileInfo(file).Length : 0;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    /// <summary>Der Grund, gefolgt vom Ende dessen, was die Quelle seit ihrem Start geschrieben hat (Regel 14).</summary>
    private string WithTail(string reason, Entry entry)
    {
        var tail = Tail(LogFile(entry.Stored.Id), entry.LogOffset);
        return tail.Length == 0 ? reason : $"{reason}: {tail}";
    }

    private static string Tail(string file, long offset)
    {
        const int Limit = 4096;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var start = Math.Max(Math.Min(offset, stream.Length), stream.Length - Limit);
            stream.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[(int)(stream.Length - start)];
            stream.ReadExactly(buffer);
            var lines = Encoding.UTF8.GetString(buffer)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var text = string.Join(" | ", lines.TakeLast(3));
            return text.Length <= 300 ? text : text[^300..];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private sealed class Entry(ModelSource stored)
    {
        public ModelSource Stored { get; set; } = stored;

        public SourceState State { get; set; } = SourceState.Unknown;

        public string? Detail { get; set; }

        public string? Version { get; set; }

        public IReadOnlyList<SourceModel> Models { get; set; } = [];

        public DateTimeOffset? CheckedAt { get; set; }

        /// <summary>Der Prozess, den der Hub gestartet hat; null, wenn die Quelle anders läuft oder gar nicht.</summary>
        public SourceProcess? Process { get; set; }

        /// <summary>Gesetzt von <c>source.start</c>, bis die Quelle antwortet oder der Start scheitert.</summary>
        public DateTimeOffset? StartingSince { get; set; }

        /// <summary>Der letzte Start ist gescheitert; sein Grund steht in <see cref="Detail"/>.</summary>
        public bool StartFailed { get; set; }

        /// <summary>So lang war die Protokolldatei vor dem Start; was danach kommt, gehört zu ihm.</summary>
        public long LogOffset { get; set; }

        /// <summary>Die Adresse ist neu: was über die alte bekannt war, gilt nicht mehr.</summary>
        public void Forget()
        {
            State = SourceState.Unknown;
            Detail = null;
            Version = null;
            Models = [];
            CheckedAt = null;
            StartFailed = false;
        }
    }
}
