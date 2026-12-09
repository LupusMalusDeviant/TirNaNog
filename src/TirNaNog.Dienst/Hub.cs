using TirNaNog.Adapters;
using TirNaNog.Pty;

namespace TirNaNog.Dienst;

/// <summary>Der zusammengesetzte Dienst: Ablage, Sitzungsverwaltung und Steuerkanal.</summary>
public sealed class Hub : IAsyncDisposable
{
    private readonly SqliteSessionStore _store;
    private HttpFeedTransport? _feeds;

    private Hub(SqliteSessionStore store, SessionManager sessions, HubServer server)
    {
        _store = store;
        Sessions = sessions;
        Server = server;
    }

    public SessionManager Sessions { get; }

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
        try
        {
            var log = new HubLog(options.DataDir);
            store = new SqliteSessionStore(options.DataDir);
            var sessions = new SessionManager(options, ptyFactory, adapters, store, time, log, feedTransport);
            return new Hub(store, sessions, new HubServer(options, sessions, log, version, time, listener));
        }
        catch
        {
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
        _store.Dispose();
        _feeds?.Dispose();
    }
}
