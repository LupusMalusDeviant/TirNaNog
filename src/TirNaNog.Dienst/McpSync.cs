using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>
/// Der MCP-Abgleich (Vertrag 0006, Regeln 14 bis 21): merkt sich den einen Eintrag, den jede CLI bekommen soll,
/// liest auf Wunsch, wie er in den CLIs steht, und führt nach Freigabe deren eigenen <c>mcp</c>-Befehl aus.
/// Den Token kennt, speichert und protokolliert er nie; von der Ausgabe eines Lesebefehls behält er nur Namen,
/// Adresse und ob der Eintrag an ist. Nichts hier läuft von selbst.
/// </summary>
public sealed class McpSync
{
    /// <summary>So lange darf ein Befehl einer CLI laufen (Regel 19).</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    private const string NoTarget = "Noch kein Eintrag festgelegt: tirnanog mcp set <url>.";

    private readonly Lock _gate = new();
    private readonly SqliteSyncStore _store;
    private readonly Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> _harnesses;
    private readonly IHost? _host;
    private readonly HubLog _log;

    /// <param name="host">Womit die Befehle der CLIs laufen; ohne ihn bleibt jeder Stand unbekannt.</param>
    public McpSync(
        SqliteSyncStore store,
        Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> harnesses,
        IHost? host,
        HubLog log)
    {
        _store = store;
        _harnesses = harnesses;
        _host = host;
        _log = log;
    }

    /// <summary>Gerufen nach Set, Apply und Remove und wenn Check etwas anderes liest.</summary>
    public Action<McpReport>? OnChanged { get; set; }

    /// <summary>Der zuletzt gelesene Stand. Fragt keine CLI (Regel 18).</summary>
    public McpReport Get()
    {
        lock (_gate)
        {
            return Report();
        }
    }

    /// <summary>Fragt die CLIs neu, alle oder eine.</summary>
    public McpReport Check(string? harnessId)
    {
        McpReport before;
        McpReport after;
        lock (_gate)
        {
            var target = Target();
            var asked = harnessId is null
                ? [.. Installed().Where(harness => harness.Adapter.Mcp is not null)]
                : (List<(IHarnessAdapter Adapter, HarnessInfo Info)>)[Find(harnessId)];
            before = Report();
            var states = asked.Select(harness => $"{harness.Adapter.Id}={Label(Read(harness, target))}").ToList();
            after = Report();
            _log.Write($"mcp.check: {string.Join(", ", states)}");
        }

        if (!Same(before, after))
        {
            OnChanged?.Invoke(after);
        }

        return after;
    }

    /// <summary>Legt den Eintrag fest. Fasst keine CLI an.</summary>
    public McpReport Set(McpTarget target)
    {
        var wanted = new McpTarget(
            target.Name.Trim(),
            target.Url.Trim(),
            string.IsNullOrWhiteSpace(target.TokenVariable) ? null : target.TokenVariable.Trim());
        if (McpRules.Problem(wanted) is { } problem)
        {
            throw Invalid(problem.Field, problem.Reason);
        }

        McpReport report;
        lock (_gate)
        {
            // Was über einen anderen Namen oder eine andere Adresse gelesen wurde, sagt über diesen nichts.
            if (_store.Target() is not { } old || old.Name != wanted.Name || !McpRules.SameAddress(old.Url, wanted.Url))
            {
                _store.ClearSeen();
            }

            _store.SetTarget(wanted);
            report = Report();
            _log.Write($"mcp.set: {wanted.Name}");
        }

        OnChanged?.Invoke(report);
        return report;
    }

