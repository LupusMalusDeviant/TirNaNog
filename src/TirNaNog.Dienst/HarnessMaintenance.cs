using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Was <see cref="HarnessMaintenance"/> dem Verzeichnis je CLI zur Verwaltung sagt.</summary>
public sealed record HarnessFacts(string? Way, IReadOnlyList<HarnessWay> Ways, string? Latest, DateTimeOffset? LatestCheckedAt);

/// <summary>
/// Der Auftrag an den Sitzungsverwalter, einen freigegebenen Plan zu starten. Nur
/// <see cref="HarnessMaintenance"/> baut ihn, und nur aus einem Plan von <see cref="MaintenanceRules"/>.
/// </summary>
/// <param name="Name">Der Name der CLI, für den Titel der Sitzung.</param>
/// <param name="Program">Der volle Pfad des Programms, das die Befehlszeile anführt.</param>
/// <param name="KeyVariables">Schlüsselvariablen der CLI, die zu denen des Abo-Schutzes dazukommen.</param>
/// <param name="Adapter">Deutet nur Ausgabe und Ruhe; in einer Verwaltungssitzung läuft keine CLI mit Signalen.</param>
internal sealed record MaintenanceStart(
    MaintenancePlan Plan, string Name, string Program, IReadOnlyList<string> KeyVariables, IHarnessAdapter Adapter, int Cols, int Rows);

/// <summary>
/// Die Verwaltung der CLIs (Vertrag 0008, Teil B): zeigt den Plan, startet ihn nach der Freigabe als
/// sichtbare Sitzung, merkt sich den Weg einer CLI und fragt auf Wunsch den Paketverwalter nach der neuesten
/// Fassung. Die einzige Klasse, die einen Verwaltungsbefehl startet – und nur die Befehlszeile, die
/// <see cref="MaintenanceRules"/> in dem Moment baut und die der Plan gezeigt hat.
/// </summary>
public sealed class HarnessMaintenance
{
    /// <summary>So lange wartet der Dienst höchstens auf die Auskunft eines Paketverwalters (Regel 17).</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Unter dieser Variable liegt der Ordner <c>npm</c>, in den <c>npm install --global</c> unter Windows
    /// Programme legt, wenn niemand das verstellt hat. Liegt eine CLI dort, ist ihr Weg <c>npm</c> (Regel 10).
    /// </summary>
    public const string NpmParentVariable = "APPDATA";

    private readonly Lock _lock = new();
    private readonly Lock _runLock = new();
    private readonly SqliteHarnessStore _store;
    private readonly HarnessDirectory _directory;
    private readonly SessionManager _sessions;
    private readonly IHost _host;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private readonly Dictionary<string, Kept> _kept = new(StringComparer.Ordinal);

    /// <param name="host">Womit Programme gefunden und Auskünfte geholt werden; null: es gibt keinen Paketverwalter.</param>
    public HarnessMaintenance(
        SqliteHarnessStore store, HarnessDirectory directory, SessionManager sessions, IHost? host, TimeProvider time, HubLog log)
    {
        _store = store;
        _directory = directory;
        _sessions = sessions;
        _host = host ?? new HarnessDirectory.NoHost();
        _time = time;
        _log = log;
        foreach (var (id, way, latest, checkedAt) in store.LoadUpkeep())
        {
            _kept[id] = new Kept(way, latest, checkedAt);
        }

        directory.Facts = Facts;
        directory.Forgotten = Forget;
        sessions.MaintenanceEnded = Ended;
    }

    /// <summary>
    /// Baut den Plan und führt nichts aus (<c>harness.plan</c>, Regel 8). Eine unbekannte CLI ist der Fehler
    /// -32016; alles andere, das im Weg steht, sagt der Plan selbst.
    /// </summary>
    public MaintenancePlan Plan(HarnessPlanParams parameters)
    {
        // Ein Plan aus einem Stand von vor einer Minute wäre gleich veraltet.
        _sessions.Rescan();
        return Build(parameters.HarnessId, parameters.Action, parameters.Way).Plan;
    }

