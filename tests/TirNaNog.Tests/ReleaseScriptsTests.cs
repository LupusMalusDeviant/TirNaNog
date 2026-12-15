using System.Text.RegularExpressions;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Befund 6 des ersten Reviews (Plan 0006, Schritt 9): der Release-Workflow suchte ein Programm, das es nicht
/// gibt, rief einen Parameter auf, den es nicht gibt, und lud eine einzelne Datei hoch. Der Workflow läuft nur
/// auf einem Tag; diese Tests halten deshalb am Quelltext fest, dass Workflow, Skripte und Projekt dasselbe
/// meinen. Gebaut, signiert und hochgeladen wird hier nichts.
/// Seit Plan 0006, Punkt 49 bauen, signieren und liefern die Pipelines nichts mehr: das Zertifikat verlässt
/// den Rechner des Nutzers nicht, das Windows-Archiv entsteht dort von Hand, und Linux-Archive gibt es nicht,
/// solange der Dienst dort nicht läuft. Was die Pipelines früher aufriefen, steht jetzt als Befehl in den
/// Runbooks; dieselben Prüfungen gelten dort.
/// </summary>
public sealed class ReleaseScriptsTests
{
    private const string GitHub = ".github/workflows/release.yml";
    private const string GitLab = "ci/release.gitlab-ci.yml";
    private const string Signing = "docs/runbooks/signing.md";
    private const string Building = "docs/runbooks/bauen-und-starten.md";

    private static readonly string Root = RepoRoot();

    public static TheoryData<string> Pipelines => [GitHub, GitLab];

    public static TheoryData<string> Named =>
        [GitHub, GitLab, "scripts/publish.sh", "scripts/publish.ps1", "scripts/sign.ps1", Signing, Building];

    public static TheoryData<string, string> Calls => new()
    {
        { Signing, "publish.ps1" },
        { Signing, "sign.ps1" },
        { Building, "publish.ps1" },
    };

    private static string Text(string file) => File.ReadAllText(Path.Combine(Root, file.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Die Zeilen einer Pipeline ohne Kommentare.</summary>
    private static List<string> Steps(string pipeline) =>
        [.. Text(pipeline).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))];

