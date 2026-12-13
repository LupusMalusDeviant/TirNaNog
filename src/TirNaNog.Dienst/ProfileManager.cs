using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Ein Profil, bereit zum Start: sein Adapter, die Auskunft über die CLI und die Quelle, wenn es eine nennt.</summary>
public sealed record ResolvedProfile(IHarnessAdapter Adapter, HarnessInfo Info, Profile Profile, SourceInfo? Source);

/// <summary>
/// Die Profile (Vertrag 0004, Regeln 18 bis 25): die eingebauten je CLI und die eigenen des Nutzers. Rechnet
/// für jedes aus, worüber es läuft und ob es startbar ist. Ruft keine CLI und keine Quelle auf; den Stand der
/// Quellen bekommt es gereicht.
/// </summary>
public sealed class ProfileManager
{
    private readonly Lock _lock = new();
    private readonly SqliteProfileStore _store;
    private readonly Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> _harnesses;
    private readonly Func<IReadOnlyList<ModelSource>> _sources;
    private readonly Func<IReadOnlyList<Session>> _running;
    private readonly Func<string, string?> _variable;
    private readonly Dictionary<string, Profile> _own = new(StringComparer.Ordinal);

    /// <summary>Was die Clients von jedem eigenen Profil zuletzt gehört haben; daran hängt profile.changed.</summary>
    private readonly Dictionary<string, (bool Startable, string? Reason, Billing Billing)> _told = new(StringComparer.Ordinal);