    /// <summary>
    /// Die Freigabe (<c>harness.run</c>, Regeln 8 und 9): baut den Plan neu und startet seine Befehlszeile
    /// nur, wenn sie die gezeigte ist. Sonst -32018; führt der Hub gar nichts aus, -32017 mit dem Grund.
    /// </summary>
    public Session Run(HarnessRunParams parameters)
    {
        // Nacheinander: zwei Freigaben für dieselbe CLI dürfen nicht beide die Sperre passieren.
        lock (_runLock)
        {
            _sessions.Rescan();
            var (plan, adapter, info) = Build(parameters.HarnessId, parameters.Action, parameters.Way);
            if (plan.Command is not { } command)
            {
                throw Blocked(plan.Blocked ?? plan.Manual ?? "Der Hub führt dafür nichts aus.");
            }

            if (!MaintenanceRules.SameCommand(parameters.Command, command))
            {
                var reason = "Der Plan ist veraltet: der Hub würde jetzt „" + string.Join(' ', command)
                    + "“ ausführen, freigegeben wurde etwas anderes. Lass dir den Plan neu zeigen.";
                throw new RpcException(
                    ErrorCodes.MaintenancePlanStale, reason, RpcConnection.ToElement(new ReasonData(reason), ProtocolJson.Default.ReasonData));
            }

            var own = plan.Way == MaintenanceWays.Own;
            if (own && SubscriptionGuard.FindHeadlessSwitch([.. command.Skip(1)]) is { } headless)
            {
                // Zweite Sicherung des Abo-Schutzes (ADR 0001); die Prüfung der Beschreibung ist die erste.
                throw Blocked($"Der eigene Befehl von {adapter.Name} verlangt einen Headless-Start ({headless}); verweigert.");
            }

            var program = (own ? info.Path : _host.Resolve(command[0]))
                ?? throw Blocked($"{command[0]} ist auf diesem Rechner nicht zu finden.");
            var session = _sessions.StartMaintenance(new MaintenanceStart(
                plan,
                adapter.Name,
                program,
                adapter.Upkeep.KeyVariables,
                new CliAdapter(adapter.Id, adapter.Name, program, _host),
                parameters.Cols,
                parameters.Rows));
            _log.Write($"harness.run: {plan.HarnessId} {Word(plan.Action)} über {plan.Way}, Sitzung {session.Id}");
            return session;
        }
    }

    /// <summary>
    /// Der Nutzer nennt den Weg, auf dem eine CLI installiert ist, oder nimmt die Angabe zurück
    /// (<c>harness.setWay</c>, Regel 10). Es geht nur ein Weg, für den die CLI ein Paket nennt.
    /// </summary>
    public Harness SetWay(string harnessId, string? way)
    {
        var (adapter, _) = Find(harnessId);
        way = string.IsNullOrWhiteSpace(way) ? null : way.Trim();
        if (way is not null)
        {
            if (!MaintenanceWays.Packaged.Contains(way, StringComparer.Ordinal))
            {
                throw HarnessDirectory.Invalid("way", $"„{way}“ ist kein Weg, auf dem eine CLI installiert sein kann. Es gibt npm und winget.");
            }

            if (adapter.Upkeep.Ways.FirstOrDefault(named => named.Way == way) is not { } named)
            {
                throw HarnessDirectory.Invalid("way", $"Für {adapter.Name} ist kein Paket für {way} genannt.");
            }

            if (MaintenanceRules.PackageProblem(way, named.Package) is { } problem)
            {
                throw HarnessDirectory.Invalid("way", problem);
            }
        }

        bool changed;
        lock (_lock)
        {
            var kept = _kept.GetValueOrDefault(harnessId, Kept.Nothing);
            changed = kept.Way != way;
            if (changed)
            {
                Keep(harnessId, kept with { Way = way });
            }
        }

        var harness = Listed(harnessId);
        if (changed)
        {
            _log.Write($"harness.setWay: {harnessId} {way ?? "zurückgenommen"}");
            _directory.OnChanged?.Invoke(harness);
        }

        return harness;
    }

