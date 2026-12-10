using System.Reflection;
using NetArchTest.Rules;
using TirNaNog.Adapters;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Pty;

namespace TirNaNog.Tests;

/// <summary>
/// Modulgrenzen als Test: was hier steht, kann kein Review uebersehen. Die Regeln sind die Module und die
/// harten Grenzen aus Vertrag 0001; die Oberfläche kommt dazu, sobald es sie gibt.
/// </summary>
public sealed class ArchitectureTests
{
    private const string Core = "TirNaNog.Core";
    private const string Protocol = "TirNaNog.Protocol";
    private const string Pty = "TirNaNog.Pty";
    private const string Adapters = "TirNaNog.Adapters";
    private const string Dienst = "TirNaNog.Dienst";

    private static readonly Assembly CoreAssembly = typeof(SessionState).Assembly;
    private static readonly Assembly ProtocolAssembly = typeof(HubClient).Assembly;
    private static readonly Assembly PtyAssembly = typeof(IPty).Assembly;
    private static readonly Assembly AdaptersAssembly = typeof(IHarnessAdapter).Assembly;
    private static readonly Assembly DienstAssembly = typeof(Hub).Assembly;
    private static readonly Assembly CliAssembly = typeof(Cli).Assembly;

    /// <summary>Womit man Dateien des Nutzers anlegt, ändert oder löscht.</summary>
    private static readonly string[] FileAccess =
    [
        "System.IO.File", "System.IO.Directory", "System.IO.FileStream", "System.IO.StreamWriter",
        "System.IO.FileInfo", "System.IO.DirectoryInfo",
    ];

    private static void Holds(ConditionList rule) => Holds(rule.GetResult());

