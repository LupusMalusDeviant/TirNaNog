using System.Security.Cryptography;
using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Der Skill-Abgleich (Vertrag 0006, Regeln 1 bis 13): liest die führende Quelle und den Zielordner,
/// vergleicht und schreibt nach Freigabe ins Ziel. Das ist die einzige Stelle des Dienstes, die außerhalb des
/// eigenen Datenordners Dateien schreibt (Vertrag 0001, Grenze 3) – und sie schreibt nur unter das Ziel, nur
/// auf <see cref="Apply"/> hin und nur, was das Verzeichnis im Ziel als vom Hub gelegt nennt.
/// </summary>
public sealed class SkillSync
{
    /// <summary>Steht für einen Ordner im Ziel, der sich nicht ganz lesen ließ: gleicht nie einer Prüfsumme.</summary>
    private const string Unreadable = "?";

    private readonly Lock _gate = new();
    private readonly SqliteSyncStore _store;
    private readonly Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> _harnesses;
    private readonly TimeProvider _time;
    private readonly HubLog _log;
    private readonly string _home;

    public SkillSync(
        SqliteSyncStore store,
        Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> harnesses,
        HubOptions options,
        TimeProvider time,
        HubLog log)
    {
        _store = store;
        _harnesses = harnesses;
        _time = time;
        _log = log;
        _home = options.HomeDir;
        Source = Path.GetFullPath(options.SkillSource ?? DefaultSource(options));
        Target = Path.GetFullPath(options.SkillTarget ?? Path.Combine(options.HomeDir, ".agents", "skills"));
    }

    /// <summary>Die führende Quelle; der Hub schreibt nie hinein (Regel 1).</summary>
    public string Source { get; }

    /// <summary>Der Zielordner (Regel 2, A1 a).</summary>
    public string Target { get; }

    /// <summary>Gerufen nach einem Schreiben und nach dem Ausnehmen eines Skills.</summary>
    public Action<SkillReport>? OnChanged { get; set; }

    /// <summary>Liest Quelle und Ziel und vergleicht. Schreibt nichts.</summary>
    public SkillReport Status()
    {
        lock (_gate)
        {
            return Read().Report;
        }
    }

    /// <summary>Nimmt einen Skill aus oder wieder auf (Regel 13).</summary>
    public SkillReport Exclude(string name, bool excluded)
    {
        if (!SkillRules.ValidName(name))
        {
            throw Invalid("name", "Der Name taugt nicht als Skill.");
        }

        SkillReport report;
        lock (_gate)
        {
            _store.SetExcluded(name, excluded);
            report = Read().Report;
        }

        OnChanged?.Invoke(report);
        return report;
    }

    /// <summary>
    /// Schreibt, was der Bericht mit dieser <paramref name="planId"/> gezeigt hat (Regeln 7 bis 9). Passt sie
    /// nicht mehr zu Quelle und Ziel, geschieht nichts.
    /// </summary>
    /// <param name="only">Nur diese Skills; null: alle des Plans.</param>
    /// <param name="force">Im Ziel von Hand geänderte Skills, die überschrieben oder entfernt werden dürfen.</param>
    public SkillReport Apply(string planId, IReadOnlyList<string>? only, IReadOnlyList<string>? force)
    {
        SkillReport report;
        lock (_gate)
        {
            var before = Read();
            if (before.Report.PlanId != planId)
            {
                throw new RpcException(
                    ErrorCodes.PlanStale,
                    "Quelle oder Ziel haben sich seit dem Bericht geändert. Nichts wurde geschrieben; bitte den Stand neu ansehen.");
            }

            if (before.Blocked is { } blocked)
            {
                throw new RpcException(ErrorCodes.SyncFailed, blocked);
            }

            var steps = Steps(before, only, force);
            var problems = new Dictionary<string, string>(StringComparer.Ordinal);
            var laid = before.Manifest.Skills.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

            // Was im Verzeichnis steht, aber weder in der Quelle noch im Ziel noch liegt, ist nur noch ein Eintrag.
            foreach (var gone in laid.Keys.Where(name => !before.Details.ContainsKey(name)).ToList())
            {
                laid.Remove(gone);
            }

            var counts = new Dictionary<SkillAction, int>();
            if (steps.Count > 0)
            {
                Directory.CreateDirectory(Target);
            }

            foreach (var step in steps)
            {
                try
                {
                    if (step.Action == SkillAction.Remove)
                    {
                        Retire(step.Name, restore: null);
                        laid.Remove(step.Name);
                    }
                    else
                    {
                        var files = Lay(step.Name, step.SourceHash!);
                        laid[step.Name] = new SkillLaid(step.SourceHash!, files, _time.GetUtcNow());
                    }

                    counts[step.Action] = counts.GetValueOrDefault(step.Action) + 1;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Der alte Stand bleibt; der Rest des Plans läuft weiter (Regel 9).
                    problems[step.Name] = $"Nicht geschrieben: {e.Message}";
                }

                // Nach jedem Skill, damit ein Abbruch kein Verzeichnis hinterlässt, das mehr oder weniger behauptet.
                WriteManifest(new SkillManifest(SkillManifest.Current, laid));
            }

            _log.Write(
                $"skills.apply: {counts.GetValueOrDefault(SkillAction.Copy)} kopiert, {counts.GetValueOrDefault(SkillAction.Update)} erneuert, "
                + $"{counts.GetValueOrDefault(SkillAction.Remove)} entfernt, {problems.Count} gescheitert");

            var after = Read().Report;
            report = problems.Count == 0
                ? after
                : after with
                {
                    Entries = [.. after.Entries.Select(e => problems.TryGetValue(e.Name, out var problem) ? e with { Problem = problem } : e)],
                };
        }

        OnChanged?.Invoke(report);
        return report;
    }

