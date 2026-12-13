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
    private readonly IReadOnlyList<string> _versionArguments;

    public CliAdapter(
        string id,
        string name,
        string program,
        IHost host,
        IReadOnlyList<string>? arguments = null,
        int? checkedMajor = null,
        IReadOnlyList<string>? versionArguments = null)
    {
        Id = id;
        Name = name;
        Host = host;
        _program = program;
        _arguments = arguments ?? [];
        _checkedMajor = checkedMajor;
        _versionArguments = versionArguments ?? ["--version"];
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

        var version = ParseVersion(Host.Query(path, _versionArguments, VersionTimeout));
        var matches = _checkedMajor is null
            || (version is not null && version.StartsWith(_checkedMajor + ".", StringComparison.Ordinal));
        return new HarnessInfo(Installed: true, version, path, matches);
    }

    public virtual string? SourceApi => null;

    public virtual SourceBinding? Bind(SourceInfo source, string model) => null;

    public virtual string? BindProblem(SourceInfo source) => null;

    public virtual IReadOnlyList<string>? ModelArguments(string model) => null;

    public virtual UsageSource? Usage => null;

    public virtual SkillReads Skills => SkillReads.None;

    public virtual McpBinding? Mcp => null;

    public virtual string? BeforeSubmit => null;

    /// <summary>
    /// Ohne Angaben: kein Paket, kein eigener Befehl. Wer ableitet, nennt, was an den Hilfetexten seiner CLI
    /// belegt ist (Vertrag 0008, Befund zu Teil B).
    /// </summary>
    public virtual HarnessUpkeep Upkeep => HarnessUpkeep.None(_program);

    /// <summary>Das Programm dieser CLI, wie die Shell es fände.</summary>
    protected string Program => _program;

    /// <summary>
    /// Schlüsselvariablen, die nur diese CLI liest; sie fallen wie die des Abo-Schutzes aus jeder Sitzung
    /// (Vertrag 0008, Regel 5).
    /// </summary>
    protected virtual IReadOnlyList<string> KeyVariables => [];

    public virtual LaunchSpec BuildLaunch(LaunchRequest request)
    {
        var spec = Start(request);
        return spec with { Arguments = [.. spec.Arguments, .. Extra(request)] };
    }

    /// <summary>
    /// Programm, feste Argumente, Umgebung und Dateien eines Starts, noch ohne <see cref="Extra"/>. Die
    /// Umgebung entsteht in fester Reihenfolge (Vertrag 0004, Regel 21 und B2): erst die des Profils, dann
    /// fallen die Schlüsselvariablen weg, dann setzt die Bindung an die Quelle ihre Werte, zuletzt der Hub
    /// seine eigenen. Was später kommt, gewinnt.
    /// </summary>
    protected LaunchSpec Start(LaunchRequest request)
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in request.Profile.Environment)
        {
            environment[name] = value;
        }

        var notices = new List<string>();
        foreach (var name in SubscriptionGuard.Scrub(environment, Host.GetVariable, KeyVariables))
        {
            notices.Add($"{name} aus der Umgebung der Sitzung entfernt: der Hub lässt keine Schlüsselvariable in eine Sitzung.");
        }

        var binding = Binding(request);
        foreach (var (name, value) in binding?.Environment ?? ProfileRules.NoEnvironment)
        {
            environment[name] = value;
        }

        environment["TIRNANOG_SESSION"] = request.SessionId;
        environment["TIRNANOG_TOKEN"] = request.Token;
        return new LaunchSpec(_program, _arguments, environment, notices, binding?.Files ?? [], null)
        {
            Secrets = binding?.Secrets ?? SourceBinding.NoSecrets,
            ReadsKeyVariable = binding?.ReadsKeyVariable ?? false,
        };
    }

    /// <summary>
    /// Was Profil und Quelle an Argumenten beitragen: erst die des Profils, dann die der Bindung oder, ohne
    /// Quelle, der Schalter für das Modell. Jeder Start und jedes Fortsetzen muss sie enthalten.
    /// </summary>
    protected IReadOnlyList<string> Extra(LaunchRequest request)
    {
        if (Binding(request) is { } binding)
        {
            return [.. request.Profile.Arguments, .. binding.Arguments];
        }

        if (request.Model is not { } model)
        {
            return request.Profile.Arguments;
        }

        var arguments = ModelArguments(model)
            ?? throw new InvalidOperationException($"{Name} hat keinen Schalter für ein Modell.");
        return [.. request.Profile.Arguments, .. arguments];
    }

    /// <summary>
    /// Die Bindung an die Quelle der Anfrage; null ohne Quelle. Kann der Adapter mit der Quelle nicht, ist
    /// das ein Fehler: der Dienst prüft es, bevor er einen Start verlangt, und eine Sitzung, die statt der
    /// Quelle still etwas anderes anspräche, darf nicht entstehen.
    /// </summary>
    private SourceBinding? Binding(LaunchRequest request)
    {
        if (request.Source is not { } source)
        {
            return null;
        }

        if (request.Model is not { Length: > 0 } model)
        {
            throw new InvalidOperationException("Ein Profil mit Quelle nennt ein Modell.");
        }

        return Bind(source, model)
            ?? throw new InvalidOperationException($"{Name} lässt sich an diese Quelle nicht binden.");
    }

    public virtual LaunchSpec? BuildResume(Session ended, LaunchRequest request) => null;

    public virtual StateChange? Interpret(Signal signal) => null;

    public virtual IReadOnlyList<string> SignalFields => [];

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
