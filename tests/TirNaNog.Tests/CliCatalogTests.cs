using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den mitgelieferten Katalog der CLIs (Vertrag 0008, Regel 2; Plan 0003, Schritte 18 und 19): die
/// Dateien unter <c>src/TirNaNog/clis</c>. Geprüft wird, was ohne die CLIs zu prüfen ist: dass jede Datei die
/// Prüfung der Beschreibungen besteht, dass der Hub ihre Wege ausführen könnte und dass der Katalog neben dem
/// Programm liegt. Installiert und gestartet wird nichts.
/// </summary>
public sealed class CliCatalogTests
{
    /// <summary>Die Wahl des Nutzers aus Schritt 18.</summary>
    private static readonly string[] Chosen = ["copilot", "crush", "goose", "grok", "kimi", "qwen"];

    private static readonly string SourceDir = Path.Combine(RepoRoot(), "src", "TirNaNog", HubOptions.CliCatalogFolder);

    public static TheoryData<string> Ids => [.. Chosen];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static HarnessDescription Read(string id)
    {
        var reading = HarnessDescriptionRules.Parse(File.ReadAllText(Path.Combine(SourceDir, id + ".json")));
        reading.Problem.ShouldBeNull();
        return reading.Description.ShouldNotBeNull();
    }

    [Fact]
    public void The_catalog_holds_exactly_the_chosen_clis()
    {
        var files = Directory.GetFiles(SourceDir).Select(Path.GetFileName).Order(StringComparer.Ordinal);

        files.ShouldBe(Chosen.Select(id => id + ".json"));
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void A_description_is_valid_and_named_like_its_file(string id)
    {
        var description = Read(id);

        description.Id.ShouldBe(id);
        description.Homepage.ShouldNotBeNull();

        // Ein Name, kein Pfad: wo die CLI liegt, weiß erst der Rechner, auf dem sie installiert ist.
        description.Program.ShouldNotContain('\\');
        description.Program.ShouldNotContain('/');
        description.Program.ShouldNotContain(':');
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void A_description_names_a_way_the_hub_can_run(string id)
    {
        var description = Read(id);

        description.Install.ShouldNotBeEmpty();
        foreach (var way in description.Install)
        {
            MaintenanceWays.Packaged.ShouldContain(way.Way);
            MaintenanceRules.PackageProblem(way.Way, way.Package).ShouldBeNull();
        }

        description.Install.Select(way => way.Way).ShouldBeUnique();
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void A_description_starts_the_cli_without_a_switch_that_stops_it_asking(string id)
    {
        var description = Read(id);
        IEnumerable<string> arguments =
        [
            .. description.LaunchArguments,
            .. description.ResumeArguments ?? [],
            .. description.ModelArguments ?? [],
            .. description.Source?.Arguments ?? [],
        ];

        // Die Prüfung der Beschreibungen weist das schon ab; hier steht es noch einmal am Katalog selbst.
        arguments.ShouldAllBe(argument => !ProfileRules.ConsentSwitches.Contains(argument)
            && !argument.StartsWith(ProfileRules.DangerousPrefix, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void A_description_passes_a_key_only_through_the_placeholder(string id)
    {
        var description = Read(id);

        foreach (var (name, value) in description.Source?.Environment ?? new Dictionary<string, string>())
        {
            if (ProfileRules.IsSecretName(name))
            {
                value.ShouldBe(HarnessDescriptionRules.KeyPlaceholder);

                // Was die Bindung setzt, fällt ohne Quelle aus der Umgebung (Regel 5).
                description.KeyVariables.Concat(SubscriptionGuard.KeyVariables).ShouldContain(name);
            }
        }
    }

    [Fact]
    public void The_catalog_lies_next_to_the_program()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, HubOptions.CliCatalogFolder);

        foreach (var id in Chosen)
        {
            File.ReadAllText(Path.Combine(shipped, id + ".json")).ShouldBe(File.ReadAllText(Path.Combine(SourceDir, id + ".json")));
        }

        Directory.GetFiles(shipped).Length.ShouldBe(Chosen.Length);
    }

    [Fact]
    public async Task A_service_with_the_catalog_lists_every_cli_without_a_problem()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        var catalog = Directory.CreateDirectory(Path.Combine(dataDir, HubOptions.CliCatalogFolder)).FullName;
        foreach (var id in Chosen)
        {
            File.Copy(Path.Combine(SourceDir, id + ".json"), Path.Combine(catalog, id + ".json"));
        }

        await using var hub = new HubFixture(dataDir);
        var client = await hub.ConnectAsync();

        var harnesses = await client.ListHarnessesAsync(Cancel);

        foreach (var id in Chosen)
        {
            var harness = harnesses.Single(h => h.Id == id);
            harness.Origin.ShouldBe(HarnessOrigin.Catalog);
            harness.Problem.ShouldBeNull();

            // Auf dem Rechner der Tests ist keine davon da; im Katalog stehen heißt nicht installiert sein.
            harness.Installed.ShouldBeFalse();
            harness.Ways.ShouldNotBeEmpty();
        }

        (await client.ListProfilesAsync(Cancel)).ShouldNotContain(p => Chosen.Contains(p.HarnessId));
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
