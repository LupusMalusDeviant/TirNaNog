using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, was ein Projekt zeigt, wenn git nicht antwortet (Plan 0006, Schritt 28; Vertrag 0004,
/// „Fehler und Grenzen" und N49): der letzte bekannte Git-Stand gilt weiter. Über die echte Pipe mit dem
/// echten Client; an der Stelle von git steht ein Skript, das antwortet, schweigt oder „kein Repo" sagt, je
/// nachdem, welche Dateien neben ihm liegen.
/// </summary>
public sealed class ProjectGitAnswerTests
{
    private const string SilentLine = "der Git-Stand ließ sich nicht lesen";

    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(500);

    private static readonly ProjectGit Main = new("main", "abc1234", true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Sub(HubFixture hub, string name) => Directory.CreateDirectory(Path.Combine(hub.DataDir, name)).FullName;

    [Fact]
    public async Task While_git_does_not_answer_the_project_keeps_its_last_known_git_state()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limit));
        var client = await hub.ConnectAsync();
        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        fake.Silent(true);
        await ReadAgainAsync(hub, fake);
        var calls = fake.Calls;
        var meanwhile = (await client.ListProjectsAsync(Cancel)).Single();
        var askedForTheList = fake.Calls - calls;
        fake.Branch("tnn/neu");
        fake.Silent(false);
        var again = await ChangedAsync(hub, p => p.Git is { Branch: "tnn/neu" });

        added.Git.ShouldBe(Main);
        meanwhile.Git.ShouldBe(Main);
        again.Git.ShouldBe(Main with { Branch = "tnn/neu" });

        // Die Liste der Projekte wartet nicht jedes Mal von neuem auf ein git, das schweigt.
        askedForTheList.ShouldBe(0);

        // Zwischen den beiden Ständen hat git geschwiegen. Mitgeteilt wurde in der Zeit nichts – vor allem
        // nicht, das Projekt habe keinen Git-Stand mehr.
        Told(hub, "projekt").ShouldBe([Main, Main with { Branch = "tnn/neu" }]);
    }

    /// <summary>
    /// Der Stand entsteht aus vier Aufrufen. Am Stand vor dem Schritt hieß ein <c>status</c> ohne Antwort
    /// „sauber", und das Projekt zeigte den neuen Zweig ohne die ungesicherte Änderung.
    /// </summary>
    [Fact]
    public async Task When_only_one_of_the_calls_does_not_answer_no_half_read_state_is_shown()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limit));
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        // Der Zweig ist schon ein anderer, aber die Frage nach den Änderungen bleibt ohne Antwort.
        fake.SilentAt(GitCommands.Status, true);
        fake.Branch("tnn/halb");
        await ReadAgainAsync(hub, fake);
        fake.Branch("tnn/ganz");
        fake.SilentAt(GitCommands.Status, false);
        await ChangedAsync(hub, p => p.Git is { Branch: "tnn/ganz" });

        Told(hub, "projekt").ShouldBe([Main, Main with { Branch = "tnn/ganz" }]);
    }

    [Fact]
    public async Task When_git_answers_that_the_folder_is_no_repository_the_git_state_goes()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limit));
        var client = await hub.ConnectAsync();
        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        // Das ist eine Antwort, kein Schweigen: der Ordner ist kein Repo mehr.
        fake.NoRepository(true);
        var gone = await ChangedAsync(hub, p => p.Git is null);

        added.Git.ShouldBe(Main);
        gone.Id.ShouldBe("projekt");
        (await client.ListProjectsAsync(Cancel)).Single().Git.ShouldBeNull();
    }

    [Fact]
    public async Task A_folder_that_disappears_has_no_git_state_and_that_is_not_a_silent_git()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limit));
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "projekt");
        var added = await client.AddProjectAsync(folder, null, Cancel);

        Directory.Delete(folder);
        var missing = await ChangedAsync(hub, p => !p.Exists);

        added.Git.ShouldBe(Main);
        missing.Git.ShouldBeNull();
        SilentLines(hub).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_project_git_never_answered_for_has_no_git_state_until_it_answers()
    {
        using var fake = new FakeGit();
        fake.Silent(true);
        await using var hub = new HubFixture(git: new Git(fake.Program, Limit));
        var client = await hub.ConnectAsync();

        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);
        fake.Silent(false);
        var known = await ChangedAsync(hub, p => p.Git is not null);

        added.Git.ShouldBeNull();
        known.Git.ShouldBe(Main);
    }

    [Fact]
    public async Task The_log_says_once_per_silence_that_git_did_not_answer()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limit));
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        fake.Silent(true);
        await ReadAgainAsync(hub, fake);
        await ReadAgainAsync(hub, fake);
        var first = SilentLines(hub);
        fake.Silent(false);
        await ReadAgainAsync(hub, fake);
        var answered = SilentLines(hub);
        fake.Silent(true);
        await ReadAgainAsync(hub, fake);
        var second = SilentLines(hub);

        first.ShouldBe(["Projekt projekt: der Git-Stand ließ sich nicht lesen; der letzte bekannte gilt weiter."]);
        answered.Count.ShouldBe(1);
        second.Count.ShouldBe(2);
    }

    /// <summary>
    /// Der Stand entsteht aus vier Fragen, in dieser Reihenfolge: Arbeitsbaum, Commit, Zweig, Änderungen.
    /// Bleibt eine ohne Antwort, gibt es keinen Stand, und die Fragen danach werden nicht mehr gestellt.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_git_that_leaves_one_question_unanswered_says_so_and_is_not_asked_the_remaining_ones(int question)
    {
        IReadOnlyList<string>[] questions =
            [GitCommands.InsideWorkTree, GitCommands.Head, GitCommands.CurrentBranch, GitCommands.Status];
        using var fake = new FakeGit();
        var git = new Git(fake.Program, Limit);
        var folder = Path.GetTempPath();

        var whole = git.Info(folder, out var wholeAnswered);
        fake.SilentAt(questions[question - 1], true);
        var calls = fake.Calls;
        var half = git.Info(folder, out var halfAnswered);
        var asked = fake.Calls - calls;

        whole.ShouldBe(Main);
        wholeAnswered.ShouldBeTrue();
        half.ShouldBeNull();
        halfAnswered.ShouldBeFalse();
        asked.ShouldBe(question);
    }

    [Fact]
    public void A_missing_git_and_a_folder_that_is_no_repository_are_answers()
    {
        using var fake = new FakeGit();
        fake.NoRepository(true);
        var folder = Path.GetTempPath();

        var none = new Git(fake.Program, Limit).Info(folder, out var noneAnswered);
        var missing = new Git("git-das-es-nicht-gibt").Info(folder, out var missingAnswered);

        none.ShouldBeNull();
        noneAnswered.ShouldBeTrue();
        missing.ShouldBeNull();
        missingAnswered.ShouldBeTrue();
    }

    /// <summary>Die Zeilen im Protokoll des Dienstes, die sagen, dass git nicht geantwortet hat – ohne den Zeitstempel.</summary>
    private static List<string> SilentLines(HubFixture hub)
    {
        var file = Path.Combine(hub.DataDir, "logs", "dienst.log");
        return File.Exists(file)
            ? [.. File.ReadAllLines(file)
                .Where(line => line.Contains(SilentLine, StringComparison.Ordinal))
                .Select(line => line[(line.IndexOf(' ') + 1)..])]
            : [];
    }

    /// <summary>Die Git-Stände, die der Dienst für das Projekt mitgeteilt hat, in ihrer Reihenfolge.</summary>
    private static List<ProjectGit?> Told(HubFixture hub, string projectId) =>
        [.. hub.Notifications.All
            .Where(n => n.Method == Methods.ProjectChanged)
            .Select(n => n.Params?.Deserialize(ProtocolJson.Default.Project))
            .Where(p => p?.Id == projectId)
            .Select(p => p!.Git)];

    /// <summary>Lässt den Dienst den Git-Stand einmal ganz neu lesen und wartet, bis er damit fertig ist.</summary>
    private static async Task ReadAgainAsync(HubFixture hub, FakeGit fake)
    {
        var calls = fake.Calls;
        await UntilAsync(hub, () => fake.Calls > calls);
    }

    /// <summary>Wartet auf eine project.changed-Mitteilung, die die Bedingung erfüllt.</summary>
    private static async Task<Project> ChangedAsync(HubFixture hub, Func<Project, bool> predicate)
    {
        Project? found = null;
        await UntilAsync(hub, () =>
        {
            found = hub.Notifications.All
                .Where(n => n.Method == Methods.ProjectChanged)
                .Select(n => n.Params?.Deserialize(ProtocolJson.Default.Project))
                .FirstOrDefault(p => p is not null && predicate(p));
            return found is not null;
        });
        return found!;
    }

    /// <summary>
    /// Die Uhr des Dienstes geht in jeder Runde um eine halbe Minute weiter, damit er den Git-Stand neu liest;
    /// gewartet wird auf das Lesen selbst, nicht auf den Takt des Dienstes.
    /// </summary>
    private static async Task UntilAsync(HubFixture hub, Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (!condition())
        {
            hub.Time.Advance(TimeSpan.FromSeconds(31));
            await hub.Hub.Projects.Tick(clientConnected: true);
            await Task.Delay(20, timeout.Token);
        }
    }
}
