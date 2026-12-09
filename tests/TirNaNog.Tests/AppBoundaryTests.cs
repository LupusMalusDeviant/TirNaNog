using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TirNaNog.Tests;

/// <summary>
/// Die Oberfläche ist ein Client wie jeder andere (Vertrag 0001): sie kennt das Protokoll und die Begriffe aus
/// dem Kern, aber weder Dienst noch Terminal noch Adapter. Sie ist ein Windows-Programm und lässt sich hier
/// nicht als Assembly laden; geprüft wird deshalb an Projektdatei und Quelltext.
/// </summary>
public sealed partial class AppBoundaryTests
{
    private static readonly string AppDir = Path.Combine(RepoRoot(), "src", "TirNaNog.App");

    [Fact]
    public void The_app_references_only_the_protocol()
    {
        var project = XDocument.Load(Path.Combine(AppDir, "TirNaNog.App.csproj"));

        var references = project.Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToArray();

        references.ShouldBe(["TirNaNog.Protocol"]);
    }

    [Fact]
    public void The_app_uses_no_module_behind_the_protocol()
    {
        string[] allowed = ["TirNaNog.App", "TirNaNog.App.Model", "TirNaNog.Core", "TirNaNog.Protocol"];

        var used = SourceFiles()
            .SelectMany(file => ModuleUse().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value))
            .Distinct()
            .ToArray();

        used.ShouldNotBeEmpty();
        used.Except(allowed).ShouldBeEmpty();
    }

    [Fact]
    public void The_app_starts_no_process_itself()
    {
        // Den Dienst startet HubLauncher aus dem Protokoll; eine CLI startet nur der Dienst.
        var offenders = SourceFiles()
            .Where(file => File.ReadAllText(file).Contains("System.Diagnostics", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void The_terminal_page_loads_nothing_from_the_network()
    {
        var web = Path.Combine(AppDir, "web");
        string[] own = ["terminal.html", "terminal.css", "terminal.js"];

        foreach (var name in own)
        {
            RemoteAddress().IsMatch(File.ReadAllText(Path.Combine(web, name))).ShouldBeFalse(name);
        }

        File.ReadAllText(Path.Combine(web, "terminal.html")).ShouldContain("default-src 'none'");
    }

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(AppDir, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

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

    [GeneratedRegex(@"^\s*using\s+(TirNaNog(?:\.\w+)*)\s*;", RegexOptions.Multiline)]
    private static partial Regex ModuleUse();

    [GeneratedRegex(@"(https?:)?//[\w.-]+\.\w+", RegexOptions.IgnoreCase)]
    private static partial Regex RemoteAddress();
}