    private static string DefaultSource(HubOptions options) =>
        Environment.GetEnvironmentVariable(ClaudeAdapter.ConfigVariable) is { Length: > 0 } config
            ? Path.Combine(config, "skills")
            : Path.Combine(options.HomeDir, ".claude", "skills");

    private static RpcException Invalid(string? field, string reason) => new(
        ErrorCodes.SyncInvalid,
        reason,
        JsonSerializer.SerializeToElement(new SyncErrorData(field, reason), ProtocolJson.Default.SyncErrorData));

    /// <summary>Welche Skills dieser Aufruf anfasst: der Plan, eingeschränkt durch only, erweitert um force.</summary>
    private static List<Step> Steps(Reading reading, IReadOnlyList<string>? only, IReadOnlyList<string>? force)
    {
        foreach (var name in (only ?? []).Concat(force ?? []))
        {
            if (!reading.Details.ContainsKey(name))
            {
                throw Invalid(only?.Contains(name) == true ? "only" : "force", $"Den Skill „{name}“ nennt der Bericht nicht.");
            }
        }

        foreach (var name in force ?? [])
        {
            if (reading.Details[name].Entry.State != SkillState.Touched)
            {
                throw Invalid("force", $"„{name}“ ist nicht im Ziel von Hand geändert; freigeben lässt sich nur das.");
            }
        }

        var steps = new List<Step>();
        foreach (var (name, detail) in reading.Details.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (only is not null && !only.Contains(name))
            {
                continue;
            }

            var action = detail.Entry.Action;
            if (action == SkillAction.Conflict && force?.Contains(name) == true)
            {
                // Ein geänderter Skill, der nicht mehr gewollt ist, wird entfernt; sonst gewinnt die Quelle.
                action = detail.Wanted ? SkillAction.Update : SkillAction.Remove;
            }

            if (action is SkillAction.Copy or SkillAction.Update or SkillAction.Remove)
            {
                steps.Add(new Step(name, action, detail.SourceHash));
            }
        }

        return steps;
    }