    /// <summary>Die Befehle eines Runbooks, die das Skript aufrufen: Zeilen, die mit ihm beginnen.</summary>
    private static List<string> CallsOf(string runbook, string script) =>
        [.. Text(runbook).Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith(@"scripts\" + script, StringComparison.Ordinal))];

    /// <summary>Der Name des Programms, wie ihn das Projekt der Befehlszeile festlegt.</summary>
    private static string Program()
    {
        var name = Regex.Match(Text("src/TirNaNog/TirNaNog.csproj"), "<AssemblyName>([^<]+)</AssemblyName>");
        name.Success.ShouldBeTrue();
        return name.Groups[1].Value;
    }

    [Fact]
    public void The_scripts_look_for_the_program_the_project_builds()
    {
        var program = Program();

        Text("scripts/publish.sh").ShouldContain($"BIN=\"$OUT/{program}\"");
        Text("scripts/publish.ps1").ShouldContain($"'{program}.exe'");
    }

    /// <summary>
    /// Plan 0006, Punkt 49: keine Pipeline baut, signiert oder liefert, und keine verlangt ein Secret für das
    /// Zertifikat. Das Token des Laufs selbst (für den Entwurf) ist kein solches Secret.
    /// </summary>
    [Theory]
    [MemberData(nameof(Pipelines))]
    public void No_pipeline_builds_signs_or_ships(string pipeline)
    {
        var steps = Steps(pipeline);

        string[] gone = ["publish.ps1", "publish.sh", "sign.ps1", "signtool", "SIGN_PFX", "secrets.", "gh release upload", "artifacts"];
        foreach (var word in gone)
        {
            steps.ShouldAllBe(l => !l.Contains(word, StringComparison.Ordinal), word);
        }
    }

    [Theory]
    [MemberData(nameof(Pipelines))]
    public void A_pipeline_still_checks_the_version_against_the_tag(string pipeline)
    {
        Steps(pipeline).ShouldContain(l => l.Contains("-getProperty:VersionPrefix", StringComparison.Ordinal));
    }

    [Fact]
    public void The_workflow_for_GitHub_leaves_a_draft_and_publishes_nothing()
    {
        var create = Steps(GitHub).Where(l => l.Contains("gh release create", StringComparison.Ordinal)).ShouldHaveSingleItem();

        create.ShouldContain("--draft");
        create.ShouldContain("--verify-tag");
    }

    /// <summary>Das Zertifikat kommt nur aus dem Speicher des Nutzers: aus keiner Variablen, aus keiner Datei.</summary>
    [Fact]
    public void The_signing_script_takes_the_certificate_from_the_store_only()
    {
        var script = Text("scripts/sign.ps1");

        string[] gone = ["SIGN_PFX", "FromBase64String", "X509Certificate2", "$store.Add"];
        foreach (var word in gone)
        {
            script.ShouldNotContain(word);
        }

        script.ShouldContain("$store.Open('ReadOnly')");
    }

    /// <summary>Der Weg von Hand steht im Runbook: bauen und packen, dann dasselbe Archiv an den Entwurf hängen.</summary>
    [Fact]
    public void The_runbook_names_the_way_by_hand()
    {
        var packing = CallsOf(Signing, "publish.ps1").Where(l => l.Contains("-Archive ", StringComparison.Ordinal)).ShouldHaveSingleItem();
        var archive = Regex.Match(packing, @"-Archive (\S+\.zip)$");
        archive.Success.ShouldBeTrue(packing);

        packing.ShouldContain("-Out ");
        packing.ShouldNotContain("-PackOnly");
        Text(Signing).Split('\n').Select(l => l.Trim())
            .ShouldContain(l => l.StartsWith("gh release upload ", StringComparison.Ordinal) && l.EndsWith(" " + archive.Groups[1].Value, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Named))]
    public void Nothing_names_the_program_the_way_the_template_did(string file)
    {
        Text(file).ShouldNotContain("tir-na-nog");
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public void Every_parameter_a_runbook_passes_exists_in_the_script(string runbook, string script)
    {
        var declared = Regex.Matches(Text("scripts/" + script), @"\[(?:string(?:\[\])?|switch)\]\$(\w+)")
            .Select(m => m.Groups[1].Value)
            .ToList();
        declared.ShouldNotBeEmpty();
        var calls = CallsOf(runbook, script);
        calls.ShouldNotBeEmpty();

        var all = new List<string>();
        foreach (var call in calls)
        {
            // Was in Anführungszeichen steht, ist ein Wert, kein Parameter.
            var passed = Regex.Matches(Regex.Replace(call, "\"[^\"]*\"", "\"\""), @"(?<=\s)-([A-Za-z]\w*)")
                .Select(m => m.Groups[1].Value)
                .ToList();

            passed.ShouldBeSubsetOf(declared, call);
            all.AddRange(passed);
        }

        // Ein Runbook darf ein Skript auch ohne Parameter nennen, aber nicht nur so: sonst prüfte der Test nichts.
        all.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("scripts/publish.ps1")]
    [InlineData("scripts/sign.ps1")]
    public void A_script_refuses_a_parameter_it_does_not_know(string script)
    {
        // Ohne eines von beiden nimmt PowerShell einen unbekannten Parameter stillschweigend hin und läuft
        // mit den Vorgaben; so hat „publish.ps1 -Rid" nach dist\ gebaut statt zu scheitern.
        Regex.IsMatch(Text(script), @"\[CmdletBinding\(\)\]|\[Parameter\(").ShouldBeTrue();
    }

    [Fact]
    public void The_archive_holds_only_signed_programs()
    {
        var script = Text("scripts/publish.ps1");
        var start = script.IndexOf("Write-Host '== Archiv'", StringComparison.Ordinal);
        start.ShouldBeGreaterThan(0);
        var packing = script[start..];

        // Die Prüfung der Signatur steht vor dem Öffnen des Archivs.
        packing.IndexOf("SignerCertificate.Thumbprint -ne $Thumbprint", StringComparison.Ordinal).ShouldBeGreaterThan(0);
        packing.IndexOf("SignerCertificate.Thumbprint -ne $Thumbprint", StringComparison.Ordinal)
            .ShouldBeLessThan(packing.IndexOf("ZipFile]::Open", StringComparison.Ordinal));

        // Und die des Zeitstempels auch: die CI, die ohne ihn abbrach, signiert nicht mehr (Punkt 49).
        packing.IndexOf("if (-not $signature.TimeStamperCertificate)", StringComparison.Ordinal).ShouldBeGreaterThan(0);
        packing.IndexOf("if (-not $signature.TimeStamperCertificate)", StringComparison.Ordinal)
            .ShouldBeLessThan(packing.IndexOf("ZipFile]::Open", StringComparison.Ordinal));
        Regex.Match(script, @"\$Thumbprint = '([0-9A-F]{40})'").Groups[1].Value
            .ShouldBe(Regex.Match(Text("scripts/sign.ps1"), @"\$Thumbprint = '([0-9A-F]{40})'").Groups[1].Value);
    }

    /// <summary>
    /// Plan 0006, Schritt 19: die Kurzform gibt es je Plattform einmal – <c>tnn.cmd</c> für die
    /// Windows-Eingabeaufforderung, sonst das Shell-Skript <c>tnn</c>. Geprüft am Ordner dieses Testlaufs: das
    /// Projekt der Befehlszeile legt hierher, was es neben das Programm legt – den Katalog überall, von den
    /// beiden Kurzformen genau die für diesen Rechner.
    /// </summary>
    [Fact]
    public void The_short_form_next_to_the_program_is_the_one_for_the_platform()
    {
        var folder = AppContext.BaseDirectory;

        Directory.EnumerateFiles(Path.Combine(folder, "clis"), "*.json").ShouldNotBeEmpty();
        File.Exists(Path.Combine(folder, "tnn.cmd")).ShouldBe(OperatingSystem.IsWindows());
        File.Exists(Path.Combine(folder, "tnn")).ShouldBe(!OperatingSystem.IsWindows());
        if (!OperatingSystem.IsWindows())
        {
            // Ein Skript, das sich nicht ausführen lässt, ist keine Kurzform.
            (File.GetUnixFileMode(Path.Combine(folder, "tnn")) & UnixFileMode.UserExecute).ShouldBe(UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Each_script_asks_for_the_short_form_of_its_platform()
    {
        Text("scripts/publish.ps1").ShouldContain("'tnn.cmd'");
        Text("scripts/publish.sh").ShouldNotContain("tnn.cmd");
        Text("scripts/publish.sh").ShouldContain("SHORT=\"$OUT/tnn\"");
        Text("scripts/publish.sh").ShouldContain("\"$BIN\" \"$SHORT\"");
    }

    /// <summary>
    /// Das Shell-Skript selbst, an einem Ordner wie dem ausgelieferten: es ruft das Programm neben sich und
    /// reicht jedes Argument wörtlich durch – auch über einen Verweis aus einem anderen Ordner, wie man ihn in
    /// <c>~/bin</c> legt. Gestartet wird ein Skript, das nur seine Argumente zeigt, nie das wirkliche Programm.
    /// </summary>
    [Theory]
    [InlineData("direkt")]
    [InlineData("verweis-mit-ganzem-pfad")]
    [InlineData("verweis-mit-pfad-von-dort")]
    [InlineData("verweis-auf-einen-verweis")]
    public void The_shell_short_form_calls_the_program_next_to_it_with_the_arguments_as_they_are(string way)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Das Shell-Skript tnn gibt es nur außerhalb von Windows.");

        // Für die Analyse: nach dem Überspringen kommt hier unter Windows nichts mehr an.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Directory.CreateTempSubdirectory("tirnanog-tnn-").FullName;
        try
        {
            var home = Directory.CreateDirectory(Path.Combine(root, "ein ordner")).FullName;
            var links = Directory.CreateDirectory(Path.Combine(root, "bin")).FullName;
            var shortForm = Path.Combine(home, "tnn");
            Executable.Copy(Path.Combine(AppContext.BaseDirectory, "tnn"), shortForm);
            var program = Path.Combine(home, "tirnanog");
            Executable.Write(program, "#!/bin/sh\nfor a in \"$@\"; do printf '[%s]\\n' \"$a\"; done\n");

            var called = shortForm;
            if (way != "direkt")
            {
                called = Path.Combine(links, "tnn");
                var first = way == "verweis-auf-einen-verweis" ? Path.Combine(links, "erster") : called;
                File.CreateSymbolicLink(first, way == "verweis-mit-ganzem-pfad" ? shortForm : "../ein ordner/tnn");
                if (first != called)
                {
                    File.CreateSymbolicLink(called, "erster");
                }
            }

            string[] arguments = ["send", "zwei worte", "a\"b", "$HOME", "*", "-x=1"];
            var start = new System.Diagnostics.ProcessStartInfo(called)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = root,
            };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = System.Diagnostics.Process.Start(start).ShouldNotBeNull();
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit(30_000).ShouldBeTrue();

            error.ShouldBeEmpty();
            process.ExitCode.ShouldBe(0);
            output.Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldBe([.. arguments.Select(a => $"[{a}]")]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TirNaNog.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("TirNaNog.slnx nicht gefunden; der Test braucht den Quellbaum.");
    }
}
