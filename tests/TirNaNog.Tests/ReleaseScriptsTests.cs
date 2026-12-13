using System.Text.RegularExpressions;

namespace TirNaNog.Tests;

/// <summary>
/// Befund 6 des ersten Reviews (Plan 0006, Schritt 9): der Release-Workflow suchte ein Programm, das es nicht
/// gibt, rief einen Parameter auf, den es nicht gibt, und lud eine einzelne Datei hoch. Der Workflow läuft nur
/// auf einem Tag; diese Tests halten deshalb am Quelltext fest, dass Workflow, Skripte und Projekt dasselbe
/// meinen. Gebaut, signiert und hochgeladen wird hier nichts.
/// </summary>
public sealed class ReleaseScriptsTests
{
    private const string GitHub = ".github/workflows/release.yml";
    private const string GitLab = "ci/release.gitlab-ci.yml";

    private static readonly string Root = RepoRoot();

    public static TheoryData<string> Pipelines => [GitHub, GitLab];

    public static TheoryData<string> Named =>
        [GitHub, GitLab, "scripts/publish.sh", "scripts/publish.ps1", "scripts/sign.ps1", "docs/runbooks/signing.md", "docs/runbooks/bauen-und-starten.md"];

    public static TheoryData<string, string> Calls => new()
    {
        { GitHub, "publish.ps1" },
        { GitHub, "sign.ps1" },
        { GitLab, "publish.ps1" },
        { GitLab, "sign.ps1" },
    };

    private static string Text(string file) => File.ReadAllText(Path.Combine(Root, file.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Die Zeilen ohne Kommentare, die das Skript aufrufen.</summary>
    private static List<string> CallsOf(string pipeline, string script) =>
        [.. Text(pipeline).Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith('#') && l.Contains("scripts/" + script, StringComparison.Ordinal))];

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

    [Theory]
    [MemberData(nameof(Pipelines))]
    public void A_pipeline_signs_the_programs_the_project_builds(string pipeline)
    {
        var signing = CallsOf(pipeline, "sign.ps1").ShouldHaveSingleItem();

        signing.ShouldContain($"/{Program()}.exe");
        signing.ShouldContain("/TirNaNog.App.exe");
    }

    [Theory]
    [MemberData(nameof(Named))]
    public void Nothing_names_the_program_the_way_the_template_did(string file)
    {
        Text(file).ShouldNotContain("tir-na-nog");
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public void Every_parameter_a_pipeline_passes_exists_in_the_script(string pipeline, string script)
    {
        var declared = Regex.Matches(Text("scripts/" + script), @"\[(?:string(?:\[\])?|switch)\]\$(\w+)")
            .Select(m => m.Groups[1].Value)
            .ToList();
        declared.ShouldNotBeEmpty();
        var calls = CallsOf(pipeline, script);
        calls.ShouldNotBeEmpty();

        foreach (var call in calls)
        {
            // Was in Anführungszeichen steht, ist ein Wert, kein Parameter.
            var passed = Regex.Matches(Regex.Replace(call, "\"[^\"]*\"", "\"\""), @"(?<=\s)-([A-Za-z]\w*)")
                .Select(m => m.Groups[1].Value)
                .ToList();

            passed.ShouldNotBeEmpty();
            passed.ShouldBeSubsetOf(declared, call);
        }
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

    [Theory]
    [MemberData(nameof(Pipelines))]
    public void A_pipeline_builds_into_the_folder_it_signs_and_packs(string pipeline)
    {
        var builds = CallsOf(pipeline, "publish.ps1");
        var signing = CallsOf(pipeline, "sign.ps1").ShouldHaveSingleItem();
        var folder = Regex.Match(builds[0], @"-Out ((?:\$\{\{[^}]*\}\}|\S)+)");
        folder.Success.ShouldBeTrue(builds[0]);

        builds.Count.ShouldBe(2);
        builds[0].ShouldNotContain("-PackOnly");
        builds[1].ShouldContain($"-Out {folder.Groups[1].Value} ");
        builds[1].ShouldContain("-Archive ");
        builds[1].ShouldContain("-PackOnly");
        signing.ShouldContain(folder.Groups[1].Value + "/");
        // Erst bauen, dann signieren, dann packen: sonst läge Unsigniertes im Archiv.
        var text = Text(pipeline);
        text.IndexOf(builds[0], StringComparison.Ordinal).ShouldBeLessThan(text.IndexOf(signing, StringComparison.Ordinal));
        text.IndexOf(signing, StringComparison.Ordinal).ShouldBeLessThan(text.IndexOf(builds[1], StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Pipelines))]
    public void A_pipeline_ships_one_archive_per_platform_not_a_single_file(string pipeline)
    {
        var text = Text(pipeline);
        var shipped = text.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Contains("gh release upload", StringComparison.Ordinal) || l.StartsWith("paths:", StringComparison.Ordinal))
            .ToList();

        shipped.ShouldNotBeEmpty();
        shipped.ShouldAllBe(l => Regex.IsMatch(l, @"\.zip|\.tar\.gz|matrix\.archive"));
        shipped.ShouldAllBe(l => !l.Contains(".exe", StringComparison.Ordinal) && !l.Contains("matrix.ext", StringComparison.Ordinal));
        CallsOf(pipeline, "publish.sh").ShouldAllBe(l => l.Contains(".tar.gz\"", StringComparison.Ordinal));
        CallsOf(pipeline, "publish.sh").ShouldNotBeEmpty();
        if (pipeline == GitHub)
        {
            Regex.Count(text, @"archive: ""(\.zip|\.tar\.gz)""").ShouldBe(Regex.Count(text, @"- \{ rid: "));
        }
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
        Regex.Match(script, @"\$Thumbprint = '([0-9A-F]{40})'").Groups[1].Value
            .ShouldBe(Regex.Match(Text("scripts/sign.ps1"), @"\$Thumbprint = '([0-9A-F]{40})'").Groups[1].Value);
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
