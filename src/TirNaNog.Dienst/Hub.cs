using TirNaNog.Adapters;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Der zusammengesetzte Dienst: Ablage, Sitzungsverwaltung und Steuerkanal.</summary>
public sealed class Hub : IAsyncDisposable
{
    private readonly SqliteSessionStore _store;
    private readonly SqliteProjectStore _projectStore;
    private readonly SqliteSourceStore _sourceStore;
    private readonly SqliteProfileStore _profileStore;
    private readonly SqliteUsageStore _usageStore;
    private readonly SqliteSyncStore _syncStore;
    private readonly SqliteHarnessStore _harnessStore;
    private HttpFeedTransport? _feeds;
    private HttpSourceProbe? _probe;

    private Hub(
        SqliteSessionStore store,
        SqliteProjectStore projectStore,
        SqliteSourceStore sourceStore,
        SqliteProfileStore profileStore,
        SqliteUsageStore usageStore,
        SqliteSyncStore syncStore,
        SqliteHarnessStore harnessStore,
        HarnessDirectory harnesses,
        HarnessMaintenance maintenance,
        SessionManager sessions,
        ProjectManager projects,
        SourceManager sources,
        SecretManager secrets,
        ProfileManager profiles,
        UsageManager usage,
        SkillSync skills,
        McpSync mcp,
        HubServer server)
    {
        Maintenance = maintenance;
        Secrets = secrets;
        _store = store;
        _projectStore = projectStore;
        _sourceStore = sourceStore;
        _profileStore = profileStore;
        _usageStore = usageStore;
        _syncStore = syncStore;
        _harnessStore = harnessStore;
        Harnesses = harnesses;
        Sessions = sessions;
        Projects = projects;
        Sources = sources;
        Profiles = profiles;
        Usage = usage;
        Skills = skills;
        Mcp = mcp;
        Server = server;
    }

    /// <summary>Das Verzeichnis der CLIs: eingebaute und beschriebene (Vertrag 0008).</summary>
    public HarnessDirectory Harnesses { get; }

    /// <summary>Installieren, Aktualisieren und Entfernen der CLIs, je nach Plan und Freigabe (Vertrag 0008, Teil B).</summary>
    public HarnessMaintenance Maintenance { get; }

    public SessionManager Sessions { get; }

    public ProjectManager Projects { get; }

    public SourceManager Sources { get; }

    /// <summary>Der Schlüsselspeicher für die Schlüssel der Quellen (Vertrag 0009).</summary>
    public SecretManager Secrets { get; }

    public ProfileManager Profiles { get; }

    public UsageManager Usage { get; }

    public SkillSync Skills { get; }

    public McpSync Mcp { get; }

    public HubServer Server { get; }