    private static void Holds(NetArchTest.Rules.TestResult result) =>
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));

    private static string[] ReferencedModules(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("TirNaNog", StringComparison.Ordinal)).Order()];

    [Fact]
    public void Commands_do_not_touch_the_console()
    {
        Holds(Types.InAssembly(CliAssembly)
            .That().ResideInNamespace("TirNaNog.Commands")
            .ShouldNot().HaveDependencyOn("System.Console"));
    }

    [Fact]
    public void The_modules_reference_each_other_as_the_contract_says()
    {
        ReferencedModules(CoreAssembly).ShouldBeEmpty();
        ReferencedModules(PtyAssembly).ShouldBeEmpty();
        ReferencedModules(ProtocolAssembly).ShouldBe([Core]);
        ReferencedModules(AdaptersAssembly).ShouldBe([Core]);
        ReferencedModules(DienstAssembly).ShouldBe([Adapters, Core, Protocol, Pty]);
    }

    [Fact]
    public void The_command_line_knows_the_service_and_the_protocol_but_no_adapter_and_no_terminal()
    {
        Holds(Types.InAssembly(CliAssembly).ShouldNot().HaveDependencyOnAny(Pty, Adapters));
    }

    [Fact]
    public void The_core_does_no_input_or_output()
    {
        Holds(Types.InAssembly(CoreAssembly)
            .ShouldNot().HaveDependencyOnAny([.. FileAccess, "System.IO.Pipes", "System.Net", "System.Diagnostics.Process"]));
    }

    [Fact]
    public void What_a_client_links_against_knows_no_adapter_and_no_terminal()
    {
        // Grenze 1: die Oberfläche bekommt nur das Protokoll und den Kern zu sehen.
        Holds(Types.InAssemblies([ProtocolAssembly, CoreAssembly]).ShouldNot().HaveDependencyOnAny(Pty, Adapters, Dienst));
    }

    [Fact]
    public void Adapters_write_no_files_and_start_no_processes()
    {
        // Grenze 2: was auf die Platte soll, gibt ein Adapter zurück; der Dienst legt es ab. Den Rechner
        // befragt ein Adapter nur über IHost.
        Holds(Types.InAssembly(AdaptersAssembly)
            .ShouldNot().HaveDependencyOnAny([.. FileAccess, "System.Diagnostics.Process"]));
    }

    [Fact]
    public void Only_the_terminal_module_starts_sessions()
    {
        // Grenze 4: außerhalb von TirNaNog.Pty startet niemand einen Prozess, bis auf die benannten
        // Ausnahmen: Auskunftsbefehle der Adapter (SystemHost), der Start des Dienstes selbst (HubLauncher),
        // git für Auskunft und Worktrees (Git, Vertrag 0004) und die Prozesse der Modell-Quellen
        // (SourceProcesses, Vertrag 0004, Regeln 14 bis 16: erkennen, beenden, den Halter eines Ports nennen;
        // gestartet wird auch eine Quelle in TirNaNog.Pty).
        Holds(Types.InAssemblies([CoreAssembly, AdaptersAssembly, CliAssembly])
            .ShouldNot().HaveDependencyOn("System.Diagnostics.Process"));
        Holds(Types.InAssembly(DienstAssembly)
            .That().DoNotHaveName(nameof(SystemHost), nameof(Git), nameof(SourceProcesses))
            .ShouldNot().HaveDependencyOn("System.Diagnostics.Process"));
        Holds(Types.InAssembly(ProtocolAssembly)
            .That().DoNotHaveName(nameof(HubLauncher))
            .ShouldNot().HaveDependencyOn("System.Diagnostics.Process"));

        // Gegenprobe: die Prüfung sieht die Ausnahmen wirklich, sie ist also nicht blind.
        Holds(Types.InAssembly(DienstAssembly)
            .That().HaveName(nameof(SystemHost), nameof(Git), nameof(SourceProcesses))
            .Should().HaveDependencyOn("System.Diagnostics.Process"));
        Holds(Types.InAssembly(ProtocolAssembly)
            .That().HaveName(nameof(HubLauncher))
            .Should().HaveDependencyOn("System.Diagnostics.Process"));
    }

    [Fact]
    public void Only_two_named_classes_talk_http_and_nothing_else_opens_a_network_connection()
    {
        // Abo-Schutz: der Hub ruft kein Modell auf. Die zwei benannten Ausnahmen vom Netz: HttpFeedTransport
        // liest den Ereignisstrom einer CLI auf diesem Rechner (Vertrag 0003, B1 und E2 a), HttpSourceProbe
        // fragt eine Modell-Quelle lesend nach ihrem Stand (Vertrag 0004, Regeln 12 und 13). Beide weisen
        // jede Adresse außerhalb dieses Rechners ab; was die zweite fragen darf, prüfen die SourceProbeTests.
        string[] network = ["System.Net.Http", "System.Net.Sockets", "System.Net.WebSockets", "System.Net.WebClient"];
        Holds(Types.InAssemblies([CoreAssembly, AdaptersAssembly, ProtocolAssembly, PtyAssembly, CliAssembly])
            .ShouldNot().HaveDependencyOnAny(network));
        Holds(Types.InAssembly(DienstAssembly)
            .That().DoNotHaveName(nameof(HttpFeedTransport), nameof(HttpSourceProbe))
            .ShouldNot().HaveDependencyOnAny(network));

        // Gegenprobe: die Prüfung sieht die Ausnahme wirklich.
        Holds(Types.InAssembly(DienstAssembly)
            .That().HaveName(nameof(HttpFeedTransport), nameof(HttpSourceProbe))
            .Should().HaveDependencyOn("System.Net.Http"));
    }

    [Fact]
    public void The_source_probe_can_only_read()
    {
        // Vertrag 0004, Regel 13: die Klasse hat genau einen Weg nach draußen, und der heißt GET. Eine
        // Methode, die etwas schickte (POST für einen Modell-Aufruf), müsste hier erst dazukommen.
        typeof(ISourceProbe).GetMethods().Select(m => m.Name).ShouldBe(["GetAsync"]);
        typeof(HttpSourceProbe).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Select(m => m.Name).Order()
            .ShouldBe(["Dispose", "GetAsync"]);
    }

    [Fact]
    public void The_service_asks_the_machine_only_for_information()
    {
        // Abo-Schutz (ADR 0001): was SystemHost ausführt, kommt von den Adaptern, und die fragen nur nach der
        // Fassung. Die zweite Sicherung steht im Dienst: kein Start mit einem Headless-Schalter.
        var host = new Support.FakeHost();
        foreach (var program in (string[])["claude", "codex", "opencode", "agy", "powershell"])
        {
            host.Install(program, "1.0.0");
        }

        foreach (var adapter in AdapterCatalog.Create(host))
        {
            adapter.Detect();
        }

        host.Queries.Select(q => q.Arguments).Distinct().ShouldBe(["--version"]);
    }

    [Fact]
    public void The_only_command_asked_for_a_quota_is_the_one_the_contract_names()
    {
        // Vertrag 0005, Regel 1: fest benannte Auskunftsbefehle ohne Modell. Ein zweiter müsste erst in den
        // Vertrag und dann hierher.
        AdapterCatalog.Create(new Support.FakeHost())
            .Where(a => a.Usage is CommandUsage)
            .Select(a => $"{a.Id} {string.Join(' ', ((CommandUsage)a.Usage!).Arguments)}")
            .ShouldBe(["agy usage --json"]);
    }

    [Fact]
    public void Git_runs_only_the_calls_the_contract_names()
    {
        // Vertrag 0004, Regeln 3 und 7 bis 9: der Dienst liest den Stand und legt Worktrees an oder entfernt
        // sie. Er committet, pusht, merged und löscht nichts; ein anderer Aufruf scheitert, bevor git startet.
        var git = new Git("git-das-es-nicht-gibt");
        var folder = OperatingSystem.IsWindows() ? @"X:\Code\Hub.worktrees\a" : "/code/hub.worktrees/a";

        Should.Throw<InvalidOperationException>(() => git.AddWorktree(folder, folder, "main", null))
            .Message.ShouldContain("Nicht erlaubter Aufruf von git");
        Should.Throw<InvalidOperationException>(() => git.AddWorktree(folder, folder, "tnn/a", "--force"));
        Should.Throw<InvalidOperationException>(() => git.AddWorktree(folder, "relativ", "tnn/a", null));
        Should.Throw<InvalidOperationException>(() => git.RemoveWorktree(folder, "--force", force: true));

        // Was die Klasse von sich aus aufruft, steht vollständig in GitCommands; mehr öffentliche Wege gibt es nicht.
        typeof(Git).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Select(m => m.Name).Order()
            .ShouldBe(["AddWorktree", "Changes", "Info", "IsWorkTree", "RemoveWorktree", "Worktrees"]);
    }
}
