using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.App.Model;

/// <summary>
/// Was die Oberfläche über die Profile weiß: der Stand aus profile.list, fortgeschrieben mit jeder Mitteilung
/// des Dienstes. Gehört dem Fenster und wird nur von dessen Thread benutzt.
/// </summary>
public sealed class ProfileBoard
{
    private readonly Dictionary<string, Profile> _profiles = new(StringComparer.Ordinal);

    /// <summary>Die Reihenfolge, in der der Dienst die Profile genannt hat: sie ordnet die eingebauten.</summary>
    private readonly List<string> _arrival = [];

    public int Count => _profiles.Count;

    /// <summary>Wie der Dienst sie nennt: erst die eingebauten, dann die eigenen nach Namen. Für die Wahl beim Start.</summary>
    public IReadOnlyList<Profile> All() => [.. BuiltIn(), .. Own()];

    /// <summary>Die eigenen Profile nach Namen; die Liste springt nicht, wenn eines startbar wird.</summary>
    public IReadOnlyList<Profile> Own() =>
    [
        .. _profiles.Values
            .Where(p => !p.BuiltIn)
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Id, StringComparer.Ordinal),
    ];

    /// <summary>Die eingebauten Profile in der Reihenfolge des Dienstes.</summary>
    public IReadOnlyList<Profile> BuiltIn() =>
        [.. _arrival.Select(id => _profiles[id]).Where(p => p.BuiltIn)];

    public Profile? Find(string? profileId) =>
        profileId is not null && _profiles.TryGetValue(profileId, out var profile) ? profile : null;

    /// <summary>Der Stand aus profile.list ersetzt alles Bisherige.</summary>
    public void Replace(IEnumerable<Profile> profiles)
    {
        _profiles.Clear();
        _arrival.Clear();
        foreach (var profile in profiles)
        {
            Apply(profile);
        }
    }

    /// <summary>profile.changed: neu oder geändert.</summary>
    public void Apply(Profile profile)
    {
        if (!_profiles.ContainsKey(profile.Id))
        {
            _arrival.Add(profile.Id);
        }

        _profiles[profile.Id] = profile;
    }

    /// <summary>profile.removed.</summary>
    public void Remove(string profileId)
    {
        if (_profiles.Remove(profileId))
        {
            _arrival.Remove(profileId);
        }
    }

    /// <summary>
    /// Welches Profil nach einer Änderung gezeigt wird: das bisherige, solange es das gibt; sonst das erste
    /// eigene, sonst das erste eingebaute.
    /// </summary>
    public string? Selection(string? current)
    {
        if (Find(current) is not null)
        {
            return current;
        }

        return Own().Concat(BuiltIn()).FirstOrDefault()?.Id;
    }
}

/// <summary>Was die Oberfläche über eine CLI wissen muss, um ein Profil zu erklären, ohne die Adapter zu kennen.</summary>
/// <param name="Api">Die Sprache, die sie zu einer Quelle spricht; null: sie lässt sich an keine binden.</param>
/// <param name="ModelSwitch">Sie hat einen Schalter für ein Modell ohne Quelle (Vertrag 0004, N33).</param>
/// <param name="Shell">Ein Terminal ohne CLI und ohne Modell.</param>
/// <param name="OwnLogin">true: gehört zu keinem Anbieter mit Abo; ohne Quelle läuft sie über ihre eigene Anmeldung (Vertrag 0004, N44).</param>
public sealed record CliTraits(string Id, string? Api, bool ModelSwitch, bool Shell, bool OwnLogin = false);

/// <summary>Eine CLI in der Auswahl des Dialogs.</summary>
public sealed record CliChoice(string Id, string Name, string Note)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Note}";
}

/// <summary>Eine Quelle in der Auswahl des Dialogs; die erste Zeile steht für „keine".</summary>
/// <param name="Id">null: keine Quelle.</param>
/// <param name="Startable">Lässt sich wählen: die CLI kann mit dieser Quelle reden.</param>
public sealed record SourceChoice(string? Id, string Name, string Note, bool Startable)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Name}, {Note}";
}

/// <summary>Eine Zeile aus Stichwort und Angabe auf der Seite eines Profils.</summary>
/// <param name="Mono">Die Angabe ist etwas, das man abtippen könnte: Adresse, Argumente, Variablen.</param>
public sealed record FactLine(string Key, string Value, bool Mono = false)
{
    /// <summary>Wie ein Vorleseprogramm die Zeile nennt.</summary>
    public string Spoken => $"{Key}: {Value}";
}

