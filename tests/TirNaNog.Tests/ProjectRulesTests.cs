using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Regeln zu Projekten und Worktrees ohne Ein- und Ausgabe (Vertrag 0004, Regeln 2 und 7):
/// Kennungen, Zuordnung von Ordnern, Namen von Worktrees und Zweigen.
/// </summary>
public sealed class ProjectRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("TirNaNog", "tirnanog")]
    [InlineData("Mein Projekt", "mein-projekt")]
    [InlineData("  Über_Größe  2.0 ", "uber-gro-e-2-0")]
    [InlineData("a--b__c", "a-b-c")]
    [InlineData("---", "projekt")]
    [InlineData("", "projekt")]
    public void The_id_of_a_project_is_its_name_in_lower_case_letters_digits_and_dashes(string name, string expected)
    {
        ProjectRules.Slug(name).ShouldBe(expected);
    }

    [Fact]
    public void A_long_name_is_cut_to_forty_characters_without_a_dash_at_the_end()
    {
        var slug = ProjectRules.Slug(new string('a', 39) + " bcd");

        slug.ShouldBe(new string('a', 39));
    }

    [Fact]
    public void A_taken_id_gets_the_next_free_number()
    {
        ProjectRules.Unique("hub", []).ShouldBe("hub");
        ProjectRules.Unique("hub", ["hub"]).ShouldBe("hub-2");
        ProjectRules.Unique("hub", ["hub", "hub-2", "hub-3"]).ShouldBe("hub-4");
    }

    [Theory]
    [InlineData(@"X:\Code\Hub", @"X:\Code\Hub", true)]
    [InlineData(@"X:\Code\Hub", @"X:\Code\Hub\src\Kern", true)]
    [InlineData(@"X:\Code\Hub\", @"x:/code/hub/src", true)]
    [InlineData(@"X:\Code\Hub", @"X:\Code\Hub2", false)]
    [InlineData(@"X:\Code\Hub", @"X:\Code\Hub.worktrees\a", false)]
    [InlineData(@"X:\Code\Hub", @"X:\Code", false)]
    [InlineData("/home/a/hub", "/home/a/hub/src", true)]
    public void A_folder_contains_itself_and_what_lies_below_it(string folder, string path, bool expected)
    {
        ProjectRules.Contains(folder, path).ShouldBe(expected);
    }

    [Fact]
    public void Git_writes_slashes_and_windows_writes_backslashes_for_the_same_folder()
    {
        ProjectRules.SamePath(@"X:\Code\Hub.worktrees\a", "X:/Code/Hub.worktrees/a").ShouldBeTrue();
        ProjectRules.SamePath(@"X:\Code\Hub", @"X:\Code\Hub2").ShouldBeFalse();
    }

    [Fact]
    public void The_name_of_a_worktree_is_what_the_user_names()
    {
        WorktreeNames.Choose("Profil-Pflege", "Titel der Sitzung", Now, "01JE0000000000ABCDEFGHJKMN")
            .ShouldBe("profil-pflege");
    }

    [Fact]
    public void Without_a_name_the_title_of_the_session_names_the_worktree()
    {
        WorktreeNames.Choose(null, "Quellen anzeigen!", Now, "01JE0000000000ABCDEFGHJKMN").ShouldBe("quellen-anzeigen");
        WorktreeNames.Choose("   ", "Quellen anzeigen!", Now, "01JE0000000000ABCDEFGHJKMN").ShouldBe("quellen-anzeigen");
    }

    [Fact]
    public void Without_name_and_title_the_worktree_is_named_after_date_and_session()
    {
        WorktreeNames.Choose(null, null, Now, "01JE0000000000ABCDEFGHJKMN").ShouldBe("20261209-jkmn");
        WorktreeNames.Choose("!!!", "???", Now, "01JE0000000000ABCDEFGHJKMN").ShouldBe("20261209-jkmn");
    }

    [Fact]
    public void A_name_is_never_longer_than_forty_characters()
    {
        WorktreeNames.Choose(new string('x', 80), null, Now, "01JE0000000000ABCDEFGHJKMN").Length
            .ShouldBe(WorktreeNames.MaxLength);
    }

    [Fact]
    public void Every_branch_of_the_hub_starts_with_its_prefix()
    {
        WorktreeNames.Branch("profil-pflege").ShouldBe("tnn/profil-pflege");
    }

    [Theory]
    [InlineData("main", true)]
    [InlineData("feature/ein-zweig", true)]
    [InlineData("2ee09f6", true)]
    [InlineData("v0.1.0", true)]
    [InlineData("", false)]
    [InlineData("-b", false)]
    [InlineData("--force", false)]
    [InlineData("main andere", false)]
    [InlineData("main..andere", false)]
    [InlineData("HEAD~1", false)]
    [InlineData("a:b", false)]
    public void A_base_is_a_plain_branch_tag_or_commit_and_never_reads_as_a_switch(string value, bool expected)
    {
        WorktreeNames.IsSafeBase(value).ShouldBe(expected);
    }
}