    /// <summary>
    /// Fragt den Paketverwalter nach der neuesten Fassung und merkt sie sich (<c>harness.check</c>, Regel 17):
    /// ohne Terminal, höchstens 20 Sekunden. Eine Anfrage an die Paketquelle, keine an einen Modell-Anbieter.
    /// Ohne bekannten Weg über einen Paketverwalter gibt es keine Auskunft: -32017 mit dem Grund.
    /// </summary>
    public Harness Check(string harnessId)
    {
        var (adapter, info) = Find(harnessId);
        if (info.Disabled || !info.Installed)
        {
            throw Blocked(AdapterCatalog.Missing(adapter, info));
        }

        var subject = Subject(adapter, info, Tools());
        if (subject.KnownWay is not { } way)
        {
            // Regel 17: ohne Paketverwalter gibt es keine Auskunft; „Aktualisieren" sagt dann selbst, ob es etwas gab.
            var nameable = MaintenanceRules.NameableWays(subject);
            throw Blocked(nameable.Count == 0
                ? $"{adapter.Name} nennt kein Paket bei npm oder winget; nach der neuesten Fassung kann der Hub dort nicht "
                    + "fragen. Ob es etwas Neues gibt, sagt das Aktualisieren selbst."
                : $"Der Hub weiß nicht, auf welchem Weg {adapter.Name} installiert ist; ohne Weg gibt es keine Auskunft. "
                    + $"Nennen mit: tirnanog cli way {harnessId} {(nameable.Count == 1 ? nameable[0] : $"<{string.Join('|', nameable)}>")}");
        }

        if (MaintenanceRules.Ways(subject).FirstOrDefault(candidate => candidate.Way == way) is not { Package: { } package } named)
        {
            throw Blocked($"Für {adapter.Name} ist kein Paket für {way} genannt.");
        }

        if (!named.Available || _host.Resolve(way) is not { } tool)
        {
            throw Blocked(named.Problem ?? $"{way} ist auf diesem Rechner nicht zu finden.");
        }

        var command = MaintenanceRules.CheckCommand(way, package);
        var output = _host.Query(tool, [.. command.Skip(1)], CheckTimeout);
        if (MaintenanceRules.ParseLatest(way, package, output, info.Version) is not { } latest)
        {
            throw Blocked(
                $"{way} hat für {package} keine Fassung genannt: keine Antwort in {CheckTimeout.TotalSeconds:0} Sekunden "
                + "oder eine Ausgabe, die der Hub nicht deuten kann.");
        }

        lock (_lock)
        {
            Keep(harnessId, _kept.GetValueOrDefault(harnessId, Kept.Nothing) with { Latest = latest, CheckedAt = _time.GetUtcNow() });
        }

        _log.Write($"harness.check: {harnessId} über {way}");
        var harness = Listed(harnessId);
        _directory.OnChanged?.Invoke(harness);
        return harness;
    }

    /// <summary>Für die Liste der CLIs: je Kennung Weg, Wege und die gemerkte neueste Fassung.</summary>
    private Dictionary<string, HarnessFacts> Facts(IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> detected)
    {
        var tools = Tools();
        var facts = new Dictionary<string, HarnessFacts>(StringComparer.Ordinal);
        foreach (var (adapter, info) in detected)
        {
            var subject = Subject(adapter, info, tools);
            Kept kept;
            lock (_lock)
            {
                kept = _kept.GetValueOrDefault(adapter.Id, Kept.Nothing);
            }

            facts[adapter.Id] = new HarnessFacts(subject.KnownWay, MaintenanceRules.Ways(subject), kept.Latest, kept.CheckedAt);
        }

        return facts;
    }

    /// <summary>Die CLI ist aus dem Verzeichnis genommen: was zu ihr gemerkt war, geht mit.</summary>
    private void Forget(string harnessId)
    {
        lock (_lock)
        {
            if (_kept.Remove(harnessId))
            {
                _store.SaveUpkeep(harnessId, null, null, null);
            }
        }
    }

    /// <summary>
    /// Eine Verwaltungssitzung ist zu Ende (Regel 13): die CLI neu lesen und melden. Nach einem gelungenen
    /// Installieren merkt sich der Dienst den Weg; ist die CLI nicht mehr da, vergisst er ihn. Gescheitertes
    /// versucht er nicht noch einmal.
    /// </summary>
    private void Ended(Session ended)
    {
        if (ended.Maintenance is not { } maintenance)
        {
            return;
        }

        _sessions.Rescan();
        var found = _sessions.Harnesses().FirstOrDefault(h => h.Adapter.Id == maintenance.HarnessId);
        var succeeded = ended is { State: SessionState.Exited, ExitCode: 0 };
        lock (_lock)
        {
            var kept = _kept.GetValueOrDefault(maintenance.HarnessId, Kept.Nothing);
            if (succeeded
                && maintenance.Action == MaintenanceAction.Install
                && MaintenanceWays.Packaged.Contains(maintenance.Way, StringComparer.Ordinal))
            {
                Keep(maintenance.HarnessId, kept with { Way = maintenance.Way });
            }
            else if (found.Info is { Installed: false, Disabled: false } && kept.Way is not null)
            {
                Keep(maintenance.HarnessId, kept with { Way = null });
            }
        }

        _log.Write(
            $"harness.run beendet: {maintenance.HarnessId} {Word(maintenance.Action)} über {maintenance.Way}, "
            + (succeeded ? "gelungen" : $"gescheitert ({ended.StateDetail ?? "ohne Angabe"})"));
        if (_directory.List().FirstOrDefault(h => h.Id == maintenance.HarnessId) is { } harness)
        {
            _directory.OnChanged?.Invoke(harness);
        }
    }