/// <summary>Was sich an einem Profil gerade tun lässt, je mit dem Grund für das Gesperrte.</summary>
public sealed record ProfileActions(bool CanStart, string? StartBlock, bool CanEdit, bool CanRemove, string? RemoveBlock);

/// <summary>Was der Dialog zum Anlegen oder Bearbeiten eines Profils liefert.</summary>
public sealed record ProfileDraft(
    string Name,
    string HarnessId,
    string? SourceId,
    string? Model,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment);

/// <summary>Wie die Oberfläche Profile nennt. An einer Stelle, damit es überall gleich heißt.</summary>
public static class ProfileText
{
    /// <summary>
    /// Die CLIs aus Vertrag 0004 (Bindung je CLI, N33). Die Oberfläche kennt die Adapter nicht (Vertrag 0001)
    /// und führt die Tabelle deshalb selbst; ein Test hält sie mit dem Katalog des Dienstes gleich.
    /// </summary>
    public static IReadOnlyList<CliTraits> Clis { get; } =
    [
        new("claude", SourceApis.Anthropic, ModelSwitch: true, Shell: false),
        new("codex", SourceApis.OpenAiResponses, ModelSwitch: true, Shell: false),
        new("opencode", SourceApis.OpenAiChat, ModelSwitch: false, Shell: false, OwnLogin: true),
        new("agy", null, ModelSwitch: true, Shell: false),
        new("generic", null, ModelSwitch: false, Shell: true),
    ];

    /// <summary>Eine CLI, die die Tabelle nicht kennt, kann aus Sicht der Oberfläche nichts davon.</summary>
    public static CliTraits Traits(string harnessId) =>
        Clis.FirstOrDefault(c => c.Id == harnessId) ?? new CliTraits(harnessId, null, ModelSwitch: false, Shell: false);

    /// <summary>
    /// true: eine CLI aus einer Beschreibung (Katalog oder eigene). Ob sie sich an eine Quelle binden lässt
    /// und einen Schalter für ein Modell hat, steht in ihrer Beschreibung beim Dienst, nicht in der Tabelle
    /// der Oberfläche: der Dialog lässt die Eingabe zu, und der Dienst sagt, wenn sie nicht geht.
    /// </summary>
    public static bool Described(Harness? harness) => harness is { Origin: not HarnessOrigin.BuiltIn };

    /// <summary>
    /// true: ohne Quelle läuft die CLI über ihre eigene Anmeldung, nicht über ein Abo – jede beschriebene und
    /// OpenCode (Vertrag 0004, N44).
    /// </summary>
    public static bool OwnLogin(Harness? harness, string? harnessId = null) =>
        Described(harness) || Traits(harness?.Id ?? harnessId ?? string.Empty).OwnLogin;

    /// <summary>
    /// „Abo", „Lokal" oder „Netz": der Schlüssel der Farben in Theme.xaml. Die eigene Anmeldung einer
    /// beschriebenen CLI trägt bis zur Wahl der Anzeige (Vertrag 0008, V8) die Farben von „Netz": sie darf
    /// nicht aussehen wie etwas, das sicher nichts kostet.
    /// </summary>
    public static string BillingKey(Billing billing) => billing switch
    {
        Core.Billing.Subscription => "Abo",
        Core.Billing.Remote or Core.Billing.Unknown => "Netz",
        _ => "Lokal",
    };

    /// <summary>Das eine Wort an der Wahl eines Profils: „Abo", „Netz", „eigen" oder „lokal".</summary>
    public static string BillingChip(Billing billing) => billing switch
    {
        Core.Billing.Subscription => "Abo",
        Core.Billing.Remote => "Netz",
        Core.Billing.Unknown => "eigen",
        _ => "lokal",
    };

    /// <summary>Der Satz unter dem Namen eines startbaren Profils im Dialog „Neue Sitzung".</summary>
    public static string BillingNote(Billing billing) => billing switch
    {
        Core.Billing.Subscription => "läuft über dein Abo",
        Core.Billing.Remote => "läuft über die Quelle ins Netz",
        Core.Billing.Unknown => "läuft über die eigene Anmeldung der CLI",
        _ => "läuft lokal",
    };

