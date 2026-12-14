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
    public void No_maintenance_pattern_carries_a_switch_that_skips_a_prompt()
    {
        // Vertrag 0008, Regel 9 und Nachtrag N3: Lizenz, Quellenvereinbarung und „wirklich entfernen?"
        // beantwortet der Nutzer in der Sitzung. Der Hub hängt keinen Schalter an, der das überspringt –
        // auch nicht die, die ein Hilfetext anbietet. Die Namen aus N3 stehen hier noch einmal fest, damit
        // niemand sie aus der Liste der Regeln nimmt und der Test trotzdem grün bleibt.
        string[] named = ["--force", "--accept-package-agreements", "--accept-source-agreements", "--silent"];
        named.ShouldBeSubsetOf(MaintenanceRules.PromptSkippingSwitches);

        var patterns = 0;
        foreach (var way in MaintenanceWays.Packaged)
        {
            foreach (var action in Enum.GetValues<MaintenanceAction>())
            {
                var command = MaintenanceRules.Command(way, action, "paket");

                command[0].ShouldBe(way);
                MaintenanceRules.FindPromptSkipping(command).ShouldBeNull($"{way} {action}");
                command.ShouldNotContain(argument => named.Contains(argument), $"{way} {action}");
                patterns++;
            }
        }

        // Je Weg und Aktion genau ein Muster; ein neuer Weg muss erst in den Vertrag.
        patterns.ShouldBe(6);
        MaintenanceWays.Packaged.ShouldBe(["npm", "winget"]);
    }

    [Fact]
    public void Only_one_class_starts_a_maintenance_command()
    {
        // Vertrag 0008, Module: Verwaltungsbefehle startet genau eine Klasse, und nur mit einer Befehlszeile
        // aus MaintenanceRules. Der Auftrag an den Sitzungsverwalter ist ein eigener Typ; wer ihn kennt, kann
        // einen Verwaltungsbefehl starten – das sind die Verwaltung, die ihn baut, und der Sitzungsverwalter,
        // der ihn ausführt, und sonst niemand.
        const string Order = "TirNaNog.Dienst.MaintenanceStart";
        var knowing = Types.InAssembly(DienstAssembly).That().HaveDependencyOn(Order).GetTypes()
            .Select(type => type.FullName!.Split('+')[0])
            .Where(name => name != Order)
            .Distinct()
            .Order();
        knowing.ShouldBe(["TirNaNog.Dienst.HarnessMaintenance", "TirNaNog.Dienst.SessionManager"]);

        // Von außen ist der Start nicht zu erreichen: er ist nicht öffentlich, und kein öffentlicher Weg in
        // den Sitzungsverwalter nimmt einen Plan oder eine Befehlszeile der Verwaltung.
        const BindingFlags Declared = BindingFlags.Instance | BindingFlags.DeclaredOnly;
        typeof(SessionManager).GetMethod("StartMaintenance", Declared | BindingFlags.NonPublic).ShouldNotBeNull().IsAssembly.ShouldBeTrue();
        typeof(SessionManager).GetMethods(Declared | BindingFlags.Public)
            .ShouldNotContain(method => method.GetParameters().Any(p => p.ParameterType == typeof(MaintenancePlan)));

        // Die Verwaltung hat vier Wege hinein; nur „Run" startet etwas, und es vergleicht vorher mit dem Plan.
        typeof(HarnessMaintenance).GetMethods(Declared | BindingFlags.Public).Select(method => method.Name).Order()
            .ShouldBe(["Check", "Plan", "Run", "SetWay"]);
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
    public void The_skill_sync_has_three_ways_in_and_no_timer()
    {
        // Vertrag 0006, Regeln 6 und 7: gelesen wird nur auf skills.status, geschrieben nur auf skills.apply
        // mit der Prüfsumme des gezeigten Plans. Ein vierter Weg (ein Takt, ein Wächter über dem Ordner,
        // ein Schreiben ohne Prüfsumme) müsste erst in den Vertrag und dann hierher. Dass Apply nur unter das
        // Ziel schreibt, prüft SkillSyncTests am Dateisystem.
        typeof(SkillSync).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name).Order()
            .ShouldBe(["Apply", "Exclude", "Status"]);
        typeof(SkillSync).GetMethod(nameof(SkillSync.Apply))!.GetParameters()[0].Name.ShouldBe("planId");
        Holds(Types.InAssembly(DienstAssembly)
            .That().HaveName(nameof(SkillSync))
            .ShouldNot().HaveDependencyOnAny(
                "System.Threading.Timer", "System.Threading.PeriodicTimer", "System.IO.FileSystemWatcher", "System.Diagnostics.Process"));
    }

    [Fact]
    public void The_mcp_sync_has_five_ways_in_and_no_timer()
    {
        // Vertrag 0006, Regeln 18 bis 20: gelesen wird nur auf mcp.check (und unmittelbar vor und nach einem
        // freigegebenen Befehl), geändert nur auf mcp.apply und mcp.remove für genau eine CLI. Ein Takt oder
        // ein eigener Prozess müsste erst in den Vertrag und dann hierher; die Befehle laufen über IHost.
        typeof(McpSync).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name).Order()
            .ShouldBe(["Apply", "Check", "Get", "Remove", "Set"]);
        // Nachträge N30 und N31: die Freigabe nennt, was gezeigt wurde – die Befehlszeile, den Eintrag.
        typeof(McpSync).GetMethod(nameof(McpSync.Apply))!.GetParameters().Select(p => p.Name)
            .ShouldBe(["harnessId", "replace", "shown"]);
        typeof(McpSync).GetMethod(nameof(McpSync.Remove))!.GetParameters().Select(p => p.Name)
            .ShouldBe(["harnessId", "shownName", "shownUrl"]);
        Holds(Types.InAssembly(DienstAssembly)
            .That().HaveName(nameof(McpSync))
            .ShouldNot().HaveDependencyOnAny(
                "System.Threading.Timer", "System.Threading.PeriodicTimer", "System.IO.FileSystemWatcher", "System.Diagnostics.Process",
                "System.IO.File", "System.IO.Directory"));
    }

    [Fact]
    public void The_only_commands_that_change_a_cli_are_its_own_mcp_add_and_mcp_remove()
    {
        // Vertrag 0006, Regeln 19 und 20: jede Bindung – auch eine, die später dazukommt – nennt zum Ändern nur
        // „mcp add" und „mcp remove" und zum Lesen nur „mcp get" und „mcp list". Die Konfigurationsdatei einer
        // CLI fasst der Hub nie an; dass die Adapter keine Dateien schreiben, steht weiter oben.
        var bindings = AdaptersAssembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(McpBinding)) && !type.IsAbstract)
            .Select(type => (McpBinding)Activator.CreateInstance(type)!)
            .ToList();
        bindings.Select(binding => binding.Program).Order().ShouldBe(["agy", "claude", "codex", "opencode"]);

        foreach (var binding in bindings)
        {
            foreach (var target in new[] { new McpTarget("mcpmcp", "https://gateway.example/mcp"), new McpTarget("mcpmcp", "https://gateway.example/mcp", "GATEWAY_VAR") })
            {
                binding.Add(target).Arguments.Take(2).ShouldBe(["mcp", "add"], binding.Program);
            }

            (binding.Remove("mcpmcp") ?? ["mcp", "remove"]).Take(2).ShouldBe(["mcp", "remove"], binding.Program);
            foreach (var read in binding.ReadCommands("mcpmcp"))
            {
                read[0].ShouldBe("mcp", binding.Program);
                read[1].ShouldBeOneOf("get", "list");
            }
        }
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

        // Was die Klasse von sich aus aufruft, steht vollständig in GitCommands; mehr öffentliche Wege gibt es
        // nicht. Die beiden Zahlen, die sie zeigt (wie viel noch gelesen wird), rufen nichts auf.
        typeof(Git).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Select(p => p.Name).Order()
            .ShouldBe(["LeftoverReads", "OpenReads"]);
        typeof(Git).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name).Order()
            .ShouldBe(["AddWorktree", "Changes", "Info", "IsWorkTree", "RemoveWorktree", "Worktrees"]);
    }
}
