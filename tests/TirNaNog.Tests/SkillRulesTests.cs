using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für SkillRules gegen Vertrag 0006 (Regeln 4, 5, 11 und 12). Ein Test prüft genau ein Verhalten, und
/// sein Name sagt, welches.
/// </summary>
public sealed class SkillRulesTests
{
    private const string Plain = "---\nname: beispiel\ndescription: Macht etwas.\n---\n\n# Beispiel\n\nTu das.\n";

    private static SkillScan Scan(
        string? skillFile = Plain, string? hash = "h1", int files = 1, long bytes = 100, long skillFileBytes = 60, bool hasLink = false) =>
        new(hash, files, bytes, skillFile, skillFileBytes, hasLink);

    // ---- Name -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("sign-binary", true)]
    [InlineData("a", true)]
    [InlineData("skill_2.1", true)]
    [InlineData("", false)]
    [InlineData(".versteckt", false)]
    [InlineData("Gross", false)]
    [InlineData("mit leer", false)]
    [InlineData("pfad/drin", false)]
    [InlineData("pfad\\drin", false)]
    [InlineData("..", false)]
    [InlineData("umlaut-ä", false)]
    public void Only_plain_lower_case_folder_names_are_skills(string name, bool valid)
    {
        SkillRules.ValidName(name).ShouldBe(valid);
    }

    [Fact]
    public void A_name_longer_than_64_characters_is_not_a_skill()
    {
        SkillRules.ValidName(new string('a', 64)).ShouldBeTrue();
        SkillRules.ValidName(new string('a', 65)).ShouldBeFalse();
        SkillRules.ValidName(null).ShouldBeFalse();
    }

    // ---- Kopf -------------------------------------------------------------------------------------

    [Fact]
    public void The_head_names_the_keys_between_the_two_lines_of_dashes()
    {
        var head = SkillRules.Head("---\r\nname: \"sign-binary\"\r\ndescription: Signiert.\r\nallowed-tools: Bash\r\n---\r\nText\r\n")!;

        head.Name.ShouldBe("sign-binary");
        head.Description.ShouldBe("Signiert.");
        head.Keys.ShouldBe(["name", "description", "allowed-tools"]);
    }

    [Fact]
    public void Indented_lines_and_comments_in_the_head_are_no_keys()
    {
        var head = SkillRules.Head("---\nname: x\ndescription: >\n  Erste Zeile: mit Doppelpunkt\n  zweite\n# hooks: nein\nmetadata:\n  model: y\n---\n")!;

        head.Keys.ShouldBe(["name", "description", "metadata"]);
        head.Description.ShouldBe(">");
    }

    [Theory]
    [InlineData("# Kein Kopf\n")]
    [InlineData("---\nname: x\ndescription: nie zu\n")]
    [InlineData("")]
    [InlineData(null)]
    public void Without_a_closed_head_there_is_none(string? text)
    {
        SkillRules.Head(text).ShouldBeNull();
    }

    [Fact]
    public void A_byte_order_mark_before_the_head_does_not_hide_it()
    {
        SkillRules.Head("﻿" + Plain).ShouldNotBeNull().Name.ShouldBe("beispiel");
    }

    // ---- Hinweise ---------------------------------------------------------------------------------