    /// <summary>Worüber ein Profil läuft; mit dem Namen der Quelle, wenn sie das Modell ins Netz reicht.</summary>
    public static string Billing(Profile profile, ModelSource? source) =>
        profile.Billing == Core.Billing.Remote && source is not null
            ? $"über {source.Name} ins Netz"
            : ProjectText.Billing(profile.Billing);

    /// <summary>
    /// Die Marke in der Liste der Profile. Kurz, damit der Name daneben lesbar bleibt: welche Quelle ins Netz
    /// reicht, steht in der Zeile darunter und auf der Seite des Profils.
    /// </summary>
    public static string ListChip(Billing billing) => billing switch
    {
        Core.Billing.Remote => "Netz",
        Core.Billing.Unknown => "eigene Anmeldung",
        _ => ProjectText.Billing(billing),
    };

    /// <summary>Name und Fassung der CLI; „abgeschaltet" oder „nicht installiert", wenn sie fehlt.</summary>
    public static string Cli(Profile profile, Harness? harness) =>
        harness is null ? profile.HarnessId
        : !harness.Enabled ? $"{harness.Name} · abgeschaltet"
        : Traits(harness.Id).Shell ? harness.Name
        : !harness.Installed ? $"{harness.Name} · nicht installiert"
        : string.IsNullOrWhiteSpace(harness.Version) ? harness.Name
        : $"{harness.Name} {harness.Version}";