    /// <summary>
    /// Die Freigabe für genau eine CLI (Regel 19): führt die Befehlszeile aus, die der Bericht als
    /// <c>command</c> zeigt. Steht der Eintrag schon, geschieht nichts.
    /// </summary>
    /// <param name="replace">Ein Eintrag gleichen Namens mit anderer Adresse darf ersetzt werden.</param>
    /// <param name="shown">
    /// Die Befehlszeile, die der Bericht gezeigt und der Nutzer freigegeben hat. Zwischen Anzeige und Freigabe
    /// kann ein anderer Client den Eintrag neu festlegen; dann liefe hier etwas, das niemand gesehen hat.
    /// </param>
    public McpReport Apply(string harnessId, bool replace, IReadOnlyList<string>? shown)
    {
        McpReport report;
        lock (_gate)
        {
            var target = Target();
            var harness = Find(harnessId);
            var binding = harness.Adapter.Mcp!;
            var name = harness.Adapter.Name;
            var add = binding.Add(target);
            if (add.ByHand)
            {
                throw Invalid(
                    "harnessId",
                    $"Den Befehl für {name} musst du selbst ausführen: der Token stünde darin wörtlich, und den fasst der Hub nicht an.");
            }

            var state = Read(harness, target);
            if (state != McpState.Present)
            {
                IReadOnlyList<string> line = [binding.Program, .. add.Arguments];
                if (shown is null || shown.Count == 0)
                {
                    throw Invalid("command", "Die Freigabe nennt die Befehlszeile nicht, die der Bericht gezeigt hat.");
                }

                if (!MaintenanceRules.SameCommand(shown, line))
                {
                    throw Stale(
                        $"Der Eintrag ist nicht mehr der gezeigte: der Hub würde jetzt „{McpRules.Line(line)}“ ausführen, "
                        + "freigegeben wurde etwas anderes. Nichts wurde ausgeführt; lass dir den Stand neu zeigen.");
                }

                if (state == McpState.Differs && !replace)
                {
                    throw Invalid(
                        "replace",
                        $"In {name} gibt es schon einen Eintrag „{target.Name}“ mit einer anderen Adresse. Mit replace ersetzt der Hub ihn.");
                }

                if (state == McpState.Unknown && !replace)
                {
                    throw Invalid(
                        "replace",
                        $"Der Stand von {name} ist nicht lesbar. Mit replace trägt der Hub trotzdem ein; ein vorhandener Eintrag „{target.Name}“ wird dabei ersetzt.");
                }

                // Scheitert das Entfernen, läuft das Eintragen nicht mehr.
                if (state == McpState.Differs && !binding.AddReplaces && binding.Remove(target.Name) is { } remove)
                {
                    Run(harness, remove, target);
                }

                Run(harness, add.Arguments, target);
                var after = Read(harness, target);
                _log.Write($"mcp.apply: {harnessId} {Label(after)}");
                if (binding.Unreadable is null && after != McpState.Present)
                {
                    throw new RpcException(
                        ErrorCodes.SyncFailed,
                        after == McpState.Unknown
                            ? $"Der Befehl von {name} lief, aber der Stand danach ist nicht lesbar; ob der Eintrag steht, weiß der Hub nicht."
                            : $"Der Befehl von {name} lief, aber der Eintrag steht danach nicht da.");
                }
            }

            report = Report();
        }

        OnChanged?.Invoke(report);
        return report;
    }

    /// <summary>Entfernt den eigenen Eintrag über den Befehl der CLI (Regel 20). Fremde Einträge bleiben.</summary>
    /// <param name="shownName">Der Name des Eintrags, den die Rückfrage gezeigt hat; ohne ihn wird nichts entfernt.</param>
    /// <param name="shownUrl">Seine Adresse aus dem gezeigten Bericht.</param>
    public McpReport Remove(string harnessId, string? shownName, string? shownUrl)
    {
        McpReport report;
        lock (_gate)
        {
            var target = Target();
            var harness = Find(harnessId);
            var binding = harness.Adapter.Mcp!;
            var name = harness.Adapter.Name;
            if (binding.Remove(target.Name) is not { } remove)
            {
                throw Invalid("harnessId", binding.RemoveByHand(target.Name) ?? $"{name} hat keinen Befehl zum Entfernen.");
            }

            // Der Vergleich der Adressen streicht Benutzerangabe, Abfrage und Fragment (er ist für gelesene
            // Adressen gemacht). Was die Rückfrage gezeigt hat, stammt aus einem festgelegten Eintrag und trägt
            // nichts davon (Regel 15); eine Adresse, die es doch trägt, ist nicht die gezeigte.
            var confirmed = shownName is not null || shownUrl is not null;
            if (confirmed
                && (shownName != target.Name
                    || shownUrl is null
                    || McpRules.Problem(new McpTarget(shownName, shownUrl)) is not null
                    || !McpRules.SameAddress(shownUrl, target.Url)))
            {
                throw Stale(
                    $"Der Eintrag ist nicht mehr der gezeigte: festgelegt ist jetzt „{target.Name}“ mit der Adresse {target.Url}. "
                    + "Nichts wurde entfernt; lass dir den Stand neu zeigen.");
            }

            var state = Read(harness, target);
            if (state == McpState.Differs)
            {
                throw Invalid(
                    "harnessId",
                    $"Der Eintrag „{target.Name}“ in {name} zeigt auf eine andere Adresse. Der Hub entfernt nur den eigenen.");
            }

            if (state == McpState.Unknown)
            {
                throw Invalid("harnessId", $"Der Stand von {name} ist nicht lesbar. Der Hub entfernt nichts, was er nicht sieht.");
            }

            if (state == McpState.Present)
            {
                // Ohne den gezeigten Eintrag hat niemand dieser Entfernung zugestimmt: so ruft ein Client, der
                // den Stand eben noch nicht lesen konnte oder einen fremden Eintrag sah.
                if (!confirmed)
                {
                    throw Stale(
                        $"Der Eintrag „{target.Name}“ steht in {name}. Entfernt wird er erst nach der Rückfrage; "
                        + "lass dir den Stand neu zeigen.");
                }

                Run(harness, remove, target);
                var after = Read(harness, target);
                _log.Write($"mcp.remove: {harnessId} {Label(after)}");
                if (after == McpState.Present)
                {
                    throw new RpcException(
                        ErrorCodes.SyncFailed, $"Der Befehl von {name} lief, aber der Eintrag steht danach noch da.");
                }

                // Ein Stand, den niemand lesen kann, ist kein Beleg dafür, dass der Eintrag weg ist.
                if (after == McpState.Unknown)
                {
                    throw new RpcException(
                        ErrorCodes.SyncFailed,
                        $"Der Befehl von {name} lief, aber der Stand danach ist nicht lesbar; ob der Eintrag entfernt ist, weiß der Hub nicht.");
                }
            }

            report = Report();
        }

        OnChanged?.Invoke(report);
        return report;
    }

