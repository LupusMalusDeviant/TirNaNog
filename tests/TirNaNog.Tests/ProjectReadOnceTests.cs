using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass der Dienst den Stand eines Projekts nie zweimal zugleich liest (Plan 0006, Schritt 33;
/// Vertrag 0004, N51). Gelesen wird an drei Stellen: beim Anlegen, für die Liste und im Takt des Dienstes.
/// An der Stelle von git steht ein Skript, dessen erste Frage zwei Sekunden braucht; in dieser Zeit kommt
/// der zweite Leser dazu. Gezählt wird, wie oft das Skript gerufen wurde: ein Lesen sind vier Aufrufe.
/// </summary>
public sealed class ProjectReadOnceTests
{
    private const int OneRead = 4;

    private static readonly ProjectGit Main = new("main", "abc1234", true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_project_that_is_being_added_is_not_read_a_second_time_by_the_tick()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        fake.SlowAt(GitCommands.InsideWorkTree, true);

        var adding = client.AddProjectAsync(Folder(hub.DataDir), null, Cancel);
        await UntilAsync(() => fake.Calls > 0);
        await hub.Hub.Projects.Tick(clientConnected: true).WaitAsync(Limits.Answer, Cancel);
        var added = await adding;

        added.Git.ShouldBe(Main);
        fake.Calls.ShouldBe(OneRead);
    }

    [Fact]
    public async Task After_a_start_the_list_and_the_tick_read_a_project_once_between_them()
    {
        using var fake = new FakeGit();
        var data = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await StoreAsync(data, fake);
        var before = fake.Calls;
        fake.SlowAt(GitCommands.InsideWorkTree, true);

        await using var hub = new HubFixture(dataDir: data, git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        var listing = client.ListProjectsAsync(Cancel);
        await UntilAsync(() => fake.Calls > before);
        await hub.Hub.Projects.Tick(clientConnected: true).WaitAsync(Limits.Answer, Cancel);
        var listed = (await listing).Single();

        listed.Git.ShouldBe(Main);
        (fake.Calls - before).ShouldBe(OneRead);
    }

    /// <summary>
    /// Nach einem Start ist kein Client verbunden, und niemand fragt nach der Liste: dann liest der Takt des
    /// Dienstes, was noch nie gelesen ist – einmal, und beim nächsten Mal nichts mehr. Ohne Client gilt die
    /// Regel „alle 30 Sekunden" nicht; hier greift allein, dass das Projekt noch nie gelesen wurde.
    /// </summary>
    [Fact]
    public async Task After_a_start_without_a_client_the_tick_reads_once_what_has_never_been_read()
    {
        using var fake = new FakeGit();
        var data = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await StoreAsync(data, fake);
        var before = fake.Calls;

        await using var hub = new HubFixture(dataDir: data, git: new Git(fake.Program, Limits.Answer));
        (await UntilAsync(() => fake.Calls - before >= OneRead)).ShouldBeTrue();
        await hub.Hub.Projects.Tick(clientConnected: false).WaitAsync(Limits.Answer, Cancel);

        (fake.Calls - before).ShouldBe(OneRead);
    }

    /// <summary>Wer dazukommt, wartet auf das laufende Lesen und zeigt dessen Stand – nicht „kein Git-Repo".</summary>
    [Fact]
    public async Task Two_clients_asking_for_the_list_at_once_get_the_same_state_from_one_read()
    {
        using var fake = new FakeGit();
        var data = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        await StoreAsync(data, fake);
        var before = fake.Calls;
        fake.SlowAt(GitCommands.InsideWorkTree, true);

        await using var hub = new HubFixture(dataDir: data, git: new Git(fake.Program, Limits.Answer));
        var first = await hub.ConnectAsync();
        var second = await hub.ConnectAsync(new NotificationLog());
        var one = first.ListProjectsAsync(Cancel);
        await UntilAsync(() => fake.Calls > before);
        var two = second.ListProjectsAsync(Cancel);

        (await one).Single().Git.ShouldBe(Main);
        (await two).Single().Git.ShouldBe(Main);
        (fake.Calls - before).ShouldBe(OneRead);
    }

    /// <summary>
    /// Das laufende Lesen hat begonnen, bevor sich etwas geändert hat. Nähme es die Marke mit, bliebe der
    /// Stand von davor stehen, bis der Dienst nach dreißig Sekunden von selbst wieder liest.
    /// </summary>
    [Fact]
    public async Task What_changes_while_the_state_is_being_read_is_read_again_afterwards()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        fake.SlowAt(GitCommands.Status, true);

        // Die letzte Frage ist die langsame: nach dem Zweig hat das erste Lesen dann schon gefragt.
        var adding = client.AddProjectAsync(Folder(hub.DataDir), null, Cancel);
        await UntilAsync(() => fake.CallsOf("status").Count > 0);
        fake.Branch("tnn/neu");
        hub.Hub.Projects.Touch("projekt");

        // Der Takt kommt nach der Marke dazu und wartet; auch er löst sie nicht ein.
        var waiting = hub.Hub.Projects.Tick(clientConnected: true);
        var added = await adding;
        await waiting.WaitAsync(Limits.Answer, Cancel);
        var again = await UntilAsync(() => Told(hub).Contains(Main with { Branch = "tnn/neu" }), hub);

        added.Git.ShouldBe(Main);
        again.ShouldBeTrue();

        // Mit dem zweiten Lesen ist die Marke eingelöst: weitere Takte lesen nichts mehr.
        for (var i = 0; i < 5; i++)
        {
            await hub.Hub.Projects.Tick(clientConnected: true).WaitAsync(Limits.Answer, Cancel);
            await Task.Delay(100, Cancel);
        }

        fake.Calls.ShouldBe(2 * OneRead);
    }

    private static string Folder(string data) => Directory.CreateDirectory(Path.Combine(data, "projekt")).FullName;

    /// <summary>Ein Dienst, der ein Projekt anlegt und endet: der nächste findet es in der Ablage, ungelesen.</summary>
    private static async Task StoreAsync(string data, FakeGit fake)
    {
        await using var hub = new HubFixture(dataDir: data, git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Folder(data), null, Cancel);
    }

    private static List<ProjectGit?> Told(HubFixture hub) =>
        [.. hub.Notifications.All
            .Where(n => n.Method == Methods.ProjectChanged)
            .Select(n => n.Params?.Deserialize(ProtocolJson.Default.Project))
            .Where(p => p?.Id == "projekt")
            .Select(p => p!.Git)];

    /// <summary>
    /// Wartet, bis die Bedingung gilt. Mit einem Dienst stößt es dabei den Takt an, ohne die Uhr zu stellen:
    /// gelesen wird dann nur, was als geändert markiert ist.
    /// </summary>
    private static async Task<bool> UntilAsync(Func<bool> condition, HubFixture? hub = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        while (!condition())
        {
            if (hub is not null)
            {
                await hub.Hub.Projects.Tick(clientConnected: true);
            }

            try
            {
                await Task.Delay(20, timeout.Token);
            }
            catch (OperationCanceledException) when (!Cancel.IsCancellationRequested)
            {
                return false;
            }
        }

        return true;
    }
}