    /// <summary>Die Zeile unter dem Namen in der Liste: woraus das Profil besteht, oder warum es nicht startet.</summary>
    public static string ListLine(Profile profile, Harness? harness, ModelSource? source)
    {
        if (SecretText.WaitsForUnlock(profile))
        {
            // Kein „nicht startbar": der Start fragt nach dem Passwort und geht dann (Vertrag 0009, „Oberfläche").
            return SecretText.StartAsks;
        }

        if (!profile.Startable)
        {
            return $"nicht startbar: {profile.Reason ?? "ohne Grund"}";
        }

        if (Traits(profile.HarnessId).Shell)
        {
            return "Terminal ohne CLI";
        }

        var parts = new List<string> { profile.BuiltIn ? Cli(profile, harness) : harness?.Name ?? profile.HarnessId };
        if (profile.SourceId is { } sourceId)
        {
            parts.Add(source?.Name ?? sourceId);
        }

        if (profile.Model is { } model)
        {
            parts.Add(model);
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Der Satz unter den Knöpfen: wohin eine Sitzung mit diesem Profil spricht.</summary>
    public static string Why(Profile profile, ModelSource? source)
    {
        const string Keys = "Schlüsselvariablen entfernt der Hub bei jedem Profil aus der Sitzung.";
        if (Traits(profile.HarnessId).Shell)
        {
            return "Ein Terminal ohne CLI und ohne Modell. " + Keys;
        }

        return profile.Billing switch
        {
            Core.Billing.Subscription =>
                "Läuft über dein Abo: die CLI meldet sich an wie sonst auch, der Hub startet sie nur im Terminal. " + Keys,
            Core.Billing.Remote when source is not null && SourceText.IsNetwork(source) =>
                $"{source.Name} liegt im Netz: das Modell rechnet nicht auf diesem Rechner, und was es kostet, bestimmt "
                + "dein Konto bei der Quelle. Der Hub fragt sie nie selbst; ob sie antwortet, zeigt erst die Sitzung. "

                // „Entfernt jede Schlüsselvariable" wäre hier falsch: den Schlüssel der Quelle bekommt die Sitzung.
                + (source.KeyVariable is { } variable
                    ? $"Den Schlüssel der Quelle bekommt nur die Sitzung, aus der Variable {variable}; alle anderen "
                        + "Schlüsselvariablen entfernt der Hub wie bei jedem Profil."
                    : Keys),
            Core.Billing.Remote =>
                $"{source?.Name ?? "Die Quelle"} reicht dieses Modell ins Netz weiter: es rechnet nicht auf diesem Rechner, "
                + "und was es kostet, bestimmt dein Konto bei der Quelle – das kann auch ein Abo dort sein. " + Keys,
            Core.Billing.Unknown =>
                "Läuft über die eigene Anmeldung der CLI. Ob dahinter ein Abo steht oder ein Schlüssel, den die CLI "
                + "selbst gespeichert hat, sieht der Hub nicht. " + Keys,
            // Lokal heißt auch: noch nie gesehen. Behauptet wird es erst, wenn die Quelle das Modell führt.
            _ when source is not null && source.Models.All(m => m.Name != profile.Model) =>
                "Gilt als lokal, solange die Quelle nichts anderes sagt; gerade führt sie das Modell nicht. " + Keys,
            _ => "Läuft ganz auf diesem Rechner: kein Abo, keine API. " + Keys,
        };
    }

    /// <summary>Der Abschnitt „Läuft über": CLI, Quelle, Modell und die Sprache zwischen beiden.</summary>
    public static IReadOnlyList<FactLine> RunsOver(Profile profile, Harness? harness, ModelSource? source)
    {
        var traits = Traits(profile.HarnessId);
        var lines = new List<FactLine> { new("CLI", Cli(profile, harness)) };
        if (profile.SourceId is { } sourceId)
        {
            lines.Add(source is null
                ? new FactLine("Quelle", $"{sourceId} · gibt es nicht mehr")
                : new FactLine("Quelle", $"{source.Name} · {SourceText.State(source)} · {source.Endpoint}"));
            lines.Add(new FactLine("Modell", ModelWithNote(profile, source)));
            lines.Add(new FactLine(
                "Sprache",
                traits.Api is { } api ? SourceText.ApiName(api)
                : Described(harness) ? "nennt die Beschreibung der CLI"
                : "keine: diese CLI lässt sich an keine Quelle binden"));
            if (source?.KeyVariable is { } variable)
            {
                lines.Add(new FactLine("Schlüssel", $"aus der Variable {variable}; den Wert kennt nur die Sitzung"));
            }

            if (source is { ToolCalls: false })
            {
                lines.Add(new FactLine("Werkzeuge", "Diese Quelle reicht keine Werkzeugaufrufe durch: die CLI kann reden, aber keine Dateien ändern oder Befehle ausführen."));
            }

            return lines;
        }

        if (traits.Shell)
        {
            lines.Add(new FactLine("Modell", "keines"));
            return lines;
        }

        lines.Add(new FactLine("Quelle", "keine: die CLI nutzt dein Abo"));
        lines.Add(new FactLine("Modell", profile.Model ?? "wählt die CLI selbst; in der Sitzung umstellbar"));
        return lines;
    }

    /// <summary>Das Modell mit dem, was die Quelle gerade dazu sagt.</summary>
    public static string ModelWithNote(Profile profile, ModelSource? source)
    {
        var name = profile.Model ?? "–";
        if (source is null)
        {
            return name;
        }

        if (SourceText.IsNetwork(source))
        {
            // Der Hub fragt eine Quelle im Netz nicht: der Name steht da, wie der Nutzer ihn eingetragen hat.
            return $"{name} · im Netz, vom Hub nicht geprüft";
        }

        if (source.Models.FirstOrDefault(m => m.Name == profile.Model) is not { } model)
        {
            if (source.State == SourceState.Running && source.Models.Count == 0 && source.Kind == SourceRules.CompatibleKind)
            {
                return $"{name} · die Quelle nennt dem Hub keine Modelle";
            }

            return source.State == SourceState.Running
                ? $"{name} · führt die Quelle nicht"
                : $"{name} · die Quelle nennt ihre Modelle erst, wenn sie läuft";
        }

        if (model.Remote)
        {
            return $"{name} · über {SourceText.KindName(source.Kind)} im Netz";
        }

        var size = SourceText.Size(model.SizeBytes);
        return size == "–" ? $"{name} · auf diesem Rechner" : $"{name} · auf diesem Rechner · {size}";
    }

    /// <summary>Der Abschnitt „Start": was das Profil der CLI mitgibt und was der Hub dazutut.</summary>
    public static IReadOnlyList<FactLine> Start(Profile profile)
    {
        var traits = Traits(profile.HarnessId);
        var hub = traits.Shell ? "Nichts: die Shell startet, wie sie ist."
            : profile.SourceId is not null ? "Der Hub bindet die CLI an die Quelle und nennt das Modell. Kein Schalter, der ohne Terminal startet oder deine Zustimmung überspringt."
            : profile.Model is not null ? "Der Hub nennt der CLI das Modell. Kein Schalter, der ohne Terminal startet oder deine Zustimmung überspringt."
            : "Nur was die CLI für ihre Zustandsmeldungen braucht. Kein Schalter, der ohne Terminal startet oder deine Zustimmung überspringt.";
        return
        [
            new FactLine("Argumente", profile.Arguments.Count == 0 ? "keine eigenen" : CommandLine(profile.Arguments), Mono: profile.Arguments.Count > 0),
            new FactLine(
                "Umgebung",
                profile.Environment.Count == 0 ? "keine eigene" : string.Join(Environment.NewLine, EnvironmentLines(profile.Environment)),
                Mono: profile.Environment.Count > 0),
            new FactLine("Dazu vom Hub", hub),
        ];
    }

    /// <summary>Argumente in einer Zeile, zum Lesen; solche mit Leerzeichen in Anführungszeichen.</summary>
    public static string CommandLine(IReadOnlyList<string> arguments) =>
        string.Join(' ', arguments.Select(part => part.Contains(' ') ? $"\"{part}\"" : part));

    /// <summary>Die Umgebung zum Lesen: „NAME=wert" oder „NAME wird entfernt", nach Namen.</summary>
    public static IReadOnlyList<string> EnvironmentLines(IReadOnlyDictionary<string, string?> environment) =>
    [
        .. environment
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Value is null ? $"{pair.Key} wird entfernt" : $"{pair.Key}={pair.Value}"),
    ];

    /// <summary>Die Umgebung für das Eingabefeld: „NAME=wert" setzt, „NAME" allein entfernt.</summary>
    public static string EnvironmentText(IReadOnlyDictionary<string, string?> environment) => string.Join(
        Environment.NewLine,
        environment
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Value is null ? pair.Key : $"{pair.Key}={pair.Value}"));

