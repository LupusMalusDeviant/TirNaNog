using System.Buffers;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Das Verzeichnis der CLIs (Vertrag 0008, Teil A): die eingebauten Adapter, dazu je eine aus jeder
/// gültigen Beschreibung – aus dem Katalog neben dem Programm und aus dem, was der Nutzer aufgenommen hat.
/// Trägt eine eigene Beschreibung die Kennung eines Katalogeintrags, gilt die eigene. Startet nichts und
/// installiert nichts; es sagt nur, welche CLIs es gibt.
/// </summary>
public sealed class HarnessDirectory
{
    /// <summary>So viele Dateien liest der Dienst höchstens aus dem Katalog.</summary>
    public const int MaxCatalogFiles = 200;

    /// <summary>So viele eigene Beschreibungen nimmt der Dienst höchstens auf.</summary>
    public const int MaxOwn = 100;

    private static readonly HarnessCapabilities Nothing = new(Signals: false, Resume: false, Usage: false);

    private static readonly SearchValues<char> FieldCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.");

    private readonly Lock _lock = new();
    private readonly SqliteHarnessStore _store;
    private readonly IReadOnlyList<IHarnessAdapter> _builtIn;
    private readonly IHost _host;
    private readonly HubLog _log;
    private readonly Dictionary<string, Entry> _catalog = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> _own = new(StringComparer.Ordinal);
    private readonly HashSet<string> _disabled = new(StringComparer.Ordinal);
    private IReadOnlyList<IHarnessAdapter> _adapters;

    /// <param name="builtIn">Die Adapter im Code; ihre Kennungen kann keine Beschreibung tragen.</param>
    /// <param name="host">Womit die Adapter Programme finden; null: keine beschriebene CLI gilt als installiert.</param>
    public HarnessDirectory(
        SqliteHarnessStore store, IReadOnlyList<IHarnessAdapter> builtIn, IHost? host, HubOptions options, HubLog log)
    {
        _store = store;
        _builtIn = builtIn;
        _host = host ?? new NoHost();
        _log = log;
        ReadCatalog(options.CliCatalog);
        foreach (var (id, text) in store.LoadAll())
        {
            _own[id] = Read(text, HarnessOrigin.Own, id);
        }

        _disabled.UnionWith(store.LoadDisabled());
        _adapters = Build();
    }

    /// <summary>Ob die CLI angeschaltet ist. Eine Kennung, die der Hub nicht kennt, ist nicht abgeschaltet.</summary>
    public bool IsEnabled(string harnessId)
    {
        lock (_lock)
        {
            return !_disabled.Contains(harnessId);
        }
    }

    /// <summary>Die Adapter, die jetzt gelten: erst die eingebauten, dann die beschriebenen nach Namen.</summary>
    public IReadOnlyList<IHarnessAdapter> Adapters
    {
        get
        {
            lock (_lock)
            {
                return _adapters;
            }
        }
    }

    /// <summary>Gerufen, wenn sich die Liste der Adapter geändert hat; wer sie hält, liest die CLIs danach neu.</summary>
    public Action<IReadOnlyList<IHarnessAdapter>>? AdaptersChanged { get; set; }

    /// <summary>Die Adapter mit dem, was über ihre CLI bekannt ist.</summary>
    public Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>>? Detected { get; set; }

    /// <summary>Die laufenden Sitzungen; solange eine der CLI läuft, lässt sie sich nicht vergessen (Regel 16).</summary>
    public Func<IReadOnlyList<Session>>? Running { get; set; }

    public Action<Harness>? OnChanged { get; set; }

    public Action<string>? OnRemoved { get; set; }

    /// <summary>
    /// Was die Verwaltung je CLI weiß (Teil B): Weg, Wege, neueste Fassung. Fehlt das, nennt die Liste
    /// nichts davon.
    /// </summary>
    public Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>, IReadOnlyDictionary<string, HarnessFacts>>? Facts { get; set; }

    /// <summary>Gerufen, wenn eine CLI ganz aus dem Verzeichnis fällt: was sonst zu ihr gemerkt ist, geht mit.</summary>
    public Action<string>? Forgotten { get; set; }

