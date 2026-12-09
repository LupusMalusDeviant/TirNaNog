using System.Text.RegularExpressions;
using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Gemeinsamer Boden aller Adapter: CLI finden, interaktiv starten, Abo-Schutz anwenden. Für die Shell
/// (generic) ist das der ganze Adapter; die vier CLIs leiten davon ab und bringen ihre Signale mit.
/// </summary>
public partial class CliAdapter : IHarnessAdapter
{
    /// <summary>Ohne Ausgabe seit dieser Zeit gilt eine Sitzung als ruhig (Vertrag 0003, Adapter generic).</summary>
    public static readonly TimeSpan QuietAfter = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(10);

    private readonly string _program;
    private readonly IReadOnlyList<string> _arguments;
    private readonly int? _checkedMajor;

    public CliAdapter(
        string id,
        string name,
        string program,
        IHost host,
        IReadOnlyList<string>? arguments = null,
        int? checkedMajor = null)
    {
        Id = id;
        Name = name;
        Host = host;
        _program = program;
        _arguments = arguments ?? [];
        _checkedMajor = checkedMajor;
    }

    public string Id { get; }

    public string Name { get; }

    public virtual HarnessCapabilities Capabilities { get; } = new(Signals: false, Resume: false, Usage: false);

    public virtual IOutputHeuristic? Heuristic { get; } = new QuietHeuristic();

    protected IHost Host { get; }

    public HarnessInfo Detect()
    {
        var path = Host.Resolve(_program);
        if (path is null)
        {
            return new HarnessInfo(Installed: false, Version: null, Path: null, VersionChecked: false);
        }

        var version = ParseVersion(Host.Query(path, ["--version"], VersionTimeout));
        var matches = _checkedMajor is null
            || (version is not null && version.StartsWith(_checkedMajor + ".", StringComparison.Ordinal));
        return new HarnessInfo(Installed: true, version, path, matches);
    }

    public virtual LaunchSpec BuildLaunch(LaunchRequest request)
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["TIRNANOG_SESSION"] = request.SessionId,
            ["TIRNANOG_TOKEN"] = request.Token,
        };

        var notices = new List<string>();
        foreach (var name in SubscriptionGuard.Scrub(request.Profile.Billing, environment, Host.GetVariable))
        {
            notices.Add($"{name} aus der Umgebung der Sitzung entfernt: das Profil läuft über das Abo.");
        }

        return new LaunchSpec(_program, _arguments, environment, notices, [], null);
    }

    public virtual LaunchSpec? BuildResume(Session ended, LaunchRequest request) => null;

    public virtual StateChange? Interpret(Signal signal) => null;

    public virtual IStreamSignals? CreateStreamSignals() => null;

    public virtual EventFeed? Feed => null;

    /// <summary>Der Hook-Befehl nach Regel 6: ohne Pfad, der Ordner von tirnanog.exe steht im PATH der Sitzung.</summary>
    protected static string HookCommand(string eventName) => $"tirnanog signal --event {eventName}";

    /// <summary>Die erste Zahl mit Punkt in der Ausgabe von --version, etwa "2.1.340".</summary>
    public static string? ParseVersion(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var match = VersionPattern().Match(output);
        return match.Success ? match.Value : null;
    }

    [GeneratedRegex(@"\d+\.\d+(\.\d+)*")]
    private static partial Regex VersionPattern();

    /// <summary>Ausgabe heißt Arbeit, zwei Sekunden Ruhe heißen bereit; mehr lässt sich von außen nicht sagen.</summary>
    private sealed class QuietHeuristic : IOutputHeuristic
    {
        public StateChange? Observe(ReadOnlySpan<byte> output, TimeSpan sinceLastOutput)
        {
            if (!output.IsEmpty)
            {
                return new StateChange(SessionState.Working);
            }

            return sinceLastOutput >= QuietAfter ? new StateChange(SessionState.Idle) : null;
        }
    }
}