    /// <summary>
    /// Liest das Eingabefeld der Umgebung: eine Variable je Zeile, „NAME=wert" setzt sie, „NAME" ohne
    /// Gleichheitszeichen entfernt sie aus der Sitzung. Liefert null und den Grund, wenn eine Zeile nicht taugt.
    /// </summary>
    public static IReadOnlyDictionary<string, string?>? ParseEnvironment(string? text, out string? problem)
    {
        problem = null;
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var split = line.IndexOf('=', StringComparison.Ordinal);
            var name = (split < 0 ? line : line[..split]).Trim();
            if (name.Length == 0)
            {
                problem = $"Die Zeile „{line}“ nennt keine Variable.";
                return null;
            }

            if (!result.TryAdd(name, split < 0 ? null : line[(split + 1)..]))
            {
                problem = $"Die Variable {name} steht zweimal da.";
                return null;
            }
        }

        return result;
    }

    /// <summary>Was sich tun lässt (Vertrag 0004, Regeln 18, 20 und 25), mit dem Grund für das Gesperrte.</summary>
    public static ProfileActions Actions(Profile profile, IEnumerable<Session> sessions)
    {
        var running = sessions.FirstOrDefault(s => s.ProfileId == profile.Id && !StateMachine.IsFinal(s.State));
        var removeBlock = profile.BuiltIn ? "Eingebaute Profile lassen sich nicht ändern oder löschen, nur kopieren."
            : running is not null ? $"Mit dem Profil läuft noch die Sitzung „{running.Title}“. Erst beenden, dann löschen."
            : null;
        // Am geschlossenen Schlüsselspeicher bleibt „Sitzung starten" offen: der Start fragt nach dem Passwort.
        var canStart = SecretText.CanStart(profile);
        return new ProfileActions(
            CanStart: canStart,
            StartBlock: canStart ? null : profile.Reason ?? "Das Profil ist nicht startbar.",
            CanEdit: !profile.BuiltIn,
            CanRemove: removeBlock is null,
            RemoveBlock: removeBlock);
    }

    /// <summary>
    /// Die CLIs für den Dialog, in der Reihenfolge des Dienstes. Eine mit ungültiger Beschreibung steht nicht
    /// darin: für sie lässt sich kein Profil anlegen.
    /// </summary>
    public static IReadOnlyList<CliChoice> CliChoices(IEnumerable<Harness> harnesses) =>
    [
        .. harnesses.Where(h => h.Problem is null).Select(h => new CliChoice(
            h.Id,
            h.Name,
            !h.Enabled ? "abgeschaltet"
            : Traits(h.Id).Shell ? "Terminal ohne CLI und ohne Modell"
            : !h.Installed ? "nicht installiert"
            : string.IsNullOrWhiteSpace(h.Version) ? "installiert"
            : h.Version)),
    ];

    /// <summary>
    /// Die Quellen für den Dialog: zuerst „keine", dann jede Quelle mit ihrem Stand. Eine Quelle, mit der die
    /// gewählte CLI nie reden kann, steht mit dem Grund da und lässt sich nicht wählen.
    /// </summary>
    public static IReadOnlyList<SourceChoice> SourceChoices(Harness? harness, IEnumerable<ModelSource> sources)
    {
        var traits = Traits(harness?.Id ?? string.Empty);
        var name = harness?.Name ?? "Die CLI";
        var none = new SourceChoice(
            null,
            "Keine Quelle",
            traits.Shell ? "ein Terminal braucht keine" : "die CLI nutzt dein Abo und meldet sich an wie sonst auch",
            Startable: true);
        return
        [
            none,
            .. sources.Select(source =>
            {
                var state = $"{SourceText.KindName(source.Kind)} · {SourceText.State(source)}";
                var usable = source.ToolCalls ? state : state + " · ohne Werkzeugaufrufe";
                return traits.Shell ? new SourceChoice(source.Id, source.Name, "ein Terminal ohne Modell braucht keine Quelle", Startable: false)
                    : Described(harness) ? new SourceChoice(source.Id, source.Name, $"{usable} · ob {name} damit reden kann, prüft der Dienst", Startable: true)
                    : traits.Api is not { } api ? new SourceChoice(
                        source.Id,
                        source.Name,
                        SourceText.IsNetwork(source) ? $"{name} lässt sich an keine Quelle binden" : $"{name} lässt sich an keine lokale Quelle binden",
                        Startable: false)
                    : !source.Apis.Contains(api) ? new SourceChoice(source.Id, source.Name, $"{name} braucht {SourceText.ApiName(api)}; das spricht diese Quelle nicht", Startable: false)
                    : SourceText.BasePathBlock(source, api) is { } block ? new SourceChoice(source.Id, source.Name, $"{name} {block}", Startable: false)
                    : new SourceChoice(source.Id, source.Name, usable, Startable: true);
            }),
        ];
    }

    /// <summary>Der Satz unter dem Feld „Modell" im Dialog, wenn eine Quelle gewählt ist: was dort stehen darf.</summary>
    public static string ModelNote(ModelSource? source) =>
        source is null ? "Diese Quelle gibt es nicht mehr; ihre Modelle sind unbekannt."
        : source.Models.Count > 0 ? "Eines aus der Liste wählen oder den Namen eintragen. Der Hub lädt kein Modell nach: führt die Quelle es nicht, startet das Profil nicht."
        : SourceText.IsNetwork(source) ? "Im Netz fragt der Hub nicht nach Modellen: trage den Namen ein, wie die Quelle ihn nennt. Ob er stimmt, zeigt erst die Sitzung."
        : source.State == SourceState.Running && source.Kind == SourceRules.CompatibleKind ? "Die Quelle nennt dem Hub kein Modell: trage den Namen ein, wie sie ihn nennt."
        : (SourceText.NoModels(source) ?? string.Empty) + " Den Namen kannst du trotzdem eintragen.";

    /// <summary>
    /// Worüber ein Profil mit dieser Eingabe liefe, schon im Dialog: dieselbe Ableitung wie im Dienst (Regel 19),
    /// soweit die Oberfläche sie kennt. Führt die Quelle das Modell gerade nicht, bleibt es offen.
    /// </summary>
    /// <param name="harness">Die gewählte CLI; eine beschriebene läuft ohne Quelle über ihre eigene Anmeldung (Vertrag 0008, Regel 5).</param>
    public static string Preview(ProfileDraft draft, ModelSource? source, Harness? harness = null)
    {
        if (draft.SourceId is null)
        {
            return Traits(draft.HarnessId).Shell ? "Läuft lokal: ein Terminal ohne Modell."
                : OwnLogin(harness, draft.HarnessId) ? "Läuft über die eigene Anmeldung der CLI: ob dahinter ein Abo steht oder ein Schlüssel, sieht der Hub nicht."
                : "Läuft über dein Abo: ohne Quelle meldet sich die CLI an wie sonst auch.";
        }

        if (source is not null && SourceText.IsNetwork(source))
        {
            return $"Läuft über {source.Name} ins Netz: das Modell rechnet nicht auf diesem Rechner, und was es kostet, bestimmt dein Konto bei der Quelle.";
        }

        if (source?.Models.FirstOrDefault(m => m.Name == draft.Model) is not { } model)
        {
            return "Läuft lokal oder über die Quelle ins Netz: das sagt die Quelle, sobald sie das Modell führt.";
        }

        return model.Remote
            ? $"Läuft über {source.Name} ins Netz: das Modell rechnet nicht auf diesem Rechner."
            : "Läuft lokal: das Modell rechnet auf diesem Rechner, ohne Abo und ohne API.";
    }

    /// <summary>Der Name für die Kopie eines Profils: frei unter den vorhandenen und nicht länger als erlaubt.</summary>
    public static string CopyName(string name, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        for (var number = 1; ; number++)
        {
            var suffix = number == 1 ? " (Kopie)" : $" (Kopie {number})";
            var stem = name.Length + suffix.Length > ProfileRules.MaxNameLength
                ? name[..(ProfileRules.MaxNameLength - suffix.Length)].TrimEnd()
                : name;
            if (!used.Contains(stem + suffix))
            {
                return stem + suffix;
            }
        }
    }

    /// <summary>
    /// Was an einer Eingabe nicht taugt, bevor sie zum Dienst geht; null, wenn sie hinausdarf. Dieselben
    /// Regeln wie im Dienst (ProfileRules); der prüft alles noch einmal und dazu, was nur er wissen kann.
    /// </summary>
    /// <param name="harness">Die gewählte CLI; ob eine beschriebene einen Schalter für ein Modell hat, weiß nur der Dienst.</param>
    public static string? Problem(ProfileDraft draft, Harness? harness = null)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            return "Der Name fehlt.";
        }

        if (draft.Name.Length > ProfileRules.MaxNameLength)
        {
            return $"Der Name ist länger als {ProfileRules.MaxNameLength} Zeichen.";
        }

        var traits = Traits(draft.HarnessId);
        if (draft.SourceId is not null && draft.Model is null)
        {
            return "Ein Profil mit Quelle nennt ein Modell: der Hub wählt nie selbst eines.";
        }

        if (draft.SourceId is null && draft.Model is not null && !traits.ModelSwitch && !Described(harness))
        {
            return traits.Shell
                ? "Ein Terminal hat kein Modell."
                : "Diese CLI hat keinen Schalter für ein Modell; ohne Quelle wählst du es in der Sitzung.";
        }

        return (draft.Model is { } model ? ProfileRules.ModelProblem(model) : null)
            ?? ProfileRules.ArgumentProblem(draft.Arguments)
            ?? ProfileRules.EnvironmentProblem(draft.Environment);
    }

    /// <summary>profile.create aus der Eingabe.</summary>
    public static ProfileCreateParams Create(ProfileDraft draft) => new(
        draft.Name,
        draft.HarnessId,
        draft.SourceId,
        draft.Model,
        draft.Arguments.Count == 0 ? null : draft.Arguments,
        draft.Environment.Count == 0 ? null : draft.Environment);

    /// <summary>
    /// profile.update: nur was sich geändert hat. Ein leeres <c>sourceId</c> oder <c>model</c> nimmt es weg
    /// (Vertrag 0004, N32).
    /// </summary>
    public static ProfileUpdateParams Changes(Profile profile, ProfileDraft draft) => new(
        profile.Id,
        Name: draft.Name == profile.Name ? null : draft.Name,
        HarnessId: draft.HarnessId == profile.HarnessId ? null : draft.HarnessId,
        SourceId: draft.SourceId == profile.SourceId ? null : draft.SourceId ?? string.Empty,
        Model: draft.Model == profile.Model ? null : draft.Model ?? string.Empty,
        Arguments: draft.Arguments.SequenceEqual(profile.Arguments) ? null : draft.Arguments,
        Environment: SameEnvironment(draft.Environment, profile.Environment) ? null : draft.Environment);

    private static bool SameEnvironment(IReadOnlyDictionary<string, string?> one, IReadOnlyDictionary<string, string?> other) =>
        one.Count == other.Count
        && one.All(pair => other.TryGetValue(pair.Key, out var value) && value == pair.Value);
}
