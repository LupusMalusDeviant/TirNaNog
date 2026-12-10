using System.Text.Json;
using TirNaNog.Core;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Skill-Abgleich des Dienstes gegen Vertrag 0006 (Regeln 1 bis 13), über die echte Pipe und
/// gegen Wegwerf-Ordner. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class SkillSyncTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Head(string name) => $"---\nname: {name}\ndescription: Macht etwas.\n---\n\n# {name}\n";

    private static string Source(HubFixture hub) => hub.Options.SkillSource!;

    private static string Target(HubFixture hub) => hub.Options.SkillTarget!;

    /// <summary>Legt einen Skill in die Quelle: SKILL.md und, wenn genannt, weitere Dateien.</summary>
    private static void Skill(HubFixture hub, string name, string? skillFile = null, params (string Path, string Text)[] files)
    {
        var dir = Path.Combine(Source(hub), name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, SkillRules.SkillFileName), skillFile ?? Head(name));
        foreach (var (path, text) in files)
        {
            var file = Path.Combine(dir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }

    private static async Task<(HubFixture Hub, HubClient Client)> OpenAsync(params string[] skills)
    {
        var hub = new HubFixture();
        Directory.CreateDirectory(Source(hub));
        foreach (var name in skills)
        {
            Skill(hub, name);
        }

        return (hub, await hub.ConnectAsync());
    }

    /// <summary>Gibt frei, was der Dienst gerade zeigt.</summary>
    private static async Task<SkillReport> SyncAsync(HubClient client, IReadOnlyList<string>? only = null, IReadOnlyList<string>? force = null)
    {
        var shown = await client.SkillsStatusAsync(Cancel);
        return await client.ApplySkillsAsync(shown.PlanId, only, force, Cancel);
    }

    private static SkillEntry Entry(SkillReport report, string name) => report.Entries.Single(e => e.Name == name);

    private static (SkillState, SkillAction) Stand(SkillReport report, string name) => (Entry(report, name).State, Entry(report, name).Action);

    private static async Task<RpcException> FailsAsync(Func<Task> call) => await Should.ThrowAsync<RpcException>(call);

    private static string? Field(RpcException error) =>
        error.Data?.Deserialize(ProtocolJson.Default.SyncErrorData)?.Field;

    /// <summary>Alle Dateien unter einem Ordner mit ihrem Inhalt, Pfade mit „/".</summary>
    private static Dictionary<string, string> Tree(string dir) =>
        Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(dir, file).Replace('\\', '/'), File.ReadAllText)
            : [];

    // ---- Lesen ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_skill_in_the_source_is_missing_in_the_target_and_would_be_copied()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;
        Skill(hub, "beispiel", null, ("scripts/tu.ps1", "Write-Output 1"));

        var report = await client.SkillsStatusAsync(Cancel);

        report.Source.ShouldBe(Source(hub));
        report.Target.ShouldBe(Target(hub));
        report.Problem.ShouldBeNull();
        var entry = report.Entries.ShouldHaveSingleItem();
        entry.Name.ShouldBe("beispiel");
        (entry.State, entry.Action).ShouldBe((SkillState.Missing, SkillAction.Copy));
        entry.Files.ShouldBe(2);
        entry.Bytes.ShouldBe(Tree(Path.Combine(Source(hub), "beispiel")).Values.Sum(text => (long)text.Length));
    }

    [Fact]
    public async Task A_folder_without_skill_file_and_a_loose_file_are_no_skills()
    {
        var (hub, client) = await OpenAsync("echt");
        await using var _ = hub;
        Directory.CreateDirectory(Path.Combine(Source(hub), "synced", "unter"));
        File.WriteAllText(Path.Combine(Source(hub), "synced", "unter", "x.txt"), "x");
        File.WriteAllText(Path.Combine(Source(hub), "notiz.md"), "x");

        (await client.SkillsStatusAsync(Cancel)).Entries.Select(e => e.Name).ShouldBe(["echt"]);
    }

    [Fact]
    public async Task Reading_the_state_writes_nothing()
    {
        var (hub, client) = await OpenAsync("beispiel");
        await using var _ = hub;

        await client.SkillsStatusAsync(Cancel);
        await client.SkillsStatusAsync(Cancel);

        Directory.Exists(Target(hub)).ShouldBeFalse();
        Directory.Exists(Path.GetDirectoryName(Target(hub))).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_the_source_folder_the_report_says_so_and_nothing_can_be_applied()
    {
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();

        var report = await client.SkillsStatusAsync(Cancel);

        report.Entries.ShouldBeEmpty();
        report.Problem.ShouldNotBeNull().ShouldContain("gibt es nicht");
        (await FailsAsync(() => client.ApplySkillsAsync(report.PlanId, null, null, Cancel))).Code.ShouldBe(ErrorCodes.SyncFailed);
    }

    [Fact]
    public async Task The_report_names_from_where_each_installed_cli_reads_skills()
    {
        var host = new FakeHost()
            .Install("claude", "2.1.340 (Claude Code)")
            .Install("codex", "codex-cli 0.175.0")
            .Install("opencode", "2.2.5")
            .Install("powershell", "5.1");
        await using var hub = new HubFixture(host: host);
        var client = await hub.ConnectAsync();

        var readers = (await client.SkillsStatusAsync(Cancel)).Readers;

        readers.ShouldContain(new SkillReader("claude", SkillReads.Source));
        readers.ShouldContain(new SkillReader("codex", SkillReads.Target));
        readers.ShouldContain(new SkillReader("opencode", SkillReads.Both));
        // Nicht installiert: AGY. Die Shell ist keine Agent-CLI.
        readers.Select(r => r.HarnessId).ShouldNotContain("agy");
        readers.Select(r => r.HarnessId).ShouldNotContain("generic");
    }

    [Fact]
    public async Task What_only_claude_code_has_is_hinted_at_in_the_report()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;
        Skill(hub, "fragt", Head("fragt") + "Frag mit AskUserQuestion und lies ~/.claude/skills/fragt/x.\n");

        Entry(await client.SkillsStatusAsync(Cancel), "fragt").Hints.ShouldBe([SkillRules.HintTools, SkillRules.HintPaths]);
    }

    // ---- Freigabe ---------------------------------------------------------------------------------

    [Fact]
    public async Task An_approved_plan_copies_the_skill_unchanged_and_lists_it_in_the_manifest()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;
        Skill(hub, "beispiel", null, ("scripts/tu.ps1", "Write-Output 1"), ("docs/tief/lies.md", "ä ö ü\r\n"));
        var shown = await client.SkillsStatusAsync(Cancel);

        var report = await client.ApplySkillsAsync(shown.PlanId, null, null, Cancel);

        Stand(report, "beispiel").ShouldBe((SkillState.Same, SkillAction.None));
        Entry(report, "beispiel").Problem.ShouldBeNull();
        Tree(Path.Combine(Target(hub), "beispiel")).ShouldBe(Tree(Path.Combine(Source(hub), "beispiel")), ignoreOrder: true);
        var manifest = JsonSerializer.Deserialize(
            File.ReadAllText(Path.Combine(Target(hub), SkillRules.ManifestName)), ProtocolJson.Default.SkillManifest)!;
        manifest.Skills.Keys.ShouldBe(["beispiel"]);
        manifest.Skills["beispiel"].Files.ShouldBe(3);
        Directory.EnumerateFileSystemEntries(Target(hub)).Select(Path.GetFileName)
            .ShouldBe(["beispiel", SkillRules.ManifestName], ignoreOrder: true);
    }

    [Fact]
    public async Task Applying_never_writes_into_the_source()
    {
        var (hub, client) = await OpenAsync("eins", "zwei");
        await using var _ = hub;
        var before = Tree(Source(hub));
        var stamps = Directory.EnumerateFiles(Source(hub), "*", SearchOption.AllDirectories).ToDictionary(f => f, File.GetLastWriteTimeUtc);

        await SyncAsync(client);

        Tree(Source(hub)).ShouldBe(before, ignoreOrder: true);
        Directory.EnumerateFiles(Source(hub), "*", SearchOption.AllDirectories).ToDictionary(f => f, File.GetLastWriteTimeUtc)
            .ShouldBe(stamps, ignoreOrder: true);
    }

    [Fact]
    public async Task Copying_updating_and_removing_write_only_below_the_target()
    {
        var (hub, client) = await OpenAsync("bleibt", "geht", "wechselt");
        await using var _ = hub;
        Dictionary<string, string> Outside() => Tree(hub.Options.HomeDir)
            .Where(file => !Path.GetFullPath(Path.Combine(hub.Options.HomeDir, file.Key))
                .StartsWith(Target(hub) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .ToDictionary(file => file.Key, file => file.Value);

        await SyncAsync(client);
        Directory.Delete(Path.Combine(Source(hub), "geht"), recursive: true);
        File.AppendAllText(Path.Combine(Source(hub), "wechselt", SkillRules.SkillFileName), "Neu.\n");
        var before = Outside();
        var report = await SyncAsync(client);

        report.Entries.Select(e => (e.Name, e.State)).ShouldBe([("bleibt", SkillState.Same), ("wechselt", SkillState.Same)]);
        Outside().ShouldBe(before, ignoreOrder: true);
        before.Keys.ShouldAllBe(file => file.StartsWith(".claude/skills/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_plan_that_no_longer_matches_writes_nothing()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;
        var shown = await client.SkillsStatusAsync(Cancel);
        Skill(hub, "zwei");

        var error = await FailsAsync(() => client.ApplySkillsAsync(shown.PlanId, null, null, Cancel));

        error.Code.ShouldBe(ErrorCodes.PlanStale);
        Directory.Exists(Target(hub)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_plan_shown_before_the_source_changed_a_file_no_longer_matches()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;
        var shown = await client.SkillsStatusAsync(Cancel);
        File.AppendAllText(Path.Combine(Source(hub), "eins", SkillRules.SkillFileName), "Noch ein Satz.\n");

        (await FailsAsync(() => client.ApplySkillsAsync(shown.PlanId, null, null, Cancel))).Code.ShouldBe(ErrorCodes.PlanStale);
        (await client.SkillsStatusAsync(Cancel)).PlanId.ShouldNotBe(shown.PlanId);
    }

    [Fact]
    public async Task Clients_hear_about_an_applied_plan()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;

        await SyncAsync(client);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(HubFixture.Limit);
        while (!hub.Notifications.All.Any(n => n.Method == Methods.SkillsChanged))
        {
            await Task.Delay(20, timeout.Token);
        }

        var heard = hub.Notifications.All.Last(n => n.Method == Methods.SkillsChanged).Params!.Value
            .Deserialize(ProtocolJson.Default.SkillReport)!;
        Stand(heard, "eins").ShouldBe((SkillState.Same, SkillAction.None));
    }

    [Fact]
    public async Task Only_the_named_skills_of_a_plan_are_written()
    {
        var (hub, client) = await OpenAsync("eins", "zwei");
        await using var _ = hub;

        var report = await SyncAsync(client, only: ["zwei"]);

        Stand(report, "eins").ShouldBe((SkillState.Missing, SkillAction.Copy));
        Stand(report, "zwei").ShouldBe((SkillState.Same, SkillAction.None));
        Directory.Exists(Path.Combine(Target(hub), "eins")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_name_the_report_does_not_know_is_refused_and_nothing_is_written()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;
        var shown = await client.SkillsStatusAsync(Cancel);

        var error = await FailsAsync(() => client.ApplySkillsAsync(shown.PlanId, ["gibtsnicht"], null, Cancel));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("only");
        Directory.Exists(Target(hub)).ShouldBeFalse();
    }

    // ---- Erneuern und Entfernen -------------------------------------------------------------------

    [Fact]
    public async Task A_changed_source_updates_the_laid_skill_and_drops_files_that_are_gone()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;
        Skill(hub, "beispiel", null, ("alt.txt", "weg"), ("bleibt.txt", "1"));
        await SyncAsync(client);
        File.Delete(Path.Combine(Source(hub), "beispiel", "alt.txt"));
        File.WriteAllText(Path.Combine(Source(hub), "beispiel", "bleibt.txt"), "2");
        File.WriteAllText(Path.Combine(Source(hub), "beispiel", "neu.txt"), "3");

        var shown = await client.SkillsStatusAsync(Cancel);
        var report = await client.ApplySkillsAsync(shown.PlanId, null, null, Cancel);

        Stand(shown, "beispiel").ShouldBe((SkillState.Changed, SkillAction.Update));
        Stand(report, "beispiel").ShouldBe((SkillState.Same, SkillAction.None));
        Tree(Path.Combine(Target(hub), "beispiel")).ShouldBe(Tree(Path.Combine(Source(hub), "beispiel")), ignoreOrder: true);
    }

    [Fact]
    public async Task A_skill_gone_from_the_source_is_removed_from_the_target_and_from_the_manifest()
    {
        var (hub, client) = await OpenAsync("bleibt", "geht");
        await using var _ = hub;
        await SyncAsync(client);
        Directory.Delete(Path.Combine(Source(hub), "geht"), recursive: true);

        var shown = await client.SkillsStatusAsync(Cancel);
        var report = await client.ApplySkillsAsync(shown.PlanId, null, null, Cancel);

        Stand(shown, "geht").ShouldBe((SkillState.Orphan, SkillAction.Remove));
        report.Entries.Select(e => e.Name).ShouldBe(["bleibt"]);
        Directory.Exists(Path.Combine(Target(hub), "geht")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(Target(hub), SkillRules.ManifestName)).ShouldNotContain("geht");
    }

    // ---- Konflikte --------------------------------------------------------------------------------

    [Fact]
    public async Task A_skill_changed_by_hand_in_the_target_is_left_alone_until_it_is_named()
    {
        var (hub, client) = await OpenAsync("beispiel");
        await using var _ = hub;
        await SyncAsync(client);
        var touched = Path.Combine(Target(hub), "beispiel", SkillRules.SkillFileName);
        File.AppendAllText(touched, "Von Hand.\n");

        var left = await SyncAsync(client);

        Stand(left, "beispiel").ShouldBe((SkillState.Touched, SkillAction.Conflict));
        File.ReadAllText(touched).ShouldEndWith("Von Hand.\n");

        var forced = await SyncAsync(client, force: ["beispiel"]);

        Stand(forced, "beispiel").ShouldBe((SkillState.Same, SkillAction.None));
        File.ReadAllText(touched).ShouldBe(Head("beispiel"));
    }

    [Fact]
    public async Task A_file_added_by_hand_to_a_laid_skill_makes_it_touched()
    {
        var (hub, client) = await OpenAsync("beispiel");
        await using var _ = hub;
        await SyncAsync(client);
        File.WriteAllText(Path.Combine(Target(hub), "beispiel", "eigen.txt"), "meins");

        Stand(await client.SkillsStatusAsync(Cancel), "beispiel").ShouldBe((SkillState.Touched, SkillAction.Conflict));
    }

    [Fact]
    public async Task A_folder_the_hub_did_not_lay_is_never_overwritten_not_even_when_named()
    {
        var (hub, client) = await OpenAsync("fremd", "neu");
        await using var _ = hub;
        Directory.CreateDirectory(Path.Combine(Target(hub), "fremd"));
        File.WriteAllText(Path.Combine(Target(hub), "fremd", SkillRules.SkillFileName), "anderer Inhalt");

        var report = await SyncAsync(client);
        var shown = await client.SkillsStatusAsync(Cancel);
        var error = await FailsAsync(() => client.ApplySkillsAsync(shown.PlanId, null, ["fremd"], Cancel));

        Stand(report, "fremd").ShouldBe((SkillState.Foreign, SkillAction.Conflict));
        Stand(report, "neu").ShouldBe((SkillState.Same, SkillAction.None));
        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("force");
        File.ReadAllText(Path.Combine(Target(hub), "fremd", SkillRules.SkillFileName)).ShouldBe("anderer Inhalt");
    }

    [Fact]
    public async Task What_lies_in_the_target_without_a_skill_of_that_name_is_neither_listed_nor_touched()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;
        Directory.CreateDirectory(Path.Combine(Target(hub), "unreal-rigging"));
        File.WriteAllText(Path.Combine(Target(hub), "unreal-rigging", SkillRules.SkillFileName), Head("unreal-rigging"));

        var report = await SyncAsync(client);

        report.Entries.Select(e => e.Name).ShouldBe(["eins"]);
        File.Exists(Path.Combine(Target(hub), "unreal-rigging", SkillRules.SkillFileName)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_touched_skill_gone_from_the_source_stays_until_it_is_named()
    {
        var (hub, client) = await OpenAsync("geht");
        await using var _ = hub;
        await SyncAsync(client);
        File.WriteAllText(Path.Combine(Target(hub), "geht", "eigen.txt"), "meins");
        Directory.Delete(Path.Combine(Source(hub), "geht"), recursive: true);

        var left = await SyncAsync(client);

        Stand(left, "geht").ShouldBe((SkillState.Touched, SkillAction.Conflict));
        File.Exists(Path.Combine(Target(hub), "geht", "eigen.txt")).ShouldBeTrue();

        var forced = await SyncAsync(client, force: ["geht"]);

        forced.Entries.ShouldBeEmpty();
        Directory.Exists(Path.Combine(Target(hub), "geht")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_unreadable_manifest_makes_everything_foreign_and_blocks_writing()
    {
        var (hub, client) = await OpenAsync("eins", "zwei");
        await using var _ = hub;
        await SyncAsync(client, only: ["eins"]);
        var manifest = Path.Combine(Target(hub), SkillRules.ManifestName);
        File.WriteAllText(manifest, "{ kaputt");

        var report = await client.SkillsStatusAsync(Cancel);
        var error = await FailsAsync(() => client.ApplySkillsAsync(report.PlanId, null, null, Cancel));

        report.Problem.ShouldNotBeNull().ShouldContain("nicht lesbar");
        Stand(report, "eins").ShouldBe((SkillState.Foreign, SkillAction.Conflict));
        error.Code.ShouldBe(ErrorCodes.SyncFailed);
        Directory.Exists(Path.Combine(Target(hub), "zwei")).ShouldBeFalse();
        File.ReadAllText(manifest).ShouldBe("{ kaputt");
    }

    [Fact]
    public async Task A_skill_that_cannot_be_swapped_keeps_its_old_state_and_the_rest_of_the_plan_runs()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Nur Windows hält einen Ordner fest, in dem eine Datei offen ist.");
        var (hub, client) = await OpenAsync("fest");
        await using var _ = hub;
        await SyncAsync(client);
        File.AppendAllText(Path.Combine(Source(hub), "fest", SkillRules.SkillFileName), "Neuer Satz.\n");
        Skill(hub, "frei");
        var held = Path.Combine(Target(hub), "fest", SkillRules.SkillFileName);

        SkillReport report;
        using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            report = await SyncAsync(client);
        }

        Entry(report, "fest").Problem.ShouldNotBeNull().ShouldStartWith("Nicht geschrieben");
        Stand(report, "fest").ShouldBe((SkillState.Changed, SkillAction.Update));
        File.ReadAllText(held).ShouldBe(Head("fest"));
        Stand(report, "frei").ShouldBe((SkillState.Same, SkillAction.None));
        Directory.EnumerateFileSystemEntries(Target(hub)).Select(Path.GetFileName)
            .ShouldBe(["fest", "frei", SkillRules.ManifestName], ignoreOrder: true);

        Stand(await SyncAsync(client), "fest").ShouldBe((SkillState.Same, SkillAction.None));
    }

    // ---- Taugt nicht ------------------------------------------------------------------------------

    [Fact]
    public async Task A_skill_without_head_is_invalid_and_never_laid()
    {
        var (hub, client) = await OpenAsync("gut");
        await using var _ = hub;
        Skill(hub, "kopflos", "# Nur Text\n");

        var report = await SyncAsync(client);

        Stand(report, "kopflos").ShouldBe((SkillState.Invalid, SkillAction.Conflict));
        Entry(report, "kopflos").Problem.ShouldNotBeNull().ShouldContain("keinen Kopf");
        Directory.Exists(Path.Combine(Target(hub), "kopflos")).ShouldBeFalse();
        Directory.Exists(Path.Combine(Target(hub), "gut")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_folder_name_that_is_no_skill_name_is_invalid_and_never_laid()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;
        Skill(hub, "Mein Skill");

        var report = await SyncAsync(client);

        Stand(report, "Mein Skill").ShouldBe((SkillState.Invalid, SkillAction.Conflict));
        Directory.Exists(Target(hub)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_skill_with_a_link_inside_is_invalid_and_the_link_is_not_followed()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;
        Skill(hub, "verweist");
        var outside = Directory.CreateDirectory(Path.Combine(hub.DataDir, "draussen")).FullName;
        File.WriteAllText(Path.Combine(outside, "geheim.txt"), "nicht für das Ziel");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(Source(hub), "verweist", "hinaus"), outside);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("Dieses Konto darf keine Verweise anlegen.");
        }

        var report = await SyncAsync(client);

        Stand(report, "verweist").ShouldBe((SkillState.Invalid, SkillAction.Conflict));
        Entry(report, "verweist").Problem.ShouldNotBeNull().ShouldContain("Verweis");
        Entry(report, "verweist").Files.ShouldBe(1);
        Directory.Exists(Target(hub)).ShouldBeFalse();
    }

    // ---- Ausnehmen --------------------------------------------------------------------------------

    [Fact]
    public async Task An_excluded_skill_is_not_laid_and_one_laid_earlier_is_removed()
    {
        var (hub, client) = await OpenAsync("eins", "zwei");
        await using var _ = hub;
        await SyncAsync(client, only: ["eins"]);

        var afterOne = await client.ExcludeSkillAsync("eins", true, Cancel);
        var afterTwo = await client.ExcludeSkillAsync("zwei", true, Cancel);
        var report = await SyncAsync(client);

        Stand(afterOne, "eins").ShouldBe((SkillState.Orphan, SkillAction.Remove));
        Entry(afterOne, "eins").Excluded.ShouldBeTrue();
        Entry(afterOne, "zwei").Excluded.ShouldBeFalse();
        Stand(afterTwo, "zwei").ShouldBe((SkillState.Excluded, SkillAction.None));
        Entry(afterTwo, "zwei").Excluded.ShouldBeTrue();
        Stand(report, "eins").ShouldBe((SkillState.Excluded, SkillAction.None));
        Directory.Exists(Path.Combine(Target(hub), "eins")).ShouldBeFalse();
        Directory.Exists(Path.Combine(Target(hub), "zwei")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_excluded_skill_can_be_taken_back_in()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;
        await client.ExcludeSkillAsync("eins", true, Cancel);

        var report = await client.ExcludeSkillAsync("eins", false, Cancel);

        Stand(report, "eins").ShouldBe((SkillState.Missing, SkillAction.Copy));
        Entry(report, "eins").Excluded.ShouldBeFalse();
    }

    [Fact]
    public async Task Exclusions_survive_a_restart_of_the_service()
    {
        var dataDir = Directory.CreateTempSubdirectory("tirnanog-test-").FullName;
        try
        {
            await using (var hub = new HubFixture(dataDir))
            {
                Directory.CreateDirectory(Source(hub));
                Skill(hub, "eins");
                await (await hub.ConnectAsync()).ExcludeSkillAsync("eins", true, Cancel);
            }

            await using (var again = new HubFixture(dataDir))
            {
                Stand(await (await again.ConnectAsync()).SkillsStatusAsync(Cancel), "eins")
                    .ShouldBe((SkillState.Excluded, SkillAction.None));
            }
        }
        finally
        {
            try
            {
                Directory.Delete(dataDir, recursive: true);
            }
            catch (IOException)
            {
                // SQLite gibt die Datei unter Windows manchmal erst nach dem Test frei.
            }
        }
    }

    [Fact]
    public async Task A_name_that_is_no_skill_name_cannot_be_excluded()
    {
        var (hub, client) = await OpenAsync();
        await using var _ = hub;

        var error = await FailsAsync(() => client.ExcludeSkillAsync("../draussen", true, Cancel));

        error.Code.ShouldBe(ErrorCodes.SyncInvalid);
        Field(error).ShouldBe("name");
    }

    // ---- Aufräumen --------------------------------------------------------------------------------

    [Fact]
    public async Task A_left_over_working_folder_of_an_earlier_run_is_not_a_skill_and_does_not_stop_the_next_run()
    {
        var (hub, client) = await OpenAsync("eins");
        await using var _ = hub;
        var leftOver = Path.Combine(Target(hub), SkillRules.StagingPrefix + "eins");
        Directory.CreateDirectory(leftOver);
        File.WriteAllText(Path.Combine(leftOver, "halb.txt"), "abgebrochen");

        var report = await SyncAsync(client);

        report.Entries.Select(e => e.Name).ShouldBe(["eins"]);
        Stand(report, "eins").ShouldBe((SkillState.Same, SkillAction.None));
        Directory.Exists(leftOver).ShouldBeFalse();
        Tree(Path.Combine(Target(hub), "eins")).Keys.ShouldBe([SkillRules.SkillFileName]);
    }
}