    /// <summary>
    /// Jede CLI, die der Hub kennt: auch die nicht installierten, und die mit einer ungültigen Beschreibung
    /// samt ihrem Grund (Regel 3).
    /// </summary>
    public IReadOnlyList<Harness> List()
    {
        var detected = Detected?.Invoke() ?? [];
        List<Entry> described;
        HashSet<string> disabled;
        lock (_lock)
        {
            described = Effective();
            disabled = new HashSet<string>(_disabled, StringComparer.Ordinal);
        }

        var byId = described.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        var facts = Facts?.Invoke(detected);
        var harnesses = new List<Harness>();
        foreach (var (adapter, info) in detected)
        {
            byId.TryGetValue(adapter.Id, out var entry);
            if (adapter is DescribedAdapter && entry?.Adapter is null)
            {
                // Zwischen zwei Aufrufen vergessen oder ersetzt: die Liste der Adapter ist einen Moment älter.
                continue;
            }

            byId.Remove(adapter.Id);
            HarnessFacts? known = null;
            facts?.TryGetValue(adapter.Id, out known);
            harnesses.Add(new Harness(adapter.Id, adapter.Name, info.Installed, info.Version, info.Path, adapter.Capabilities)
            {
                Origin = entry?.Origin ?? HarnessOrigin.BuiltIn,
                Enabled = !disabled.Contains(adapter.Id),
                Homepage = entry?.Homepage ?? adapter.Upkeep.Homepage,
                Way = known?.Way,
                Ways = known?.Ways,
                Latest = known?.Latest,
                LatestCheckedAt = known?.LatestCheckedAt,
            });
        }

        // Was übrig ist, hat keinen Adapter: die Beschreibung ist ungültig und wird nicht benutzt.
        foreach (var entry in byId.Values.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Id, StringComparer.Ordinal))
        {
            harnesses.Add(new Harness(entry.Id, entry.Name, Installed: false, Version: null, Path: null, Nothing)
            {
                Origin = entry.Origin,
                Enabled = !disabled.Contains(entry.Id),
                Homepage = entry.Homepage,
                Problem = entry.Problem ?? "Die CLI wird noch gelesen.",
            });
        }