    /// <summary>
    /// Baut den Dienst und belegt die Pipe. Läuft dort schon einer, ist das eine
    /// <see cref="HubAlreadyRunningException"/>, und nichts wurde angefasst.
    /// </summary>
    /// <param name="adapters">Die Adapter im Code; die beschriebenen CLIs kommen aus Katalog und Ablage dazu.</param>
    /// <param name="sourceServices">
    /// Womit Quellen gefragt und gestartet werden; ohne das bleibt jede Quelle stumm, und keine beschriebene CLI
    /// gilt als installiert.
    /// </param>
    /// <param name="git">Der Zugriff auf git für Projekte und Worktrees; ohne Angabe das git des Rechners.</param>
    public static Hub Open(
        HubOptions options,
        IPtyFactory ptyFactory,
        IReadOnlyList<IHarnessAdapter> adapters,
        TimeProvider time,
        string version,
        IFeedTransport? feedTransport = null,
        SourceServices? sourceServices = null,
        Git? git = null)
    {
        // Erst die Pipe: sie ist die Sperre gegen einen zweiten Dienst. Wer sie nicht bekommt, darf die
        // Ablage nicht öffnen, sonst gälten dort die Sitzungen des laufenden Dienstes als verwaist.
        var listener = HubServer.Claim(options.PipeName);
        SqliteSessionStore? store = null;
        SqliteProjectStore? projectStore = null;
        SqliteSourceStore? sourceStore = null;
        SqliteProfileStore? profileStore = null;
        SqliteUsageStore? usageStore = null;
        SqliteSyncStore? syncStore = null;
        SqliteHarnessStore? harnessStore = null;
        SourceManager? sources = null;
        SecretManager? secrets = null;
        try
        {
            var log = new HubLog(options.DataDir);
            store = new SqliteSessionStore(options.DataDir);
            projectStore = new SqliteProjectStore(options.DataDir);
            sourceStore = new SqliteSourceStore(options.DataDir);
            harnessStore = new SqliteHarnessStore(options.DataDir);
            var harnesses = new HarnessDirectory(harnessStore, adapters, sourceServices?.Host, options, log);
            var sessions = new SessionManager(options, ptyFactory, harnesses.Adapters, store, time, log, feedTransport);
            sessions.IsEnabled = harnesses.IsEnabled;
            harnesses.AdaptersChanged = sessions.SetAdapters;
            harnesses.Detected = sessions.Harnesses;
            harnesses.Running = () => sessions.List(includeEnded: false);
            var maintenance = new HarnessMaintenance(harnessStore, harnesses, sessions, sourceServices?.Host, time, log);
            var projects = new ProjectManager(projectStore, git ?? new Git(), time, log, () => sessions.List(includeEnded: false));
            sessions.Projects = projects;
            sources = new SourceManager(
                sourceStore,
                sourceServices ?? new SourceServices(new SilentSourceProbe(), new NoSourceProcesses(), Host: null),
                options,
                time,
                log);

            // Vertrag 0009: der Schlüsselspeicher liegt in derselben Ablage und ist nach jedem Start zu.
            secrets = new SecretManager(new SecretStore(options.DataDir, time), sources, log);
            profileStore = new SqliteProfileStore(options.DataDir);
            // Dieselbe Sicht auf die Umgebung wie die Adapter beim Abo-Schutz; ohne sie die des Dienstes.
            Func<string, string?> variable = sourceServices?.Host is { } machine
                ? machine.GetVariable
                : Environment.GetEnvironmentVariable;
            var profiles = new ProfileManager(
                profileStore, sessions.Harnesses, sources.List, () => sessions.List(includeEnded: false), variable);
            sessions.Profiles = profiles;
            sessions.ReadVariable = variable;
            sources.ReadVariable = variable;
            sessions.ReadStoredKey = secrets.ReadForStart;
            sources.UsedByProfile = profiles.UsesSource;
            usageStore = new SqliteUsageStore(options.DataDir);
            var usage = new UsageManager(usageStore, sessions.Harnesses, options, sourceServices?.Host, time, log);
            sessions.Usage = usage;
            syncStore = new SqliteSyncStore(options.DataDir);
            var skills = new SkillSync(syncStore, sessions.Harnesses, options, time, log);
            var mcp = new McpSync(syncStore, sessions.Harnesses, sourceServices?.Host, log);
            return new Hub(
                store,
                projectStore,
                sourceStore,
                profileStore,
                usageStore,
                syncStore,
                harnessStore,
                harnesses,
                maintenance,
                sessions,
                projects,
                sources,
                secrets,
                profiles,
                usage,
                skills,
                mcp,
                new HubServer(
                    options, sessions, projects, sources, secrets, profiles, usage, skills, mcp, harnesses, maintenance, log, version, time, listener));
        }
        catch
        {
            secrets?.Dispose();
            sources?.Dispose();
            harnessStore?.Dispose();
            syncStore?.Dispose();
            usageStore?.Dispose();
            profileStore?.Dispose();
            sourceStore?.Dispose();
            projectStore?.Dispose();
            store?.Dispose();
            listener.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Der Dienst, wie er auf dem Rechner des Nutzers läuft: echte Pseudo-Terminals, die Adapter der ersten
    /// Fassung. Außerhalb von Windows gibt es kein ConPTY: <see cref="PlatformNotSupportedException"/>.
    /// </summary>
    public static Hub OpenDefault(HubOptions options, string version) =>
        OpenDefault(options, version, new SystemHost());

    /// <summary>
    /// Derselbe Dienst mit einer eigenen Sicht auf den Rechner: welche Programme es gibt, was ein
    /// Auskunftsbefehl antwortet und welche Variablen gesetzt sind, sagt <paramref name="host"/>. So läuft
    /// ein Test durch den ganzen Aufbau, ohne die CLIs und die Umgebung des Rechners zu sehen, auf dem er
    /// läuft.
    /// </summary>
    public static Hub OpenDefault(HubOptions options, string version, IHost host)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Der Dienst braucht ConPTY und läuft nur unter Windows.");
        }

        var feeds = new HttpFeedTransport();
        var probe = new HttpSourceProbe();
        try
        {
            var hub = Open(
                options,
                new ConPtyFactory(),
                AdapterCatalog.Create(host),
                TimeProvider.System,
                version,
                feeds,
                new SourceServices(probe, new SourceProcesses(), host));
            hub._feeds = feeds;
            hub._probe = probe;
            return hub;
        }
        catch
        {
            probe.Dispose();
            feeds.Dispose();
            throw;
        }
    }

    public Task RunAsync(CancellationToken cancellationToken) => Server.RunAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync().ConfigureAwait(false);
        await Sessions.DisposeAsync().ConfigureAwait(false);
        Secrets.Dispose();
        Sources.Dispose();
        _harnessStore.Dispose();
        _syncStore.Dispose();
        _usageStore.Dispose();
        _profileStore.Dispose();
        _sourceStore.Dispose();
        _projectStore.Dispose();
        _store.Dispose();
        _feeds?.Dispose();
        _probe?.Dispose();
    }
}