    /// <summary>Der Plan, wie die Regeln ihn in diesem Moment bauen, mit der CLI, für die er gilt.</summary>
    private (MaintenancePlan Plan, IHarnessAdapter Adapter, HarnessInfo Info) Build(
        string harnessId, MaintenanceAction action, string? way)
    {
        var (adapter, info) = Find(harnessId);
        var running = _sessions.List(includeEnded: false).Where(session => session.HarnessId == harnessId).ToList();
        var plan = MaintenanceRules.Plan(
            Subject(adapter, info, Tools()),
            action,
            string.IsNullOrWhiteSpace(way) ? null : way.Trim(),
            [.. running.Select(session => session.Id)],
            maintaining: running.Any(session => session.Maintenance is not null));
        return (plan, adapter, info);
    }

    private MaintenanceSubject Subject(IHarnessAdapter adapter, HarnessInfo info, IReadOnlyList<string> tools)
    {
        var upkeep = adapter.Upkeep;
        string? stored;
        lock (_lock)
        {
            stored = _kept.GetValueOrDefault(adapter.Id)?.Way;
        }

        // Regel 10: bekannt ist der Weg, wenn der Hub ihn sich gemerkt hat (er hat selbst installiert, oder
        // der Nutzer hat ihn genannt) oder wenn der Fundort ihn zeigt. Sonst rät der Hub nicht.
        var known = info.Installed ? stored ?? MaintenanceRules.WayOfLocation(info.Path, NpmFolder()) : null;
        return new MaintenanceSubject(
            adapter.Id,
            adapter.Name,
            upkeep.Homepage,
            upkeep.Program,
            info.Installed,
            !info.Disabled,
            known,
            upkeep.Ways,
            upkeep.UpdateArguments,
            upkeep.UninstallArguments,
            tools);
    }

    /// <summary>Die Paketverwalter, die auf dem Rechner zu finden sind.</summary>
    private List<string> Tools() =>
        [.. MaintenanceWays.Packaged.Where(way => _host.Resolve(way) is not null)];

    private string? NpmFolder() =>
        _host.GetVariable(NpmParentVariable) is { Length: > 0 } parent ? parent.TrimEnd('\\', '/') + "\\npm" : null;

    /// <summary>Die CLI mit ihrem Adapter; eine unbekannte oder ungültig beschriebene ist der Fehler -32016.</summary>
    private (IHarnessAdapter Adapter, HarnessInfo Info) Find(string harnessId)
    {
        foreach (var (adapter, info) in _sessions.Harnesses())
        {
            if (adapter.Id == harnessId)
            {
                return (adapter, info);
            }
        }

        throw HarnessDirectory.Invalid(
            "harnessId",
            _directory.List().FirstOrDefault(h => h.Id == harnessId) is { Problem: { } problem }
                ? $"Die Beschreibung von „{harnessId}“ ist ungültig; der Hub benutzt sie nicht: {problem}"
                : $"Eine CLI „{harnessId}“ kennt der Hub nicht.");
    }

    private Harness Listed(string harnessId) => _directory.List().First(h => h.Id == harnessId);

    /// <summary>Nur unter <see cref="_lock"/>.</summary>
    private void Keep(string harnessId, Kept kept)
    {
        if (kept == Kept.Nothing)
        {
            _kept.Remove(harnessId);
        }
        else
        {
            _kept[harnessId] = kept;
        }

        _store.SaveUpkeep(harnessId, kept.Way, kept.Latest, kept.CheckedAt);
    }

    private static string Word(MaintenanceAction action) => action switch
    {
        MaintenanceAction.Install => "install",
        MaintenanceAction.Update => "update",
        _ => "remove",
    };

    private static RpcException Blocked(string reason) => new(
        ErrorCodes.HarnessBlocked, reason, JsonSerializer.SerializeToElement(new ReasonData(reason), ProtocolJson.Default.ReasonData));

    /// <param name="Way">Der gemerkte Weg; null: keiner.</param>
    private sealed record Kept(string? Way, string? Latest, DateTimeOffset? CheckedAt)
    {
        public static Kept Nothing { get; } = new(null, null, null);
    }
}
