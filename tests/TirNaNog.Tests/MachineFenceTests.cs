using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Ein Test mit echtem Dienst sieht nichts vom Rechner, auf dem er läuft: seine Optionen zeigen in den
/// eigenen Datenordner, und sein Rechner kennt nur, was der Test nennt (Plan 0006, Schritt 6).
/// </summary>
public sealed class MachineFenceTests
{
    [Fact]
    public void The_options_of_a_test_point_nowhere_but_into_its_own_folder()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "tirnanog-test-" + Guid.NewGuid().ToString("N"));

        var options = HubFixture.Relocated(dataDir, "pipe-des-tests");

        // Jeder Pfad, auch einer, den HubOptions erst später bekommt: seine Vorgabe zeigte auf den Rechner.
        var paths = typeof(HubOptions).GetProperties()
            .Where(p => p.PropertyType == typeof(string) && p.Name != nameof(HubOptions.PipeName))
            .ToList();
        paths.Select(p => p.Name).ShouldContain(nameof(HubOptions.HomeDir));
        foreach (var path in paths)
        {
            ((string?)path.GetValue(options)).ShouldNotBeNull(path.Name).ShouldStartWith(dataDir);
        }

        options.RecordSignals.ShouldBeFalse();
        HubFixture.Relocated(dataDir, "pipe-des-tests", recordSignals: true).RecordSignals.ShouldBeTrue();
    }

    [Fact]
    public void The_options_of_the_service_point_to_the_machine()
    {
        // Darum nimmt kein Test die Vorgaben: sie nennen den wirklichen Benutzerordner.
        new HubOptions("irgendwo", "pipe").HomeDir
            .ShouldBe(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    [Fact]
    public void A_fenced_machine_finds_only_what_the_test_names()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Der Suchpfad wird wie unter Windows gelesen.");

        new FencedHost("cmd").Resolve("cmd").ShouldNotBeNull().ShouldEndWith("cmd.exe", Case.Insensitive);
        new FencedHost("cmd").Resolve("CMD").ShouldNotBeNull();
        new FencedHost("powershell").Resolve("cmd").ShouldBeNull();
        new FencedHost().Resolve("cmd").ShouldBeNull();
    }

    [Fact]
    public void A_fenced_machine_runs_nothing_and_knows_no_variable()
    {
        var host = new FencedHost("cmd");

        host.Query(@"C:\Windows\System32\cmd.exe", ["/d", "/c", "ver"], TimeSpan.FromSeconds(5)).ShouldBeNull();
        host.GetVariable("PATH").ShouldBeNull();
        host.GetVariable("USERPROFILE").ShouldBeNull();
    }
}