    /// <summary>
    /// Woraus eine CLI liest. Eine beschriebene nennt Ordner (Vertrag 0008, Regel 4): Ziel des Abgleichs ist
    /// sie, wenn einer davon das Ziel ist, auch ein verlegtes.
    /// </summary>
    private SkillReads Reads(IHarnessAdapter adapter)
    {
        if (adapter is not DescribedAdapter described)
        {
            return adapter.Skills;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var target = Path.TrimEndingDirectorySeparator(Target);
        foreach (var folder in described.Description.Skills)
        {
            try
            {
                var full = folder.StartsWith('~') ? Path.Combine(_home, folder[1..].TrimStart('/', '\\')) : folder;
                if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(full)), target, comparison))
                {
                    return SkillReads.Target;
                }
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Ein Ordner, der sich nicht lesen lässt wie ein Pfad, ist nicht das Ziel.
            }
        }

        return SkillReads.None;
    }

    /// <summary>Liest beide Seiten und das Verzeichnis und bestimmt je Skill Zustand und Aktion.</summary>
    private Reading Read()
    {
        var readers = _harnesses()
            .Where(h => h.Info.Installed && h.Adapter.Id != AdapterCatalog.GenericId)
            .Select(h => new SkillReader(h.Adapter.Id, Reads(h.Adapter)))
            .ToList();
        var manifest = ReadManifest(out var manifestProblem);
        var details = new Dictionary<string, Detail>(StringComparer.Ordinal);
        if (!Directory.Exists(Source))
        {
            // Ohne Quelle gälte alles Gelegte als „nicht mehr gewollt": ein nicht eingehängtes Laufwerk räumte das Ziel leer.
            var missing = $"Die Quelle {Source} gibt es nicht.";
            return new Reading(new SkillReport(Source, Target, SkillRules.PlanId([]), [], readers, missing), manifest, details, missing);
        }

        var excluded = _store.Excluded();
        var sources = new Dictionary<string, SkillScan>(StringComparer.Ordinal);
        foreach (var dir in Directory.EnumerateDirectories(Source))
        {
            if (File.Exists(Path.Combine(dir, SkillRules.SkillFileName)))
            {
                sources[Path.GetFileName(dir)] = Scan(dir);
            }
        }

        var entries = new List<SkillEntry>();
        var plan = new List<(string Name, SkillAction Action, string? Source, string? Target)>();
        foreach (var name in sources.Keys.Concat(manifest.Skills.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            sources.TryGetValue(name, out var source);
            var invalid = source is null ? null : SkillRules.Invalid(name, source);
            var targetDir = SkillRules.ValidName(name) ? Path.Combine(Target, name) : null;
            var target = targetDir is not null && Directory.Exists(targetDir) ? Scan(targetDir) : null;
            var targetHash = target is null ? null : target.HasLink || target.Hash is null ? Unreadable : target.Hash;
            var sourceHash = source is null ? null : source.Hash ?? Unreadable;
            var laid = manifest.Skills.TryGetValue(name, out var record) ? record.Hash : null;
            var isExcluded = excluded.Contains(name);
            if (SkillRules.Decide(sourceHash, targetHash, laid, isExcluded, invalid is not null) is not { } decided)
            {
                continue;
            }

            var shown = source ?? target;
            var entry = new SkillEntry(
                name,
                decided.State,
                decided.Action,
                shown?.Files ?? 0,
                shown?.Bytes ?? 0,
                SkillRules.Hints(source?.SkillFile, sources.Keys),
                decided.State == SkillState.Invalid ? invalid : null,
                isExcluded);
            entries.Add(entry);
            plan.Add((name, decided.Action, sourceHash, targetHash));
            details[name] = new Detail(entry, sourceHash, Wanted: source is not null && !isExcluded && invalid is null);
        }

        var report = new SkillReport(Source, Target, SkillRules.PlanId(plan), entries, readers, manifestProblem);
        return new Reading(report, manifest, details, manifestProblem);
    }

    /// <summary>
    /// Liest einen Skill-Ordner: zählt, bildet die Prüfsumme, nimmt den Text der SKILL.md. Verweisen folgt
    /// es nicht; über den Grenzen hört es auf zu lesen.
    /// </summary>
    private static SkillScan Scan(string dir)
    {
        var files = 0;
        long bytes = 0;
        long skillFileBytes = 0;
        string? skillFile = null;
        var hasLink = new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint);
        var complete = !hasLink;
        var hashes = new List<(string RelativePath, string FileHash)>();
        var pending = new Stack<string>();
        pending.Push(dir);
        try
        {
            while (complete && pending.Count > 0)
            {
                foreach (var entry in new DirectoryInfo(pending.Pop()).EnumerateFileSystemInfos())
                {
                    if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        hasLink = true;
                        continue;
                    }

                    if (entry is DirectoryInfo)
                    {
                        pending.Push(entry.FullName);
                        continue;
                    }

                    var length = ((FileInfo)entry).Length;
                    files++;
                    bytes += length;
                    if (files > SkillRules.MaxFiles || bytes > SkillRules.MaxBytes)
                    {
                        complete = false;
                        break;
                    }

                    var relative = Path.GetRelativePath(dir, entry.FullName);
                    using (var stream = File.OpenRead(entry.FullName))
                    {
                        hashes.Add((relative, Convert.ToHexStringLower(SHA256.HashData(stream))));
                    }

                    if (relative == SkillRules.SkillFileName)
                    {
                        skillFileBytes = length;
                        skillFile = length <= SkillRules.MaxSkillFileBytes ? File.ReadAllText(entry.FullName) : null;
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            complete = false;
        }

        return new SkillScan(complete ? SkillRules.TreeHash(hashes) : null, files, bytes, skillFile, skillFileBytes, hasLink);
    }

    private SkillManifest ReadManifest(out string? problem)
    {
        problem = null;
        var file = Path.Combine(Target, SkillRules.ManifestName);
        if (!File.Exists(file))
        {
            return SkillManifest.Empty;
        }

        try
        {
            if (JsonSerializer.Deserialize(File.ReadAllText(file), ProtocolJson.Default.SkillManifest)
                is { Version: SkillManifest.Current, Skills: not null } manifest)
            {
                return manifest;
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Unten gemeldet.
        }

        problem = $"Das Verzeichnis der gelegten Skills ({file}) ist nicht lesbar. Alles im Ziel gilt als fremd, "
            + "und der Hub schreibt nicht, bis die Datei gerichtet oder gelöscht ist.";
        return SkillManifest.Empty;
    }

    private void WriteManifest(SkillManifest manifest)
    {
        var file = Path.Combine(Target, SkillRules.ManifestName);
        var fresh = file + ".neu";
        File.WriteAllText(fresh, JsonSerializer.Serialize(manifest, ProtocolJson.Default.SkillManifest));
        File.Move(fresh, file, overwrite: true);
    }

    /// <summary>
    /// Legt einen Skill ins Ziel: erst als Kopie daneben, dann an seinen Platz; der alte Stand weicht erst,
    /// wenn die Kopie vollständig ist und der Quelle gleicht (Regel 9).
    /// </summary>
    private int Lay(string name, string sourceHash)
    {
        var staging = Path.Combine(Target, SkillRules.StagingPrefix + name);
        Clear(staging);
        try
        {
            Copy(Path.Combine(Source, name), staging);
            var copied = Scan(staging);
            if (copied.Hash != sourceHash)
            {
                throw new IOException("Die Quelle hat sich während des Kopierens geändert.");
            }

            Retire(name, restore: () => Directory.Move(staging, Path.Combine(Target, name)));
            return copied.Files;
        }
        finally
        {
            Clear(staging);
        }
    }

    /// <summary>
    /// Nimmt den Stand eines Skills im Ziel weg. Mit <paramref name="restore"/> kommt danach der neue an
    /// seinen Platz; scheitert das, liegt der alte wieder da.
    /// </summary>
    private void Retire(string name, Action? restore)
    {
        var place = Path.Combine(Target, name);
        var retired = Path.Combine(Target, SkillRules.RetiredPrefix + name);
        Clear(retired);
        var had = Directory.Exists(place);
        if (had)
        {
            Directory.Move(place, retired);
        }

        try
        {
            restore?.Invoke();
        }
        catch
        {
            if (had && !Directory.Exists(place))
            {
                Directory.Move(retired, place);
            }

            throw;
        }

        Clear(retired);
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var entry in new DirectoryInfo(from).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new IOException("In der Quelle liegt ein Verweis.");
            }

            var destination = Path.Combine(to, entry.Name);
            if (entry is DirectoryInfo)
            {
                Copy(entry.FullName, destination);
            }
            else
            {
                File.Copy(entry.FullName, destination, overwrite: false);
            }
        }
    }

    /// <summary>Räumt einen Hilfsordner des Hubs weg; schreibgeschützte Dateien darin halten das nicht auf.</summary>
    private static void Clear(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return;
        }

        foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (file.Attributes.HasFlag(FileAttributes.ReadOnly))
            {
                file.Attributes &= ~FileAttributes.ReadOnly;
            }
        }

        Directory.Delete(dir, recursive: true);
    }

    private sealed record Step(string Name, SkillAction Action, string? SourceHash);

    /// <param name="Wanted">In der Quelle, tauglich und nicht ausgenommen.</param>
    private sealed record Detail(SkillEntry Entry, string? SourceHash, bool Wanted);

    /// <param name="Blocked">Warum jetzt nicht geschrieben werden darf; null, wenn nichts dagegen spricht.</param>
    private sealed record Reading(SkillReport Report, SkillManifest Manifest, Dictionary<string, Detail> Details, string? Blocked);
}
