using TirNaNog.Adapters;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Der zusammengesetzte Dienst: Ablage, Sitzungsverwaltung und Steuerkanal.</summary>
public sealed class Hub : IAsyncDisposable
{
    private readonly SqliteSessionStore _store;
    private readonly SqliteProjectStore _projectStore;
    private HttpFeedTransport? _feeds;

    private Hub(
        SqliteSessionStore store, SqliteProjectStore projectStore, SessionManager sessions, ProjectManager projects, HubServer server)
    {
        _store = store;
        _projectStore = projectStore;
        Sessions = sessions;
        Projects = projects;
        Server = server;
    }

    public SessionManager Sessions { get; }

    public ProjectManager Projects { get; }

    public HubServer Server { get; }

    /// <summary>
    /// Baut den Dienst und belegt die Pipe. Läuft dort schon einer, ist das eine
    /// <see cref="HubAlreadyRunningException"/>, und nichts wurde angefasst.
    /// </summary>
    public static Hub Open(
        HubOptions options,
        IPtyFactory ptyFactory,
        IReadOnlyList<IHarnessAdapter> adapters,
        TimeProvider time,
        string version,
        IFeedTransport? feedTransport = null)
    {
        // Erst die Pipe: sie ist die Sperre gegen einen zweiten Dienst. Wer sie nicht bekommt, darf die
        // Ablage nicht öffnen, sonst gälten dort die Sitzungen des laufenden Dienstes als verwaist.
        var listener = HubServer.Claim(options.PipeName);
        SqliteSessionStore? store = null;
        SqliteProjectStore? projectStore = null;
        try
        {
            var log = new HubLog(options.DataDir);
            store = new SqliteSessionStore(options.DataDir);
            projectStore = new SqliteProjectStore(options.DataDir);
            var sessions = new SessionManager(options, ptyFactory, adapters, store, time, log, feedTransport);
            var projects = new ProjectManager(projectStore, new Git(), time, log, () => sessions.List(includeEnded: false));
            sessions.Projects = projects;
            return new Hub(
                store, projectStore, sessions, projects, new HubServer(options, sessions, projects, log, version, time, listener));
        }
        catch
        {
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
    public static Hub OpenDefault(HubOptions options, string version)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Der Dienst braucht ConPTY und läuft nur unter Windows.");
        }

        var feeds = new HttpFeedTransport();
        try
        {
            var hub = Open(
                options, new ConPtyFactory(), AdapterCatalog.Create(new SystemHost()), TimeProvider.System, version, feeds);
            hub._feeds = feeds;
            return hub;
        }
        catch
        {
            feeds.Dispose();
            throw;
        }
    }

    public Task RunAsync(CancellationToken cancellationToken) => Server.RunAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync().ConfigureAwait(false);
        await Sessions.DisposeAsync().ConfigureAwait(false);
        _projectStore.Dispose();
        _store.Dispose();
        _feeds?.Dispose();
    }
}