    /// <param name="harnesses">Die Adapter mit dem, was über ihre CLI bekannt ist.</param>
    /// <param name="sources">Die Quellen mit ihrem letzten Stand.</param>
    /// <param name="running">Die laufenden Sitzungen; ein Profil in Benutzung lässt sich nicht löschen.</param>
    /// <param name="variable">
    /// Liest eine Umgebungsvariable des Dienstes. Gebraucht wird nur, ob die Schlüsselvariable einer Quelle
    /// gesetzt ist (Vertrag 0008, Regel 23); der Wert wird hier weder gemerkt noch weitergegeben.
    /// </param>
    public ProfileManager(
        SqliteProfileStore store,
        Func<IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)>> harnesses,
        Func<IReadOnlyList<ModelSource>> sources,
        Func<IReadOnlyList<Session>> running,
        Func<string, string?>? variable = null)
    {
        _store = store;
        _harnesses = harnesses;
        _sources = sources;
        _running = running;
        _variable = variable ?? Environment.GetEnvironmentVariable;
        foreach (var profile in store.LoadAll())
        {
            _own[profile.Id] = profile;
        }
    }

    public Action<Profile>? OnProfileChanged { get; set; }

    public Action<string>? OnProfileRemoved { get; set; }

    /// <summary>Erst die eingebauten in der Reihenfolge der Adapter, dann die eigenen nach Namen.</summary>
    public IReadOnlyList<Profile> List()
    {
        var harnesses = _harnesses();
        var sources = _sources();
        var own = Own();

        // Eine beschriebene CLI zeigt ihr festes Profil erst, wenn sie installiert ist. Trägt ein eigenes
        // Profil schon dessen Kennung (es war vor der CLI da), gilt das eigene.
        var profiles = harnesses
            .Where(h => AdapterCatalog.HasProfile(h.Adapter, h.Info))
            .Select(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info))
            .Where(profile => own.TrueForAll(o => o.Id != profile.Id))
            .ToList();
        foreach (var stored in own.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id, StringComparer.Ordinal))
        {
            var profile = Shown(Evaluate(stored, harnesses, sources));
            profiles.Add(profile);

            // Was dieser Aufruf Neues ergibt, sollen auch die anderen Clients erfahren.
            if (Remember(profile))
            {
                OnProfileChanged?.Invoke(profile);
            }
        }

        return profiles;
    }

    public Profile Create(ProfileCreateParams parameters)
    {
        var harnesses = _harnesses();
        var sources = _sources();
        Profile stored;
        lock (_lock)
        {
            var draft = Check(
                id: string.Empty,
                parameters.Name,
                parameters.HarnessId,
                Blank(parameters.SourceId),
                Blank(parameters.Model),
                parameters.Arguments ?? [],
                parameters.Environment ?? ProfileRules.NoEnvironment,
                harnesses,
                sources);
            var taken = harnesses.Select(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info).Id).Concat(_own.Keys).ToList();
            stored = draft with { Id = ProjectRules.Unique(ProfileRules.Slug(draft.Name), taken) };
            _own[stored.Id] = stored;
        }

        return Publish(stored, harnesses, sources, always: true);
    }

    public Profile Update(ProfileUpdateParams parameters)
    {
        var harnesses = _harnesses();
        var sources = _sources();
        Profile stored;
        lock (_lock)
        {
            var old = RequireOwn(parameters.ProfileId, harnesses);
            stored = Check(
                old.Id,
                parameters.Name ?? old.Name,
                parameters.HarnessId ?? old.HarnessId,
                parameters.SourceId is null ? old.SourceId : Blank(parameters.SourceId),
                parameters.Model is null ? old.Model : Blank(parameters.Model),
                parameters.Arguments ?? old.Arguments,
                parameters.Environment ?? old.Environment,
                harnesses,
                sources);

            // Die Abrechnung, die zuletzt gesehen wurde, gilt nur für dieselbe Quelle mit demselben Modell.
            if (stored.SourceId is not null && stored.SourceId == old.SourceId && stored.Model == old.Model)
            {
                stored = stored with { Billing = old.Billing };
            }

            _own[stored.Id] = stored;
        }

        return Publish(stored, harnesses, sources, always: true);
    }

    public void Remove(string profileId)
    {
        var harnesses = _harnesses();
        var running = _running();
        lock (_lock)
        {
            RequireOwn(profileId, harnesses);
            var session = running.FirstOrDefault(s => s.ProfileId == profileId);
            if (session is not null)
            {
                throw Invalid(null, $"Mit dem Profil läuft noch die Sitzung „{session.Title}“. Erst beenden, dann löschen.");
            }

            _own.Remove(profileId);
            _told.Remove(profileId);
        }

        _store.Delete(profileId);
        OnProfileRemoved?.Invoke(profileId);
    }

    /// <summary>Nennt ein Profil diese Quelle? Dann lässt sie sich nicht entfernen.</summary>
    public bool UsesSource(string sourceId)
    {
        lock (_lock)
        {
            return _own.Values.Any(p => p.SourceId == sourceId);
        }
    }

    /// <summary>Die Quelle eines Profils; null, wenn es keine nennt oder es das Profil nicht gibt.</summary>
    public string? SourceOf(string profileId)
    {
        lock (_lock)
        {
            return _own.TryGetValue(profileId, out var profile) ? profile.SourceId : null;
        }
    }

    /// <summary>Gibt es das Profil, eingebaut oder eigen?</summary>
    public bool Exists(string profileId)
    {
        lock (_lock)
        {
            if (_own.ContainsKey(profileId))
            {
                return true;
            }
        }

        return _harnesses().Any(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info).Id == profileId);
    }

    /// <summary>
    /// Das Profil für einen Start. Ist es unbekannt oder nicht startbar, ist das der Fehler -32003 mit dem
    /// Grund.
    /// </summary>
    public ResolvedProfile Resolve(string profileId)
    {
        var harnesses = _harnesses();
        Profile? stored;
        lock (_lock)
        {
            _own.TryGetValue(profileId, out stored);
        }

        if (stored is null)
        {
            foreach (var (adapter, info) in harnesses)
            {
                var builtIn = AdapterCatalog.ProfileFor(adapter, info);
                if (builtIn.Id == profileId)
                {
                    return builtIn.Startable
                        ? new ResolvedProfile(adapter, info, builtIn, null)
                        : throw NotStartable(builtIn.Reason ?? "Profil nicht startbar.");
                }
            }

            throw NotStartable($"Profil unbekannt: {profileId}");
        }

        var sources = _sources();
        var profile = Evaluate(stored, harnesses, sources);
        if (!profile.Startable)
        {
            throw NotStartable(profile.Reason ?? "Profil nicht startbar.");
        }

        var harness = harnesses.First(h => h.Adapter.Id == profile.HarnessId);
        var source = profile.SourceId is null ? null : Info(sources.First(s => s.Id == profile.SourceId));
        return new ResolvedProfile(harness.Adapter, harness.Info, profile, source);
    }

    /// <summary>
    /// Eine Quelle hat sich geändert: die Profile, die sie nennen, können startbar geworden sein oder nicht
    /// mehr. Gemeldet wird nur, was sich für die Clients geändert hat.
    /// </summary>
    public void SourceChanged(ModelSource source)
    {
        List<Profile> affected;
        lock (_lock)
        {
            affected = [.. _own.Values.Where(p => p.SourceId == source.Id)];
        }

        if (affected.Count == 0)
        {
            return;
        }

        var harnesses = _harnesses();
        var sources = _sources();
        foreach (var stored in affected)
        {
            Publish(stored, harnesses, sources, always: false);
        }
    }

    /// <summary>Der Fehler -32003 mit dem Grund als Text und in den Daten.</summary>
    public static RpcException NotStartable(string reason) => new(
        ErrorCodes.ProfileNotStartable,
        reason,
        RpcConnection.ToElement(new ReasonData(reason), ProtocolJson.Default.ReasonData));

    /// <summary>Der Name einer Sprache, wie die Oberfläche ihn zeigt.</summary>
    public static string ApiName(string api) => api switch
    {
        SourceApis.Anthropic => "Anthropic Messages",
        SourceApis.OpenAiChat => "OpenAI Chat",
        SourceApis.OpenAiResponses => "OpenAI Responses",
        _ => api,
    };

    /// <summary>
    /// Die Quelle, wie ein Adapter sie sieht. Liegt ihr Schlüssel im Schlüsselspeicher, bekommt der Adapter
    /// den festen Namen <c>TIRNANOG_SOURCE_KEY</c> statt der Variable des Nutzers (Vertrag 0009, Regeln 6 und 7);
    /// den Wert sieht er in keinem Fall.
    /// </summary>
    private static SourceInfo Info(ModelSource source) => new(
        source.Kind,
        new Uri(source.Endpoint),
        source.Apis,
        source.BasePath,
        source.Key == SourceKeyOrigin.Store ? SecretRules.SourceKeyVariable : source.KeyVariable);

    /// <summary>Der Grund, wenn der Schlüssel einer Quelle im geschlossenen Schlüsselspeicher liegt (Vertrag 0009, Regel 10).</summary>
    public static string KeyLocked(string sourceName) =>
        $"Der Schlüsselspeicher ist zu. Schließe ihn auf: dort liegt der Schlüssel der Quelle {sourceName}.";

    /// <summary>Der Grund, wenn sich der gespeicherte Schlüssel einer Quelle nicht mehr lesen lässt (Vertrag 0009, Regel 10).</summary>
    public static string KeyUnreadable(string sourceName) =>
        $"Der gespeicherte Schlüssel der Quelle {sourceName} ist nicht lesbar; trage ihn neu ein.";

    /// <summary>Der Grund, wenn die Schlüsselvariable einer Quelle nicht gesetzt ist (Vertrag 0008, Regel 23).</summary>
    public static string KeyMissing(string variable, string sourceName) =>
        $"Die Variable {variable} mit dem Schlüssel der Quelle {sourceName} ist nicht gesetzt. Setze sie und starte den Dienst neu: "
        + "er kennt nur, was bei seinem Start gesetzt war.";

    /// <summary>Der Grund, wenn die gespeicherten Argumente eines Profils die Regeln nicht erfüllen (Vertrag 0004, N46).</summary>
    public static string BrokenArguments(string problem) =>
        $"Dieses Profil startet nicht, bis seine Argumente geändert sind: {problem}";

    /// <summary>Der Grund, wenn die gespeicherte Umgebung eines Profils die Regeln nicht erfüllt (Vertrag 0004, N47).</summary>
    public static string BrokenEnvironment(string problem) =>
        $"Dieses Profil startet nicht, bis seine Umgebung geändert ist: {problem}";

    /// <summary>
    /// Ein Profil, wie es den Dienst verlässt (Vertrag 0004, N46 und N47): der Wert hinter einem Schalter für
    /// Zugangsdaten in seinen Argumenten und der Wert einer Variable für Zugangsdaten in seiner Umgebung sind
    /// geschwärzt. In der Ablage und im Speicher bleibt es, wie es ist.
    /// </summary>
    private static Profile Shown(Profile profile)
    {
        var arguments = ProfileRules.Redact(profile.Arguments);
        var environment = ProfileRules.RedactEnvironment(profile.Environment);
        return ReferenceEquals(arguments, profile.Arguments) && ReferenceEquals(environment, profile.Environment)
            ? profile
            : profile with { Arguments = arguments, Environment = environment };
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static RpcException Invalid(string? field, string reason) => new(
        ErrorCodes.ProfileInvalid,
        reason,
        JsonSerializer.SerializeToElement(new ProfileErrorData(field, reason), ProtocolJson.Default.ProfileErrorData));

    private List<Profile> Own()
    {
        lock (_lock)
        {
            return [.. _own.Values];
        }
    }

    /// <summary>Das eigene Profil mit dieser Kennung. Nur unter <see cref="_lock"/> aufrufen.</summary>
    private Profile RequireOwn(string profileId, IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> harnesses)
    {
        if (_own.TryGetValue(profileId, out var profile))
        {
            return profile;
        }

        throw harnesses.Any(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info).Id == profileId)
            ? Invalid(null, "Ein eingebautes Profil lässt sich nicht ändern oder löschen, nur kopieren.")
            : Invalid("profileId", $"Profil unbekannt: {profileId}");
    }

    /// <summary>
    /// Prüft alle Felder eines Profils und liefert es in der Form für die Ablage. Nur unter
    /// <see cref="_lock"/> aufrufen: der Name muss unter den Profilen eindeutig bleiben.
    /// </summary>
    private Profile Check(
        string id,
        string? name,
        string? harnessId,
        string? sourceId,
        string? model,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string?> environment,
        IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> harnesses,
        IReadOnlyList<ModelSource> sources)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw Invalid("name", "Das Profil braucht einen Namen.");
        }

        if (name.Length > ProfileRules.MaxNameLength || name.Any(char.IsControl))
        {
            throw Invalid("name", $"Der Name ist länger als {ProfileRules.MaxNameLength} Zeichen oder enthält Steuerzeichen.");
        }

        var builtIn = harnesses.Select(h => AdapterCatalog.ProfileFor(h.Adapter, h.Info));
        if (builtIn.Concat(_own.Values).Any(p => p.Id != id && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw Invalid("name", $"Ein Profil mit dem Namen „{name}“ gibt es schon.");
        }

        var adapter = harnesses.FirstOrDefault(h => h.Adapter.Id == harnessId).Adapter
            ?? throw Invalid("harnessId", $"Unbekannte CLI: {harnessId}. Es gibt {string.Join(", ", harnesses.Select(h => h.Adapter.Id))}.");

        var described = adapter is DescribedAdapter;
        if (model is not null
            && (described ? HarnessDescriptionRules.ModelProblem(model) : ProfileRules.ModelProblem(model)) is { } modelProblem)
        {
            throw Invalid("model", modelProblem);
        }

        ModelSource? source = null;
        if (sourceId is not null)
        {
            source = sources.FirstOrDefault(s => s.Id == sourceId)
                ?? throw Invalid("sourceId", $"Quelle unbekannt: {sourceId}");
            if (adapter.Id == AdapterCatalog.GenericId)
            {
                throw Invalid("sourceId", $"{adapter.Name} ist ein Terminal ohne Modell und braucht keine Quelle.");
            }

            if (model is null)
            {
                throw Invalid("model", "Ein Profil mit Quelle nennt ein Modell: der Hub wählt nie selbst eines.");
            }
        }
        else if (model is not null && adapter.ModelArguments(model) is null)
        {
            throw Invalid(
                "model",
                adapter.Id == AdapterCatalog.GenericId
                    ? $"{adapter.Name} ist ein Terminal ohne Modell."
                    : $"{adapter.Name} hat keinen Schalter für ein Modell; ohne Quelle wählst du es in der Sitzung.");
        }

        if (ProfileRules.ArgumentProblem(arguments) is { } argumentProblem)
        {
            throw Invalid("arguments", argumentProblem);
        }

        if (ProfileRules.EnvironmentProblem(environment) is { } environmentProblem)
        {
            throw Invalid("environment", environmentProblem);
        }

        // Vertrag 0008, Regel 22: über eine Quelle im Netz läuft ein Profil immer „remote".
        var remote = source?.Scope == SourceScopes.Network
            || source?.Models.FirstOrDefault(m => m.Name == model)?.Remote == true;
        return new Profile(
            id,
            name,
            adapter.Id,
            ProfileRules.BillingOf(adapter.Id == AdapterCatalog.GenericId, source is not null, remote, AdapterCatalog.OwnLogin(adapter)),
            Startable: false,
            Reason: null)
        {
            SourceId = sourceId,
            Model = model,
            Arguments = [.. arguments],
            Environment = environment.Count == 0
                ? ProfileRules.NoEnvironment
                : new Dictionary<string, string?>(environment, StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    /// Rechnet aus, worüber ein eigenes Profil läuft und ob es startbar ist (Regeln 19 und 20). Der Grund
    /// nennt zuerst, was sich nie von selbst ändert, dann, was der Nutzer beheben kann.
    /// </summary>
    private Profile Evaluate(
        Profile stored,
        IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> harnesses,
        IReadOnlyList<ModelSource> sources)
    {
        // N46: geprüft wird beim Anlegen und Ändern – ein Profil kann aber älter sein als eine Regel, oder die
        // Ablage wurde von Hand geändert. Was heute nicht mehr anzulegen wäre, startet auch nicht.
        if (ProfileRules.ArgumentProblem(stored.Arguments) is { } broken)
        {
            return stored with { Startable = false, Reason = BrokenArguments(broken) };
        }

        // N47: dasselbe für die Umgebung (Regel 23). Die Meldung nennt den Namen der Variable, nie ihren Wert.
        if (ProfileRules.EnvironmentProblem(stored.Environment) is { } unfit)
        {
            return stored with { Startable = false, Reason = BrokenEnvironment(unfit) };
        }

        var (adapter, info) = harnesses.FirstOrDefault(h => h.Adapter.Id == stored.HarnessId);
        if (adapter is null)
        {
            return stored with
            {
                Startable = false,
                Reason = $"Die CLI {stored.HarnessId} kennt der Hub nicht: es gibt für sie weder einen Adapter noch eine Beschreibung.",
            };
        }

        var shell = adapter.Id == AdapterCatalog.GenericId;
        var ownLogin = AdapterCatalog.OwnLogin(adapter);
        var missing = info.Installed ? null : AdapterCatalog.Missing(adapter, info);
        if (info.Disabled)
        {
            // Abgeschaltet geht allem anderen vor: was sonst noch fehlt, zeigt sich nach dem Anschalten.
            return stored with { Startable = false, Reason = missing };
        }

        if (stored.SourceId is null)
        {
            var reason = stored.Model is not null && adapter.ModelArguments(stored.Model) is null
                ? $"{adapter.Name} hat keinen Schalter für ein Modell."
                : missing;
            return stored with
            {
                Billing = ProfileRules.BillingOf(shell, hasSource: false, remoteModel: false, ownLogin),
                Startable = reason is null,
                Reason = reason,
            };
        }

        var source = sources.FirstOrDefault(s => s.Id == stored.SourceId);
        if (source is null)
        {
            return stored with { Startable = false, Reason = $"Die Quelle {stored.SourceId} gibt es nicht mehr." };
        }

        // Ob das Modell im Netz rechnet, sagt nur die Quelle. Führt sie es gerade nicht, gilt, was zuletzt gesehen wurde.
        // Über eine Quelle im Netz läuft ein Profil immer „remote" (Vertrag 0008, Regel 22).
        var network = source.Scope == SourceScopes.Network;
        var model = source.Models.FirstOrDefault(m => m.Name == stored.Model);
        var remote = network || (model?.Remote ?? stored.Billing == Billing.Remote);
        var billing = ProfileRules.BillingOf(shell, hasSource: true, remote, ownLogin);
        var bound = Info(source);

        // Wo der Hub keine Liste hat, gilt der getippte Name (Vertrag 0008, Regel 21): im Netz immer, auf
        // diesem Rechner bei einer compatible-Quelle, die keine Liste herausgibt.
        var listed = !network && !(source.Kind == SourceRules.CompatibleKind && source.Models.Count == 0);
        string? why;
        if (adapter.SourceApi is null)
        {
            why = network
                ? $"{adapter.Name} lässt sich an keine Quelle binden."
                : $"{adapter.Name} lässt sich an keine lokale Quelle binden.";
        }
        else if (stored.Model is null || adapter.Bind(bound, stored.Model) is null)
        {
            why = adapter.BindProblem(bound)
                ?? $"{adapter.Name} braucht {ApiName(adapter.SourceApi)}; das spricht die Quelle {source.Name} nicht.";
        }
        else if (missing is not null)
        {
            why = missing;
        }
        else if (source.Key == SourceKeyOrigin.Store && source.KeyProblem is { } problem)
        {
            // Vertrag 0009, Regel 10: zu oder nicht lesbar – beides sagt die Quelle; hier steht ihr Name dabei.
            why = problem == SecretRules.LockedProblem ? KeyLocked(source.Name) : KeyUnreadable(source.Name);
        }
        else if (source.Key != SourceKeyOrigin.Store && source.KeyVariable is { } key && string.IsNullOrEmpty(_variable(key)))
        {
            why = KeyMissing(key, source.Name);
        }
        else if (network)
        {
            // Regel 20: der Hub fragt eine Quelle im Netz nicht; ob sie läuft, zeigt erst die Sitzung.
            why = null;
        }
        else if (source.State != SourceState.Running)
        {
            why = source.State switch
            {
                SourceState.Starting => $"Die Quelle {source.Name} startet noch.",
                SourceState.Unknown => $"Die Quelle {source.Name} ist noch nicht gefragt.",
                _ => $"Die Quelle {source.Name} läuft nicht.",
            };
        }
        else if (model is null && listed)
        {
            why = $"Die Quelle {source.Name} führt das Modell {stored.Model} nicht.";
        }
        else
        {
            why = null;
        }

        return stored with { Billing = billing, Startable = why is null, Reason = why };
    }

    /// <summary>
    /// Legt ab, was sich an der Abrechnung geändert hat, und meldet das Profil, wenn die Clients etwas
    /// anderes von ihm wissen (oder immer, nach Anlegen und Ändern).
    /// </summary>
    private Profile Publish(
        Profile stored,
        IReadOnlyList<(IHarnessAdapter Adapter, HarnessInfo Info)> harnesses,
        IReadOnlyList<ModelSource> sources,
        bool always)
    {
        var profile = Evaluate(stored, harnesses, sources);
        if (always || profile.Billing != stored.Billing)
        {
            lock (_lock)
            {
                if (!_own.ContainsKey(profile.Id))
                {
                    // Inzwischen gelöscht: nichts ablegen, nichts melden.
                    return profile;
                }

                _own[profile.Id] = profile with { Startable = false, Reason = null };
            }

            _store.Save(profile);
        }

        // Ab hier verlässt das Profil den Dienst.
        var shown = Shown(profile);
        if (Remember(shown) || always)
        {
            OnProfileChanged?.Invoke(shown);
        }

        return shown;
    }

    /// <summary>Merkt sich, was die Clients nun von dem Profil wissen; true, wenn es etwas Neues ist.</summary>
    private bool Remember(Profile profile)
    {
        var now = (profile.Startable, profile.Reason, profile.Billing);
        lock (_lock)
        {
            if (_told.TryGetValue(profile.Id, out var before) && before == now)
            {
                return false;
            }

            _told[profile.Id] = now;
            return true;
        }
    }
}