        return harnesses;
    }

    /// <summary>
    /// Nimmt eine Beschreibung auf oder ersetzt die eigene dieser Kennung (<c>harness.describe</c>). Eine
    /// ungültige wird nicht abgelegt: Fehler -32016 mit Feld und Grund.
    /// </summary>
    public Harness Describe(string text)
    {
        var reading = HarnessDescriptionRules.Parse(text);
        if (reading.Description is not { } description)
        {
            var problem = reading.Problem ?? "Die Beschreibung ist ungültig.";
            throw Invalid(FieldOf(problem), problem);
        }

        IReadOnlyList<IHarnessAdapter> adapters;
        lock (_lock)
        {
            if (!_own.ContainsKey(description.Id) && _own.Count >= MaxOwn)
            {
                throw Invalid(null, $"Mehr als {MaxOwn} eigene Beschreibungen nimmt der Hub nicht auf.");
            }

            if (_builtIn.Any(adapter => adapter.Id == description.Id))
            {
                throw Invalid("id", $"id: „{description.Id}“ ist eine eingebaute CLI; eine Beschreibung kann sie nicht ersetzen.");
            }

            _store.Save(description.Id, text);
            _own[description.Id] = Read(text, HarnessOrigin.Own, description.Id);
            adapters = _adapters = Build();
        }

        _log.Write($"harness.describe: {description.Id}");
        AdaptersChanged?.Invoke(adapters);
        var harness = List().First(h => h.Id == description.Id);
        OnChanged?.Invoke(harness);
        return harness;
    }

    /// <summary>
    /// Nimmt eine eigene Beschreibung aus der Ablage (<c>harness.forget</c>, Regel 16). Das Programm bleibt
    /// installiert. Gibt es für die Kennung einen Katalogeintrag, gilt danach wieder der.
    /// </summary>
    public void Forget(string harnessId)
    {
        var running = Running?.Invoke().Where(session => session.HarnessId == harnessId).ToList() ?? [];
        IReadOnlyList<IHarnessAdapter> adapters;
        bool catalog;
        lock (_lock)
        {
            if (!_own.ContainsKey(harnessId))
            {
                throw Invalid(
                    "harnessId",
                    _builtIn.Any(adapter => adapter.Id == harnessId)
                        ? $"„{harnessId}“ ist eingebaut und lässt sich nicht vergessen."
                        : _catalog.ContainsKey(harnessId)
                            ? $"„{harnessId}“ steht im Katalog des Hubs; vergessen lässt sich nur eine eigene Beschreibung."
                            : $"Eine CLI „{harnessId}“ kennt der Hub nicht.");
            }

            if (running.Count > 0)
            {
                var reason = $"Solange eine Sitzung von „{harnessId}“ läuft, lässt sich die CLI nicht vergessen "
                    + $"(es {(running.Count == 1 ? "läuft eine" : $"laufen {running.Count}")}). Der Hub beendet sie nicht.";
                throw new RpcException(
                    ErrorCodes.HarnessBlocked, reason, RpcConnection.ToElement(new ReasonData(reason), ProtocolJson.Default.ReasonData));
            }

            _store.Delete(harnessId);
            _own.Remove(harnessId);
            catalog = _catalog.ContainsKey(harnessId);
            if (!catalog && _disabled.Remove(harnessId))
            {
                // Mit der CLI geht auch, dass sie abgeschaltet war; eine später aufgenommene ist wieder an.
                _store.SetDisabled(harnessId, disabled: false);
            }

            adapters = _adapters = Build();
        }

        _log.Write($"harness.forget: {harnessId}");
        AdaptersChanged?.Invoke(adapters);
        if (catalog && List().FirstOrDefault(h => h.Id == harnessId) is { } harness)
        {
            OnChanged?.Invoke(harness);
        }
        else
        {
            Forgotten?.Invoke(harnessId);
            OnRemoved?.Invoke(harnessId);
        }
    }

    /// <summary>
    /// Schaltet eine CLI ab oder wieder an (<c>harness.setEnabled</c>, Regel 14). Auf der Platte ändert das
    /// nichts, und laufende Sitzungen laufen weiter. Eine abgeschaltete CLI sucht und fragt der Dienst nicht
    /// mehr; alles, was auf „installiert" schaut, sieht sie deshalb nicht: Verbrauch, Skill-Abgleich, MCP.
    /// </summary>
    public Harness SetEnabled(string harnessId, bool enabled)
    {
        IReadOnlyList<IHarnessAdapter> adapters;
        bool changed;
        lock (_lock)
        {
            if (!_own.ContainsKey(harnessId) && !_catalog.ContainsKey(harnessId) && _builtIn.All(adapter => adapter.Id != harnessId))
            {
                throw Invalid("harnessId", $"Eine CLI „{harnessId}“ kennt der Hub nicht.");
            }

            changed = enabled ? _disabled.Remove(harnessId) : _disabled.Add(harnessId);
            if (changed)
            {
                _store.SetDisabled(harnessId, !enabled);
            }

            adapters = _adapters;
        }

        if (changed)
        {
            _log.Write($"harness.setEnabled: {harnessId} {(enabled ? "an" : "aus")}");

            // Dieselben Adapter, aber der nächste Blick auf die CLIs liest sie neu.
            AdaptersChanged?.Invoke(adapters);
        }

        var harness = List().First(h => h.Id == harnessId);
        if (changed)
        {
            OnChanged?.Invoke(harness);
        }

        return harness;
    }

    /// <summary>Das Feld, das ein Grund aus der Prüfung vorn nennt („launch.arguments: …“); sonst das Ganze.</summary>
    private static string FieldOf(string problem)
    {
        var colon = problem.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 && problem.AsSpan(0, colon).IndexOfAnyExcept(FieldCharacters) < 0
            ? problem[..colon]
            : "description";
    }

    internal static RpcException Invalid(string? field, string reason) => new(
        ErrorCodes.HarnessInvalid,
        reason,
        JsonSerializer.SerializeToElement(new HarnessErrorData(field, reason), ProtocolJson.Default.HarnessErrorData));

    /// <summary>
    /// Liest den Katalog: je Datei <c>&lt;id&gt;.json</c> eine CLI. Eine Datei, deren Name keine Kennung ist,
    /// zählt nicht. Fehlt der Ordner, ist der Katalog leer.
    /// </summary>
    private void ReadCatalog(string folder)
    {
        string[] files;
        try
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            files = Directory.GetFiles(folder, "*.json");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write($"Katalog der CLIs nicht lesbar: {e.GetType().Name}");
            return;
        }

        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.Take(MaxCatalogFiles))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (!HarnessDescriptionRules.IsId(id) || _builtIn.Any(adapter => adapter.Id == id))
            {
                _log.Write($"Katalog der CLIs: {Path.GetFileName(file)} übergangen, der Name ist keine freie Kennung.");
                continue;
            }

            try
            {
                _catalog[id] = new FileInfo(file).Length > HarnessDescriptionRules.MaxBytes
                    ? new Entry(id, id, HarnessOrigin.Catalog, null, $"Die Beschreibung ist größer als {HarnessDescriptionRules.MaxBytes / 1024} KiB.", null)
                    : Read(File.ReadAllText(file), HarnessOrigin.Catalog, id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _catalog[id] = new Entry(id, id, HarnessOrigin.Catalog, null, "Die Datei im Katalog ließ sich nicht lesen.", null);
            }
        }

        if (files.Length > MaxCatalogFiles)
        {
            _log.Write($"Katalog der CLIs: nur die ersten {MaxCatalogFiles} von {files.Length} Dateien gelesen.");
        }
    }

    /// <summary>
    /// Prüft den Text und baut daraus den Eintrag unter <paramref name="id"/>: mit Adapter, wenn die
    /// Beschreibung gilt und dieselbe Kennung nennt, sonst mit dem Grund.
    /// </summary>
    private Entry Read(string text, HarnessOrigin origin, string id)
    {
        var reading = HarnessDescriptionRules.Parse(text);
        var name = reading.Name ?? id;
        if (reading.Description is not { } description)
        {
            return new Entry(id, name, origin, null, reading.Problem ?? "Die Beschreibung ist ungültig.", null);
        }

        if (description.Id != id)
        {
            return new Entry(
                id, name, origin, null, $"id: die Beschreibung nennt „{description.Id}“, abgelegt ist sie als „{id}“.", description.Homepage);
        }

        try
        {
            return new Entry(id, description.Name, origin, new DescribedAdapter(description, _host), null, description.Homepage);
        }
        catch (ArgumentException e)
        {
            return new Entry(id, name, origin, null, e.Message, description.Homepage);
        }
    }

    /// <summary>Je Kennung der Eintrag, der gilt: der eigene vor dem aus dem Katalog. Nur unter <see cref="_lock"/>.</summary>
    private List<Entry> Effective() =>
        [.. _own.Values.Concat(_catalog.Values.Where(entry => !_own.ContainsKey(entry.Id)))];

    /// <summary>Nur unter <see cref="_lock"/> oder im Konstruktor.</summary>
    private List<IHarnessAdapter> Build() =>
    [
        .. _builtIn,
        .. Effective()
            .Where(entry => entry.Adapter is not null)
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Id, StringComparer.Ordinal)
            .Select(entry => entry.Adapter!),
    ];

    /// <param name="Adapter">null: die Beschreibung ist ungültig; <paramref name="Problem"/> nennt den Grund.</param>
    private sealed record Entry(
        string Id, string Name, HarnessOrigin Origin, DescribedAdapter? Adapter, string? Problem, string? Homepage);

    /// <summary>Ein Rechner, auf dem es kein Programm gibt: so sieht der Dienst ohne Zugriff auf den Rechner aus.</summary>
    internal sealed class NoHost : IHost
    {
        public string? Resolve(string program) => null;

        public string? Query(string path, IReadOnlyList<string> arguments, TimeSpan timeout) => null;

        public CommandResult? Run(string path, IReadOnlyList<string> arguments, TimeSpan timeout) => null;

        public string? GetVariable(string name) => null;
    }
}