    [Fact]
    public void A_plain_skill_has_no_hints()
    {
        SkillRules.Hints(Plain).ShouldBeEmpty();
        SkillRules.Hints(null).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Frag mit AskUserQuestion nach.", SkillRules.HintTools)]
    [InlineData("Starte den Explore agent.", SkillRules.HintTools)]
    [InlineData("Lies ~/.claude/skills/x/sign.ps1.", SkillRules.HintPaths)]
    [InlineData(@"Starte %USERPROFILE%\.claude\skills\x\sign.ps1.", SkillRules.HintPaths)]
    [InlineData("Trag es in settings.json ein.", SkillRules.HintSettings)]
    [InlineData("Trag es in `settings.local.json` ein.", SkillRules.HintSettings)]
    [InlineData(@"Der Hook liegt in .claude\hooks.", SkillRules.HintSettings)]
    [InlineData("Danach `/konvergenz` aufrufen.", SkillRules.HintSlashCommands)]
    [InlineData("Am Ende /release", SkillRules.HintSlashCommands)]
    [InlineData("Vorher /compact.", SkillRules.HintSlashCommands)]
    [InlineData("Nimm mcp__whiskers__execute_command.", SkillRules.HintMcpToolNames)]
    public void What_only_claude_code_has_is_hinted_at(string body, string hint)
    {
        SkillRules.Hints(Plain + body + "\n", ["konvergenz", "release"]).ShouldBe([hint]);
    }

    [Theory]
    [InlineData("Die Seite /login und der Endpunkt /mcp antworten.")]
    [InlineData("signtool sign /fd SHA256 /sha1 ABC /tr http://example.com datei.exe")]
    [InlineData("Danach `/gibtsnicht` aufrufen.")]
    public void A_word_after_a_slash_that_names_no_skill_and_no_command_of_claude_code_is_no_slash_command(string body)
    {
        SkillRules.Hints(Plain + body + "\n", ["konvergenz", "release"]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Die Verbindung steht in appsettings.json.")]
    [InlineData("VS Code liest .vscode/settings.json.")]
    public void The_settings_file_of_something_else_is_no_hint(string body)
    {
        SkillRules.Hints(Plain + body + "\n").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Die Datei liegt unter /etc/hosts und /usr/local/bin.")]
    [InlineData("Siehe https://example.com/docs/skills und src/app/main.cs.")]
    [InlineData("Teile 1/2 und a/b.")]
    public void A_path_is_no_slash_command(string body)
    {
        SkillRules.Hints(Plain + body + "\n").ShouldBeEmpty();
    }

    [Fact]
    public void A_head_key_only_claude_code_knows_is_hinted_at()
    {
        SkillRules.Hints("---\nname: x\ndescription: y\nargument-hint: <pfad>\n---\nText\n").ShouldBe([SkillRules.HintFrontmatter]);
    }

    [Fact]
    public void Several_hints_come_in_a_fixed_order()
    {
        var text = Plain + "Nimm mcp__a__b, dann /review, lies ~/.claude/x und frag mit AskUserQuestion.\n";

        SkillRules.Hints(text, ["review"]).ShouldBe(
            [SkillRules.HintTools, SkillRules.HintPaths, SkillRules.HintSlashCommands, SkillRules.HintMcpToolNames]);
    }

    [Fact]
    public void Every_hint_has_words()
    {
        string[] hints =
        [
            SkillRules.HintTools, SkillRules.HintFrontmatter, SkillRules.HintPaths, SkillRules.HintSettings,
            SkillRules.HintSlashCommands, SkillRules.HintMcpToolNames,
        ];

        hints.ShouldAllBe(hint => SkillRules.Label(hint) != hint);
        hints.Select(SkillRules.Label).Distinct().Count().ShouldBe(hints.Length);
        SkillRules.Label("unbekannt").ShouldBe("unbekannt");
    }

    // ---- Taugt nicht ------------------------------------------------------------------------------

    [Fact]
    public void A_readable_skill_with_name_and_description_is_valid()
    {
        SkillRules.Invalid("beispiel", Scan()).ShouldBeNull();
    }

    [Fact]
    public void A_bad_folder_name_is_named_first()
    {
        SkillRules.Invalid("Mein Skill", Scan(hasLink: true)).ShouldNotBeNull().ShouldContain("Ordnername");
    }

    [Fact]
    public void A_skill_with_a_link_inside_is_invalid()
    {
        SkillRules.Invalid("beispiel", Scan(hasLink: true)).ShouldNotBeNull().ShouldContain("Verweis");
    }

    [Fact]
    public void A_skill_file_over_one_mebibyte_is_invalid()
    {
        SkillRules.Invalid("beispiel", Scan(skillFile: null, skillFileBytes: SkillRules.MaxSkillFileBytes + 1))
            .ShouldNotBeNull().ShouldContain("1 MiB");
        SkillRules.Invalid("beispiel", Scan(skillFileBytes: SkillRules.MaxSkillFileBytes)).ShouldBeNull();
    }

    [Fact]
    public void Too_many_files_or_too_many_bytes_make_a_skill_invalid()
    {
        SkillRules.Invalid("beispiel", Scan(files: SkillRules.MaxFiles + 1)).ShouldNotBeNull().ShouldContain("2000 Dateien");
        SkillRules.Invalid("beispiel", Scan(files: SkillRules.MaxFiles)).ShouldBeNull();
        SkillRules.Invalid("beispiel", Scan(bytes: SkillRules.MaxBytes + 1)).ShouldNotBeNull().ShouldContain("50 MiB");
        SkillRules.Invalid("beispiel", Scan(bytes: SkillRules.MaxBytes)).ShouldBeNull();
    }

    [Fact]
    public void A_folder_that_could_not_be_read_completely_is_invalid()
    {
        SkillRules.Invalid("beispiel", Scan(hash: null)).ShouldNotBeNull().ShouldContain("nicht ganz lesen");
    }

    [Theory]
    [InlineData("# Ohne Kopf\n", "keinen Kopf")]
    [InlineData("---\nname: x\n---\n", "description")]
    [InlineData("---\ndescription: y\n---\n", "name")]
    public void A_skill_file_without_head_name_or_description_is_invalid(string text, string reason)
    {
        SkillRules.Invalid("beispiel", Scan(skillFile: text)).ShouldNotBeNull().ShouldContain(reason);
    }

    // ---- Zustand und Aktion -----------------------------------------------------------------------

    [Fact]
    public void A_skill_only_in_the_source_is_copied()
    {
        SkillRules.Decide(source: "a", target: null, laid: null).ShouldBe((SkillState.Missing, SkillAction.Copy));
    }

    [Fact]
    public void A_skill_the_hub_laid_and_someone_deleted_is_copied_again()
    {
        SkillRules.Decide(source: "a", target: null, laid: "a").ShouldBe((SkillState.Missing, SkillAction.Copy));
    }

    [Fact]
    public void A_laid_skill_equal_to_the_source_needs_nothing()
    {
        SkillRules.Decide(source: "a", target: "a", laid: "a").ShouldBe((SkillState.Same, SkillAction.None));
    }

    [Fact]
    public void A_laid_skill_whose_source_changed_is_updated()
    {
        SkillRules.Decide(source: "b", target: "a", laid: "a").ShouldBe((SkillState.Changed, SkillAction.Update));
    }

    [Fact]
    public void A_laid_skill_changed_by_hand_in_the_target_is_a_conflict()
    {
        SkillRules.Decide(source: "a", target: "x", laid: "a").ShouldBe((SkillState.Touched, SkillAction.Conflict));
        SkillRules.Decide(source: "b", target: "x", laid: "a").ShouldBe((SkillState.Touched, SkillAction.Conflict));
    }

    [Fact]
    public void A_folder_in_the_target_the_hub_did_not_lay_is_foreign_even_when_it_is_equal()
    {
        SkillRules.Decide(source: "a", target: "x", laid: null).ShouldBe((SkillState.Foreign, SkillAction.Conflict));
        SkillRules.Decide(source: "a", target: "a", laid: null).ShouldBe((SkillState.Foreign, SkillAction.Conflict));
    }

    [Fact]
    public void A_laid_skill_gone_from_the_source_is_removed_but_only_untouched()
    {
        SkillRules.Decide(source: null, target: "a", laid: "a").ShouldBe((SkillState.Orphan, SkillAction.Remove));
        SkillRules.Decide(source: null, target: "x", laid: "a").ShouldBe((SkillState.Touched, SkillAction.Conflict));
    }

    [Fact]
    public void What_is_neither_in_the_source_nor_laid_by_the_hub_is_not_mentioned()
    {
        SkillRules.Decide(source: null, target: "x", laid: null).ShouldBeNull();
        SkillRules.Decide(source: null, target: null, laid: "a").ShouldBeNull();
    }

    [Fact]
    public void An_excluded_skill_is_left_alone_and_one_laid_earlier_is_removed()
    {
        SkillRules.Decide(source: "a", target: null, laid: null, excluded: true).ShouldBe((SkillState.Excluded, SkillAction.None));
        SkillRules.Decide(source: "a", target: "x", laid: null, excluded: true).ShouldBe((SkillState.Excluded, SkillAction.None));
        SkillRules.Decide(source: "a", target: "a", laid: "a", excluded: true).ShouldBe((SkillState.Orphan, SkillAction.Remove));
        SkillRules.Decide(source: "b", target: "x", laid: "a", excluded: true).ShouldBe((SkillState.Touched, SkillAction.Conflict));
    }

    [Fact]
    public void An_invalid_skill_is_never_laid()
    {
        SkillRules.Decide(source: "a", target: null, laid: null, invalid: true).ShouldBe((SkillState.Invalid, SkillAction.Conflict));
        SkillRules.Decide(source: "b", target: "a", laid: "a", invalid: true).ShouldBe((SkillState.Invalid, SkillAction.Conflict));
    }

    // ---- Prüfsummen -------------------------------------------------------------------------------

    [Fact]
    public void The_hash_of_a_skill_does_not_depend_on_order_or_on_the_path_separator()
    {
        var one = SkillRules.TreeHash([("SKILL.md", "1"), ("scripts/a.ps1", "2")]);
        var other = SkillRules.TreeHash([(@"scripts\a.ps1", "2"), ("SKILL.md", "1")]);

        other.ShouldBe(one);
        one.Length.ShouldBe(64);
    }

    [Fact]
    public void A_changed_file_a_renamed_file_and_a_new_file_each_change_the_hash()
    {
        var before = SkillRules.TreeHash([("SKILL.md", "1"), ("a.txt", "2")]);

        SkillRules.TreeHash([("SKILL.md", "1"), ("a.txt", "3")]).ShouldNotBe(before);
        SkillRules.TreeHash([("SKILL.md", "1"), ("b.txt", "2")]).ShouldNotBe(before);
        SkillRules.TreeHash([("SKILL.md", "1"), ("a.txt", "2"), ("c.txt", "")]).ShouldNotBe(before);
    }

    [Fact]
    public void The_plan_id_changes_with_the_action_and_with_either_side()
    {
        var plan = SkillRules.PlanId([("a", SkillAction.Copy, "s1", null), ("b", SkillAction.None, "s2", "s2")]);

        SkillRules.PlanId([("b", SkillAction.None, "s2", "s2"), ("a", SkillAction.Copy, "s1", null)]).ShouldBe(plan);
        SkillRules.PlanId([("a", SkillAction.Copy, "s9", null), ("b", SkillAction.None, "s2", "s2")]).ShouldNotBe(plan);
        SkillRules.PlanId([("a", SkillAction.Copy, "s1", "t"), ("b", SkillAction.None, "s2", "s2")]).ShouldNotBe(plan);
        SkillRules.PlanId([("a", SkillAction.Conflict, "s1", null), ("b", SkillAction.None, "s2", "s2")]).ShouldNotBe(plan);
        plan.Length.ShouldBe(16);
    }

    // ---- Worte ------------------------------------------------------------------------------------

    [Fact]
    public void Every_state_and_every_action_has_words()
    {
        Enum.GetValues<SkillState>().Select(SkillRules.Label).Distinct().Count().ShouldBe(Enum.GetValues<SkillState>().Length);
        Enum.GetValues<SkillAction>().Select(SkillRules.Label).Distinct().Count().ShouldBe(Enum.GetValues<SkillAction>().Length);
    }
}
