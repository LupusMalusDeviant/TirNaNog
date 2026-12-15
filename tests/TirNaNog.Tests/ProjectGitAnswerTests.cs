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

    private static readonly ProjectGit Main = new("main", "abc1234", true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Sub(HubFixture hub, string name) => Directory.CreateDirectory(Path.Combine(hub.DataDir, name)).FullName;

    [Fact]
    public async Task While_git_does_not_answer_the_project_keeps_its_last_known_git_state()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        var added = await AddKnownAsync(hub, client);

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
        ToldSinceKnown(hub, "projekt").ShouldBe([Main, Main with { Branch = "tnn/neu" }]);
    }

    /// <summary>
    /// Der Stand entsteht aus vier Aufrufen. Am Stand vor dem Schritt hieß ein <c>status</c> ohne Antwort
    /// „sauber", und das Projekt zeigte den neuen Zweig ohne die ungesicherte Änderung.
    /// </summary>
    [Fact]
    public async Task When_only_one_of_the_calls_does_not_answer_no_half_read_state_is_shown()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        await AddKnownAsync(hub, client);

        // Der Zweig ist schon ein anderer, aber die Frage nach den Änderungen bleibt ohne Antwort.
        fake.SilentAt(GitCommands.Status, true);
        fake.Branch("tnn/halb");
        await ReadAgainAsync(hub, fake);
        fake.Branch("tnn/ganz");
        fake.SilentAt(GitCommands.Status, false);
        await ChangedAsync(hub, p => p.Git is { Branch: "tnn/ganz" });

        ToldSinceKnown(hub, "projekt").ShouldBe([Main, Main with { Branch = "tnn/ganz" }]);
    }

    [Fact]
    public async Task When_git_answers_that_the_folder_is_no_repository_the_git_state_goes()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        // Das ist eine Antwort, kein Schweigen: der Ordner ist kein Repo mehr.
        fake.NoRepository(true);
        var gone = await ChangedAsync(hub, p => p.Git is null);

        added.Git.ShouldBe(Main);
        gone.Id.ShouldBe("projekt");
        gone.GitUnanswered.ShouldBeFalse();
        (await client.ListProjectsAsync(Cancel)).Single().Git.ShouldBeNull();
    }

    [Fact]
    public async Task A_folder_that_disappears_has_no_git_state_and_that_is_not_a_silent_git()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        var folder = Sub(hub, "projekt");
        var added = await client.AddProjectAsync(folder, null, Cancel);

        // Gelöscht wird erst, wenn niemand mehr im Ordner liest: verschwindet er mitten in einem Lesen, ließ
        // sich der Stand wirklich nicht lesen, und das Protokoll sagt es zu Recht.
        await SettledAsync(hub);
        await DeleteAsync(folder);
        var missing = await ChangedAsync(hub, p => !p.Exists);

        added.Git.ShouldBe(Main);
        missing.Git.ShouldBeNull();
        missing.GitUnanswered.ShouldBeFalse();
        SilentLines(hub).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_project_git_never_answered_for_has_no_git_state_until_it_answers()
    {
        using var fake = new FakeGit();
        fake.Silent(true);
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();

        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);
        fake.Silent(false);
        var known = await ChangedAsync(hub, p => p.Git is not null);

        added.Git.ShouldBeNull();
        added.GitUnanswered.ShouldBeTrue();
        known.Git.ShouldBe(Main);
        known.GitUnanswered.ShouldBeFalse();
    }

    [Fact]
    public async Task The_log_says_once_per_silence_that_git_did_not_answer()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Silence));
        var client = await hub.ConnectAsync();
        await AddKnownAsync(hub, client);

        // Gezählt wird ab hier: auf einem langsamen Rechner kann schon das Anlegen ohne Antwort geblieben sein.
        var before = SilentLines(hub).Count;
        fake.Silent(true);
        await ReadAgainAsync(hub, fake);
        await ReadAgainAsync(hub, fake);
        var first = SilentLines(hub)[before..];
        fake.Silent(false);

        // Dass git wieder geantwortet hat, zeigt der neue Zweig – ein Lesen allein muss dafür nicht reichen.
        fake.Branch("tnn/antwort");
        await ChangedAsync(hub, p => p.Git is { Branch: "tnn/antwort" });
        var answered = SilentLines(hub)[before..];
        fake.Silent(true);
        await ReadAgainAsync(hub, fake);
        var second = SilentLines(hub)[before..];

        first.ShouldBe(["Projekt projekt: der Git-Stand ließ sich nicht lesen; der letzte bekannte gilt weiter."]);
        answered.Count.ShouldBe(1);
        second.Count.ShouldBe(2);
    }

    /// <summary>
    /// Ein Schweigen endet auch dann, wenn git mit demselben Stand wieder antwortet – am Git-Stand des
    /// Projekts ändert sich dabei nichts. Statt zu schweigen scheitert git hier an der Frage nach den
    /// Änderungen: das gilt wie keine Antwort (N50 c) und braucht keine Frist, die abläuft.
    /// </summary>
    [Fact]
    public async Task After_an_answer_with_the_same_state_the_next_silence_is_logged_again()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        fake.FailingAt(GitCommands.Status, true);
        await ReadAgainAsync(hub, fake);
        var first = SilentLines(hub).Count;
        fake.FailingAt(GitCommands.Status, false);
        await ReadAgainAsync(hub, fake);
        var answered = SilentLines(hub).Count;
        fake.FailingAt(GitCommands.Status, true);
        await ReadAgainAsync(hub, fake);
        var second = SilentLines(hub).Count;

        added.Git.ShouldBe(Main);
        first.ShouldBe(1);
        answered.ShouldBe(1);
        second.ShouldBe(2);
        Told(hub, "projekt").ShouldBe([Main]);

        // Mitgeteilt wird dabei nur, dass git schweigt und wieder antwortet (N53 d).
        Flags(hub, "projekt").ShouldBe([false, true, false, true]);
    }

    // ---- Das Projekt sagt, dass git zuletzt nicht geantwortet hat (Plan 0006, Punkt 51; N53) ----------

    [Fact]
    public async Task While_git_does_not_answer_the_project_says_so_and_shows_its_last_state()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        fake.FailingAt(GitCommands.Status, true);
        var silent = await ChangedAsync(hub, p => p.GitUnanswered);
        var listed = (await client.ListProjectsAsync(Cancel)).Single();
        fake.Branch("tnn/neu");
        fake.FailingAt(GitCommands.Status, false);
        var again = await ChangedAsync(hub, p => p.Git is { Branch: "tnn/neu" });

        added.GitUnanswered.ShouldBeFalse();
        silent.Git.ShouldBe(Main);
        listed.GitUnanswered.ShouldBeTrue();
        listed.Git.ShouldBe(Main);
        again.GitUnanswered.ShouldBeFalse();
    }

    [Fact]
    public async Task The_project_is_told_once_when_git_falls_silent_and_not_with_every_attempt()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);

        fake.FailingAt(GitCommands.Status, true);
        await ChangedAsync(hub, p => p.GitUnanswered);
        await ReadAgainAsync(hub, fake);
        await ReadAgainAsync(hub, fake);
        await ReadAgainAsync(hub, fake);

        Flags(hub, "projekt").ShouldBe([false, true]);
    }

    [Fact]
    public void On_the_wire_the_field_is_gitUnanswered_and_a_project_without_it_counts_as_answered()
    {
        var project = new Project("projekt", "projekt", "ordner", true, Main, null, null, 0, DateTimeOffset.UnixEpoch)
        {
            GitUnanswered = true,
        };

        var sent = JsonSerializer.SerializeToNode(project, ProtocolJson.Default.Project)!.AsObject();
        var flag = sent["gitUnanswered"];
        sent.Remove("gitUnanswered");
        var fromOlderService = sent.Deserialize(ProtocolJson.Default.Project);

        flag.ShouldNotBeNull().GetValue<bool>().ShouldBeTrue();
        fromOlderService.ShouldNotBeNull().GitUnanswered.ShouldBeFalse();
        fromOlderService.Git.ShouldBe(Main);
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
        var folder = Path.GetTempPath();

        var whole = new Git(fake.Program, Limits.Answer).Info(folder, out var wholeAnswered);
        fake.SilentAt(questions[question - 1], true);

        // Auf einem langsamen Rechner kann schon eine der Fragen davor die Frist überziehen; dann war es nicht
        // die stumme, an der das Lesen endete, und es wird noch einmal gelesen. Zu viele Fragen stellt ein
        // Fehler im Dienst bei jedem Lesen – das fängt die Wiederholung nicht ab.
        int asked;
        var attempts = 0;
        do
        {
            var calls = fake.Calls;
            var half = new Git(fake.Program, Limits.Silence).Info(folder, out var halfAnswered);
            asked = fake.Calls - calls;

            // In jedem Versuch: auch ein Lesen, das schon an einer früheren Frage endete, ergibt keinen Stand
            // und gilt nicht als Antwort.
            half.ShouldBeNull();
            halfAnswered.ShouldBeFalse();
        }
        while (asked < question && ++attempts < 5);

        whole.ShouldBe(Main);
        wholeAnswered.ShouldBeTrue();
        asked.ShouldBe(question);
    }

    [Fact]
    public void A_missing_git_and_a_folder_that_is_no_repository_are_answers()
    {
        using var fake = new FakeGit();
        fake.NoRepository(true);
        var folder = Path.GetTempPath();

        var none = new Git(fake.Program, Limits.Answer).Info(folder, out var noneAnswered);
        var missing = new Git("git-das-es-nicht-gibt").Info(folder, out var missingAnswered);

        none.ShouldBeNull();
        noneAnswered.ShouldBeTrue();
        missing.ShouldBeNull();
        missingAnswered.ShouldBeTrue();
    }

    /// <summary>
    /// Lässt den Dienst den Git-Stand einmal lesen und wartet auf genau dieses Lesen. Der Dienst liest nie
    /// zweimal zugleich; ist dieses Lesen zu Ende, läuft also kein anderes – auch keines, das sein eigener
    /// Takt neben <c>project.add</c> begonnen hat (Plan 0006, Punkt 33).
    /// </summary>
    private static async Task SettledAsync(HubFixture hub)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        while (true)
        {
            hub.Time.Advance(TimeSpan.FromSeconds(31));
            var reading = hub.Hub.Projects.Tick(clientConnected: true);

            // Liest der Dienst gerade schon, kommt die fertige Aufgabe zurück, und es wird nichts begonnen.
            if (!ReferenceEquals(reading, Task.CompletedTask))
            {
                await reading;
                return;
            }

            await Task.Delay(20, timeout.Token);
        }
    }

    /// <summary>
    /// Löscht den Ordner, sobald ihn niemand mehr hält. Unter Windows lässt sich ein Ordner nicht löschen,
    /// solange ein Prozess ihn als Arbeitsordner hat – und das Skript, das eben darin lief, gibt ihn auf einem
    /// ausgelasteten Rechner erst einen Augenblick nach seinem Ende frei.
    /// </summary>
    private static async Task DeleteAsync(string folder)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                Directory.Delete(folder);
                return;
            }
            catch (IOException) when (watch.Elapsed < Limits.Answer)
            {
                await Task.Delay(50, Cancel);
            }
        }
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

    /// <summary>Was der Dienst für das Projekt mitgeteilt hat, in seiner Reihenfolge.</summary>
    private static List<Project> Notified(HubFixture hub, string projectId) =>
        [.. hub.Notifications.All
            .Where(n => n.Method == Methods.ProjectChanged)
            .Select(n => n.Params?.Deserialize(ProtocolJson.Default.Project))
            .Where(p => p?.Id == projectId)
            .Select(p => p!)];

    /// <summary>
    /// Die Git-Stände, die der Dienst für das Projekt mitgeteilt hat, in ihrer Reihenfolge. Derselbe Stand
    /// zweimal hintereinander zählt einmal: dazwischen hat nur gewechselt, ob git antwortet (N53 d) – auf
    /// einem langsamen Rechner auch dort, wo ein Test es nicht herbeiführt.
    /// </summary>
    private static List<ProjectGit?> Told(HubFixture hub, string projectId)
    {
        var states = new List<ProjectGit?>();
        foreach (var project in Notified(hub, projectId))
        {
            if (states.Count == 0 || states[^1] != project.Git)
            {
                states.Add(project.Git);
            }
        }

        return states;
    }

    /// <summary>Ob git zuletzt nicht geantwortet hat, je Mitteilung für das Projekt.</summary>
    private static List<bool> Flags(HubFixture hub, string projectId) =>
        [.. Notified(hub, projectId).Select(project => project.GitUnanswered)];

    /// <summary>
    /// Wie <see cref="Told"/>, aber erst ab dem ersten Stand: was davor war, ist ein Projekt, dessen Stand noch
    /// nie gelesen wurde (N49 d). Ein fehlender Stand danach bleibt in der Liste.
    /// </summary>
    private static List<ProjectGit?> ToldSinceKnown(HubFixture hub, string projectId) =>
        [.. Told(hub, projectId).SkipWhile(git => git is null)];

    /// <summary>
    /// Legt das Projekt an und wartet, bis der Dienst seinen Git-Stand kennt. Die Frist dieser Tests ist die
    /// kurze, weil sie später ablaufen soll; beim Anlegen kann sie auf einem langsamen Rechner auch ablaufen,
    /// obwohl das Skript antwortet (so im Lauf der CI vom 2026-12-14 unter Windows). Dann hat das Projekt noch
    /// keinen Stand, und der Dienst liest ihn mit dem nächsten Takt.
    /// </summary>
    private static async Task<Project> AddKnownAsync(HubFixture hub, HubClient client)
    {
        var added = await client.AddProjectAsync(Sub(hub, "projekt"), null, Cancel);
        return added.Git is not null ? added : await ChangedAsync(hub, p => p.Git is not null);
    }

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
        // Die lange Frist: sie läuft nur ab, wenn etwas nicht stimmt, und ein Lesen, bei dem ein Aufruf die
        // kurze überzieht, kostet auf einem langsamen Rechner schon mehrere Sekunden.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Limits.Answer);
        while (!condition())
        {
            hub.Time.Advance(TimeSpan.FromSeconds(31));
            await hub.Hub.Projects.Tick(clientConnected: true);
            await Task.Delay(20, timeout.Token);
        }
    }
}
