using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Dienst;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, was gilt, wenn sich die ungesicherten Änderungen eines Ordners nicht feststellen lassen – weil
/// <c>git status</c> nicht antwortet oder mit einem Fehler endet (Plan 0006, Schritt 30; Vertrag 0004, N50):
/// „sauber" sagt der Dienst dann nicht. Über die echte Pipe mit dem echten Client; an der Stelle von git steht
/// ein Skript, in zwei Tests das echte git mit einem beschädigten Index.
/// </summary>
public sealed class WorktreeGitAnswerTests
{
    /// <summary>Nur wo git schweigt, wartet der Test eine Frist ab; ein git, das scheitert, antwortet.</summary>
    private static TimeSpan For(bool silent) => silent ? Limits.Silence : Limits.Answer;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    /// <summary>
    /// Ein Aufruf, dem git antworten soll. Wo der Test git die kurze Frist gibt, um ihr Ablaufen abzuwarten,
    /// gilt sie auch für diese Aufrufe, und auf einem ausgelasteten Rechner läuft sie auch bei ihnen einmal ab
    /// (Plan 0006, Punkt 66). Der Dienst sagt dann „git antwortet nicht" und hat nichts geändert
    /// (Vertrag 0004, N54 b), oder er kennt die Änderungen eines Ordners nicht; der Test fragt noch einmal.
    /// </summary>
    /// <param name="complete">Was die Antwort zeigen muss, damit git wirklich jedem Aufruf geantwortet hat.</param>
    private static async Task<T> AnsweredAsync<T>(Func<Task<T>> call, Func<T, bool>? complete = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try
            {
                var result = await call();
                if (complete is null || complete(result) || watch.Elapsed > Limits.Answer)
                {
                    return result;
                }

                await Task.Delay(50, Cancel);
            }
            catch (RpcException e) when (e.Code == ErrorCodes.GitUnanswered && watch.Elapsed < Limits.Answer)
            {
                // Die Frist ist bei einem Aufruf abgelaufen, der antworten sollte: noch einmal.
            }
        }
    }

    private static Task<bool> AnsweredAsync(Func<Task> call) => AnsweredAsync(async () =>
    {
        await call();
        return true;
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_worktree_whose_changes_cannot_be_read_is_not_listed_as_clean(bool silent)
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, For(silent)));
        var client = await hub.ConnectAsync();
        var worktree = await WorktreeAsync(hub, client, fake);
        fake.Clean(true);
        // Nur mit der kurzen Frist kann ein status, das antworten soll, zu spät kommen; sonst zählt die erste Antwort.
        var clean = await AnsweredAsync(
            () => client.ListWorktreesAsync("projekt", Cancel),
            silent ? list => list.All(w => !w.Dirty) : null);

        Unreadable(fake, silent);
        var listed = await AnsweredAsync(() => client.ListWorktreesAsync("projekt", Cancel));

        clean.Select(w => w.Dirty).ShouldBe([false, false]);
        listed.Select(w => w.Path).ShouldBe([clean[0].Path, worktree.Path]);
        listed.Select(w => w.Dirty).ShouldBe([true, true]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_worktree_whose_changes_cannot_be_read_is_not_removed_without_force(bool silent)
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, For(silent)));
        var client = await hub.ConnectAsync();
        var worktree = await WorktreeAsync(hub, client, fake);

        Unreadable(fake, silent);
        var refused = await FailsAsync(() => AnsweredAsync(
            () => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path), Cancel)));
        fake.Clean(true);
        Readable(fake);
        var still = await AnsweredAsync(() => client.ListWorktreesAsync("projekt", Cancel));

        refused.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        refused.Message.ShouldContain("nicht feststellen");
        refused.Data!.Value.GetProperty("detail").GetString()!
            .ShouldContain(silent ? "nicht geantwortet" : "index file corrupt");

        // git ist nach dem Entfernen gar nicht erst gefragt worden, und der Hub führt den Worktree weiter.
        fake.CallsOf("worktree remove").ShouldBeEmpty();
        still[1].Managed.ShouldBeTrue();
    }

    /// <summary>Mit <c>force</c> hat der Nutzer gesagt, dass er die Änderungen nicht braucht – auch die, die niemand kennt.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task With_force_a_worktree_whose_changes_cannot_be_read_is_removed(bool silent)
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, For(silent)));
        var client = await hub.ConnectAsync();
        var worktree = await WorktreeAsync(hub, client, fake);

        Unreadable(fake, silent);
        await AnsweredAsync(
            () => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path, Force: true), Cancel));

        fake.CallsOf("worktree remove").Single().ShouldStartWith("worktree remove --force ");
    }

    [Fact]
    public async Task A_worktree_whose_changes_are_read_is_removed_or_refused_as_before()
    {
        using var fake = new FakeGit();
        await using var hub = new HubFixture(git: new Git(fake.Program, Limits.Answer));
        var client = await hub.ConnectAsync();
        var worktree = await WorktreeAsync(hub, client, fake);

        var refused = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path), Cancel));
        fake.Clean(true);
        await client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path), Cancel);

        refused.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        refused.Data!.Value.GetProperty("files").EnumerateArray().Select(f => f.GetString()).ShouldBe(["datei.txt"]);
        fake.CallsOf("worktree remove").Single().ShouldStartWith("worktree remove ");
        fake.CallsOf("worktree remove --force").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_changes_of_a_folder_are_unknown_when_git_does_not_answer_or_fails(bool silent)
    {
        using var fake = new FakeGit();
        fake.Clean(true);
        var git = new Git(fake.Program, For(silent));
        var folder = Path.GetTempPath();

        // Mit der kurzen Frist kann schon der Aufruf, der antworten soll, einmal zu lange brauchen: noch einmal.
        IReadOnlyList<string>? clean = null;
        string? nothing = null;
        Wait.Eventually(() => (clean = git.Changes(folder, out nothing)) is not null, Limits.Answer);
        Unreadable(fake, silent);
        var unknown = git.Changes(folder, out var failure);

        clean.ShouldNotBeNull().ShouldBeEmpty();
        nothing.ShouldBeNull();
        unknown.ShouldBeNull();
        failure.ShouldNotBeNull().ShouldContain(silent ? "nicht geantwortet" : "index file corrupt");
    }

    /// <summary>Für den Stand eines Projekts heißt ein <c>status</c>, das scheitert, „keine Antwort" – wie eines, das schweigt.</summary>
    [Fact]
    public void A_state_whose_changes_git_fails_to_tell_is_no_state()
    {
        using var fake = new FakeGit();
        fake.Clean(true);
        var git = new Git(fake.Program, Limits.Answer);
        var folder = Path.GetTempPath();

        var clean = git.Info(folder, out var cleanAnswered);
        fake.FailingAt(GitCommands.Status, true);
        var failed = git.Info(folder, out var failedAnswered);

        clean.ShouldBe(new ProjectGit("main", "abc1234", false));
        cleanAnswered.ShouldBeTrue();
        failed.ShouldBeNull();
        failedAnswered.ShouldBeFalse();
    }

    /// <summary>
    /// Am echten git: mit einem beschädigten Index endet <c>git status</c> im Worktree mit einem Fehler. Der
    /// Worktree hat eine neue Datei; „sauber" wäre falsch.
    /// </summary>
    [Fact]
    public async Task With_a_damaged_index_the_real_git_does_not_make_a_worktree_clean_or_removable()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var worktree = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);
        var file = Path.Combine(worktree.Path, "neu.txt");
        File.WriteAllText(file, "x");

        File.WriteAllText(Path.Combine(repo.Path, ".git", "worktrees", "a", "index"), "kaputt");
        var listed = await client.ListWorktreesAsync("projekt", Cancel);
        var refused = await FailsAsync(() => client.RemoveWorktreeAsync(new WorktreeRemoveParams("projekt", worktree.Path), Cancel));

        listed[1].Dirty.ShouldBeTrue();
        refused.Code.ShouldBe(ErrorCodes.WorktreeFailed);
        refused.Message.ShouldContain("nicht feststellen");
        refused.Data!.Value.GetProperty("detail").GetString()!.ShouldContain("index");
        File.Exists(file).ShouldBeTrue();
    }

    /// <summary>
    /// Am echten git: einen Worktree, dessen Ordner jemand von Hand gelöscht hat, nennt git weiter. Wo kein
    /// Ordner ist, sind keine ungesicherten Änderungen – das ist bekannt, nicht „nicht feststellbar".
    /// </summary>
    [Fact]
    public async Task A_worktree_whose_folder_is_gone_has_no_unsaved_changes()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        await client.AddProjectAsync(repo.Path, null, Cancel);
        var worktree = await client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel);

        Directory.Delete(worktree.Path, recursive: true);
        var listed = await client.ListWorktreesAsync("projekt", Cancel);

        listed.Select(w => w.Path).ShouldBe([repo.Path, worktree.Path]);
        listed[1].Dirty.ShouldBeFalse();
    }

    /// <summary>
    /// Am echten git: wird der Index des Hauptordners beschädigt, bleibt der Stand des Projekts, wie er zuletzt
    /// gelesen wurde – das Projekt wird nicht „sauber", nur weil git es nicht mehr sagen kann.
    /// </summary>
    [Fact]
    public async Task With_a_damaged_index_the_real_git_leaves_the_project_with_its_last_known_state()
    {
        TempRepo.Require();
        await using var hub = new HubFixture();
        using var repo = new TempRepo();
        var client = await hub.ConnectAsync();
        File.WriteAllText(Path.Combine(repo.Path, "neu.txt"), "x");
        var added = await client.AddProjectAsync(repo.Path, null, Cancel);

        File.WriteAllText(Path.Combine(repo.Path, ".git", "index"), "kaputt");
        hub.Time.Advance(TimeSpan.FromSeconds(31));
        await hub.Hub.Projects.Tick(clientConnected: true);
        var after = (await client.ListProjectsAsync(Cancel)).Single();

        added.Git!.Dirty.ShouldBeTrue();
        after.Git.ShouldBe(added.Git);
    }

    /// <summary>Ein Projekt mit einem Worktree, den der Hub angelegt hat und den <c>worktree list</c> nennt.</summary>
    private static async Task<Worktree> WorktreeAsync(HubFixture hub, HubClient client, FakeGit fake)
    {
        var folder = Directory.CreateDirectory(Path.Combine(hub.DataDir, "projekt")).FullName;
        await client.AddProjectAsync(folder, null, Cancel);
        var worktree = await AnsweredAsync(
            () => client.CreateWorktreeAsync(new WorktreeCreateParams("projekt", "a"), Cancel));
        fake.Worktrees(folder, worktree.Path);
        return worktree;
    }

    private static void Unreadable(FakeGit fake, bool silent)
    {
        if (silent)
        {
            fake.SilentAt(GitCommands.Status, true);
        }
        else
        {
            fake.FailingAt(GitCommands.Status, true);
        }
    }

    private static void Readable(FakeGit fake)
    {
        fake.SilentAt(GitCommands.Status, false);
        fake.FailingAt(GitCommands.Status, false);
    }
}