    private static string Label(McpState state) => state.ToString().ToLowerInvariant();

    private static bool Same(McpReport one, McpReport other) =>
        JsonSerializer.Serialize(one, ProtocolJson.Default.McpReport) == JsonSerializer.Serialize(other, ProtocolJson.Default.McpReport);

    private static RpcException Invalid(string? field, string reason) => new(
        ErrorCodes.SyncInvalid,
        reason,
        JsonSerializer.SerializeToElement(new SyncErrorData(field, reason), ProtocolJson.Default.SyncErrorData));

    /// <summary>Was die Freigabe nennt, ist nicht mehr das, was der Dienst jetzt täte (-32013).</summary>
    private static RpcException Stale(string reason) => new(ErrorCodes.PlanStale, reason);

    private McpTarget Target() => _store.Target() ?? throw Invalid("target", NoTarget);

    private IEnumerable<(IHarnessAdapter Adapter, HarnessInfo Info)> Installed() =>
        _harnesses().Where(harness => harness.Info.Installed);

    private (IHarnessAdapter Adapter, HarnessInfo Info) Find(string harnessId)
    {
        var harness = Installed().FirstOrDefault(candidate => candidate.Adapter.Id == harnessId);
        if (harness.Adapter is null)
        {
            throw Invalid(
                "harnessId",
                _harnesses().FirstOrDefault(candidate => candidate.Adapter.Id == harnessId) is { Adapter: { } off, Info.Disabled: true }
                    ? AdapterCatalog.Missing(off, HarnessInfo.Off)
                    : $"Die CLI „{harnessId}“ kennt der Hub nicht, oder sie ist nicht installiert.");
        }

        return harness.Adapter.Mcp is null
            ? throw Invalid("harnessId", $"{harness.Adapter.Name} kennt kein MCP.")
            : harness;
    }

    /// <summary>
    /// Fragt eine CLI nach ihren Einträgen und merkt sich, was Regel 21 behalten lässt. Die Ausgabe selbst
    /// verlässt diese Methode nicht.
    /// </summary>
    private McpState Read((IHarnessAdapter Adapter, HarnessInfo Info) harness, McpTarget target)
    {
        var binding = harness.Adapter.Mcp!;
        if (binding.Unreadable is not null)
        {
            return McpState.Unknown;
        }

        IReadOnlyList<McpSeen>? seen = null;
        if (_host is not null && harness.Info.Path is { } path)
        {
            var outputs = binding.ReadCommands(target.Name).Select(arguments => _host.Query(path, arguments, Limit)).ToList();
            seen = binding.Interpret(target.Name, outputs);
        }

        _store.SetSeen(
            harness.Adapter.Id,
            seen is null ? null : JsonSerializer.Serialize(seen, ProtocolJson.Default.IReadOnlyListMcpSeen),
            seen is null ? $"Der Lesebefehl von {harness.Adapter.Name} ist gescheitert, oder seine Ausgabe ließ sich nicht deuten." : null);
        return seen is null ? McpState.Unknown : McpRules.Decide(target, seen);
    }

    /// <summary>
    /// Ein Befehl, der die CLI ändert: nur nach Freigabe, ohne Terminal, mit Frist. Gelungen ist er nur mit dem
    /// Exitcode 0 (N34), auch wenn ein Kind seine Ausgabe offen hielt (N38); seine Ausgabe wird verworfen,
    /// auch wenn er scheitert. Nach einem Exitcode ungleich 0 und nach einem Befehl ohne Ergebnis (N36) liest
    /// der Dienst den Stand neu, damit Meldung und Bericht sagen, was der Befehl hinterlassen hat: auch ein
    /// Befehl, der die Frist überschritt, kann seinen Eintrag geschrieben haben.
    /// </summary>
    private void Run((IHarnessAdapter Adapter, HarnessInfo Info) harness, IReadOnlyList<string> arguments, McpTarget target)
    {
        var name = harness.Adapter.Name;
        var silent = $"Der Befehl von {name} ließ sich nicht starten oder hat nach {Limit.TotalSeconds:0} Sekunden nicht geantwortet.";
        if (_host is null || harness.Info.Path is not { } path)
        {
            // Hier lief nichts; was der Dienst sich gemerkt hat, gilt weiter.
            throw new RpcException(ErrorCodes.SyncFailed, silent);
        }

        var result = _host.Run(path, arguments, Limit);
        if (result is { ExitCode: 0 })
        {
            // Ein Kind hielt die Ausgabe offen: gelungen ist der Befehl trotzdem, und die Zeile ist die
            // einzige Spur davon (N38).
            if (result.Output is null)
            {
                _log.Write($"mcp.run: {harness.Adapter.Id} exit 0, Ausgabe nicht zu Ende");
            }

            return;
        }

        var after = Read(harness, target);
        _log.Write(result is null
            ? $"mcp.run: {harness.Adapter.Id} ohne Ergebnis, danach {Label(after)}"
            : $"mcp.run: {harness.Adapter.Id} exit {result.ExitCode}, danach {Label(after)}");
        var left = after switch
        {
            McpState.Present => $"Der Eintrag „{target.Name}“ steht danach da.",
            McpState.Absent => $"Der Eintrag „{target.Name}“ steht danach nicht da.",
            McpState.Differs => $"Unter dem Namen „{target.Name}“ steht danach ein Eintrag mit einer anderen Adresse.",
            _ => "Der Stand danach ist nicht lesbar.",
        };
        throw new RpcException(
            ErrorCodes.SyncFailed,
            result is null
                ? $"{silent} {left}"
                : $"Der Befehl von {name} ist gescheitert (Exitcode {result.ExitCode}); seine Ausgabe zeigt der Hub nicht. {left}");
    }

    private McpReport Report()
    {
        var target = _store.Target();
        var entries = new List<McpEntry>();
        foreach (var (adapter, _) in Installed())
        {
            if (adapter.Mcp is not { } binding)
            {
                entries.Add(new McpEntry(adapter.Id, McpState.Unsupported, null, null, []));
                continue;
            }

            var stored = _store.Seen(adapter.Id);
            var seen = stored?.Servers is { } json ? JsonSerializer.Deserialize(json, ProtocolJson.Default.IReadOnlyListMcpSeen) : null;
            var others = seen is null ? [] : McpRules.Others(target?.Name, seen);
            if (target is null)
            {
                entries.Add(new McpEntry(adapter.Id, McpState.Unknown, null, null, others, NoTarget));
                continue;
            }

            var add = binding.Add(target);
            IReadOnlyList<string> line = [binding.Program, .. add.Arguments];
            var (state, problem) = binding.Unreadable is { } why ? (McpState.Unknown, why)
                : stored is null ? (McpState.Unknown, "Noch nicht gelesen: tirnanog mcp --check.")
                : seen is null ? (McpState.Unknown, stored.Value.Problem ?? "Der Stand ließ sich nicht lesen.")
                : (McpRules.Decide(target, seen), Hint(adapter, target, add, seen));

            // Steht der Eintrag, gibt es nichts auszuführen.
            var done = state == McpState.Present;
            entries.Add(new McpEntry(
                adapter.Id,
                state,
                done || add.ByHand ? null : line,
                done || !add.ByHand ? null : McpRules.Line(line),
                others,
                problem));
        }

        return new McpReport(target, entries);
    }

    /// <summary>Was man zu einem lesbaren Stand noch wissen sollte; null, wenn nichts.</summary>
    private string? Hint(IHarnessAdapter adapter, McpTarget target, McpAdd add, IReadOnlyList<McpSeen> seen)
    {
        if (seen.FirstOrDefault(entry => entry.Name == target.Name) is { Enabled: false })
        {
            return $"Der Eintrag ist in {adapter.Name} abgeschaltet.";
        }

        // Ein Eintrag, der schon steht, kann seinen Token auch anders tragen; dazu sagt der Hub nichts.
        if (McpRules.Decide(target, seen) == McpState.Present)
        {
            return null;
        }

        // Nur ob sie da ist; ihr Wert wird weder behalten noch gezeigt.
        return target.TokenVariable is { } variable && !add.ByHand && string.IsNullOrEmpty(_host?.GetVariable(variable))
            ? $"Die Variable {variable} steht nicht in der Umgebung des Dienstes; ohne sie meldet sich {adapter.Name} am Gateway nicht an."
            : null;
    }
}
