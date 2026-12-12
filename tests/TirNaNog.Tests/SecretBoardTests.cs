using TirNaNog.App.Model;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Texte und Regeln, mit denen die Oberfläche den Schlüsselspeicher zeigt (Vertrag 0009,
/// „Oberfläche"): der Stand am Feld „Schlüssel", die Zeile über der Liste der Quellen, der Dialog für das
/// Passwort und der Start eines Profils am geschlossenen Speicher. Passwörter entstehen zur Laufzeit.
/// </summary>
public sealed class SecretBoardTests
{
    private static readonly DateTimeOffset SetAt = new(2026, 12, 12, 11, 30, 0, TimeSpan.Zero);

    private static string Word() => "wort-" + Guid.NewGuid().ToString("N");

    private static ModelSource Source(
        SourceKeyOrigin key = SourceKeyOrigin.None, string? problem = null, string? variable = null, DateTimeOffset? setAt = null) =>
        new("mammut", SourceRules.CompatibleKind, "Mammut", "https://api.mammut.example", null, [], [SourceApis.OpenAiChat], true,
            SourceState.Unknown, null, null, false, [], null)
        {
            KeyVariable = variable,
            Key = key,
            KeyProblem = problem,
            KeySetAt = setAt,
            Scope = SourceScopes.Network,
        };

    private static Profile Profile(string? reason) =>
        new("mammut-claude", "Claude über Mammut", "claude", Billing.Remote, reason is null, reason) { SourceId = "mammut", Model = "qwen" };

    // ---- Der Stand am Feld „Schlüssel" --------------------------------------------------------------

    [Fact]
    public void The_state_of_a_key_reads_as_the_contract_names_it()
    {
        SecretText.KeyState(Source(SourceKeyOrigin.Store, setAt: SetAt), TimeZoneInfo.Utc).ShouldBe("gespeichert am 12.12.2026");
        SecretText.KeyState(Source(SourceKeyOrigin.Variable, variable: "MAMMOUTH_API_KEY")).ShouldBe("aus der Variable MAMMOUTH_API_KEY");
        SecretText.KeyState(Source(SourceKeyOrigin.Store, SecretRules.LockedProblem, setAt: SetAt)).ShouldBe("Speicher ist zu");
        SecretText.KeyState(Source(SourceKeyOrigin.Store, SecretRules.UnreadableProblem, setAt: SetAt)).ShouldBe("nicht lesbar – neu eintragen");
        SecretText.KeyState(Source()).ShouldBe("kein Schlüssel");

        // Eine Quelle, die gerade erst eingetragen wird, hat noch keinen.
        SecretText.KeyState(null).ShouldBe("kein Schlüssel");
    }

    [Fact]
    public void The_date_of_a_stored_key_is_the_day_on_this_machine()
    {
        var lateInUtc = new DateTimeOffset(2026, 12, 12, 23, 30, 0, TimeSpan.Zero);
        var berlin = TimeZoneInfo.CreateCustomTimeZone("probe", TimeSpan.FromHours(1), "probe", "probe");

        SecretText.KeyState(Source(SourceKeyOrigin.Store, setAt: lateInUtc), berlin).ShouldBe("gespeichert am 13.12.2026");
        SecretText.KeyState(Source(SourceKeyOrigin.Store)).ShouldBe("gespeichert");
    }

    [Fact]
    public void A_named_variable_the_service_does_not_see_is_said_at_the_state()
    {
        var missing = Source(SourceKeyOrigin.Variable, SecretRules.VariableMissing("MAMMOUTH_API_KEY"), "MAMMOUTH_API_KEY");

        SecretText.KeyState(missing).ShouldBe("aus der Variable MAMMOUTH_API_KEY – sie ist nicht gesetzt");
    }

    [Fact]
    public void In_the_dialog_the_state_says_what_the_dialog_is_about_to_change()
    {
        var stored = Source(SourceKeyOrigin.Store, setAt: SetAt);

        SecretText.DialogKeyState(stored, entered: false, clear: false, TimeZoneInfo.Utc).ShouldBe("gespeichert am 12.12.2026");
        SecretText.DialogKeyState(stored, entered: false, clear: true).ShouldBe("wird beim Übernehmen entfernt");
        SecretText.DialogKeyState(stored, entered: true, clear: false).ShouldBe("der eingegebene ersetzt den gespeicherten");

        // Ein neu eingegebener Schlüssel geht vor „entfernen".
        SecretText.DialogKeyState(stored, entered: true, clear: true).ShouldBe("der eingegebene ersetzt den gespeicherten");
        SecretText.DialogKeyState(null, entered: true, clear: false).ShouldBe("der eingegebene wird gespeichert");
        SecretText.DialogKeyState(null, entered: false, clear: false).ShouldBe("kein Schlüssel");
    }

    [Fact]
    public void The_caption_says_that_an_empty_field_keeps_a_stored_key()
    {
        SecretText.KeyCaption(Source(SourceKeyOrigin.Store, setAt: SetAt)).ShouldBe("Schlüssel (leer lässt den gespeicherten, wie er ist)");
        SecretText.KeyCaption(Source(SourceKeyOrigin.Variable, variable: "MAMMOUTH_API_KEY")).ShouldBe("Schlüssel (freiwillig)");
        SecretText.KeyCaption(null).ShouldBe("Schlüssel (freiwillig)");
    }

    [Fact]
    public void Only_a_stored_key_can_be_removed_readable_or_not()
    {
        SecretText.HasStoredKey(Source(SourceKeyOrigin.Store)).ShouldBeTrue();
        SecretText.HasStoredKey(Source(SourceKeyOrigin.Store, SecretRules.LockedProblem)).ShouldBeTrue();
        SecretText.HasStoredKey(Source(SourceKeyOrigin.Store, SecretRules.UnreadableProblem)).ShouldBeTrue();
        SecretText.HasStoredKey(Source(SourceKeyOrigin.Variable, variable: "MAMMOUTH_API_KEY")).ShouldBeFalse();
        SecretText.HasStoredKey(Source()).ShouldBeFalse();
        SecretText.HasStoredKey(null).ShouldBeFalse();
    }

    [Fact]
    public void An_empty_key_field_changes_nothing_and_a_wrong_key_says_why_without_repeating_it()
    {
        var broken = "wert-" + Guid.NewGuid().ToString("N") + "\nzweite-zeile";

        SecretText.KeyProblem(null).ShouldBeNull();
        SecretText.KeyProblem(string.Empty).ShouldBeNull();
        SecretText.KeyProblem("  wert-" + Guid.NewGuid().ToString("N") + "\r\n").ShouldBeNull();
        SecretText.KeyProblem("   ").ShouldBe("Der Schlüssel ist leer.");
        SecretText.KeyProblem(broken).ShouldNotBeNull().ShouldNotContain("zweite-zeile");
        SecretText.KeyProblem(new string('x', SecretRules.MaxKeyLength + 1)).ShouldNotBeNull().ShouldContain("4096");
        SourceKeyEdit.None.ShouldBe(new SourceKeyEdit(null, Clear: false));
    }

    // ---- Die Zeile über der Liste der Quellen -------------------------------------------------------

    [Fact]
    public void Without_a_store_there_is_no_line_above_the_sources()
    {
        SecretText.Band(null).ShouldBeNull();
        SecretText.Band(new SecretStoreStatus(SecretStoreState.None, 0)).ShouldBeNull();
    }

    [Fact]
    public void A_locked_store_says_so_and_an_open_one_says_how_long_it_stays_open()
    {
        var locked = SecretText.Band(new SecretStoreStatus(SecretStoreState.Locked, 2)).ShouldNotBeNull();
        var empty = SecretText.Band(new SecretStoreStatus(SecretStoreState.Locked, 0)).ShouldNotBeNull();
        var open = SecretText.Band(new SecretStoreStatus(SecretStoreState.Open, 1)).ShouldNotBeNull();

        locked.Title.ShouldBe("Der Schlüsselspeicher ist zu");
        locked.Locked.ShouldBeTrue();
        locked.Detail.ShouldStartWith("2 Schlüssel darin.");
        locked.Spoken.ShouldStartWith("Der Schlüsselspeicher ist zu, 2 Schlüssel");
        empty.Detail.ShouldStartWith("Er ist leer");
        open.Title.ShouldBe("Schlüsselspeicher offen");
        open.Locked.ShouldBeFalse();
        open.Detail.ShouldBe("1 Schlüssel darin. Er bleibt offen, bis du ihn zuschließt oder der Dienst endet.");
        SecretText.KeyCount(0).ShouldBe("kein Schlüssel");
    }

    // ---- Der Start eines Profils am geschlossenen Speicher ------------------------------------------

    [Fact]
    public void A_profile_at_the_locked_store_can_be_started_and_asks_for_the_password()
    {
        var locked = Profile(SecretRules.LockedProblem + " Schließe ihn auf: dort liegt der Schlüssel der Quelle Mammut.");
        var unreadable = Profile(SecretRules.UnreadableProblem);
        var ready = Profile(null);

        SecretText.WaitsForUnlock(locked).ShouldBeTrue();
        SecretText.CanStart(locked).ShouldBeTrue();
        SecretText.WaitsForUnlock(unreadable).ShouldBeFalse();
        SecretText.CanStart(unreadable).ShouldBeFalse();
        SecretText.WaitsForUnlock(ready).ShouldBeFalse();
        SecretText.CanStart(ready).ShouldBeTrue();
    }

    [Fact]
    public void The_profile_view_keeps_the_start_open_at_a_locked_store_and_does_not_call_it_unstartable()
    {
        var locked = Profile(SecretRules.LockedProblem + " Schließe ihn auf: dort liegt der Schlüssel der Quelle Mammut.");
        var unreadable = Profile(SecretRules.UnreadableProblem);

        var actions = ProfileText.Actions(locked, []);
        var blocked = ProfileText.Actions(unreadable, []);

        actions.CanStart.ShouldBeTrue();
        actions.StartBlock.ShouldBeNull();

        // Kurz genug für die Zeile in der Liste der Profile (am Fenster gemessen: gut 44 Zeichen).
        ProfileText.ListLine(locked, null, null).ShouldBe("Schlüsselspeicher zu: Passwort beim Start");
        SecretText.StartAsks.Length.ShouldBeLessThanOrEqualTo(44);
        blocked.CanStart.ShouldBeFalse();
        blocked.StartBlock.ShouldBe(SecretRules.UnreadableProblem);
        ProfileText.ListLine(unreadable, null, null).ShouldStartWith("nicht startbar: ");
    }

    // ---- Der Dialog für das Passwort ----------------------------------------------------------------

    [Fact]
    public void Each_dialog_has_its_title_its_button_and_the_sentence_of_the_contract()
    {
        SecretText.PromptTitle(SecretPrompt.Create).ShouldBe("Passwort für den Schlüsselspeicher");
        SecretText.PromptTitle(SecretPrompt.Unlock).ShouldBe("Aufschließen");
        SecretText.PromptTitle(SecretPrompt.Change).ShouldBe("Passwort ändern");
        SecretText.PromptAction(SecretPrompt.Unlock).ShouldBe("Aufschließen");
        SecretText.PromptNote(SecretPrompt.Create)
            .ShouldBe("Dieses Passwort kann niemand zurückholen. Ist es weg, trägst du die Schlüssel neu ein.");
        SecretText.PromptNote(SecretPrompt.Change).ShouldBe(SecretText.PasswordNote);
        SecretText.PromptNote(SecretPrompt.Unlock).ShouldContain("tirnanog secrets reset");
        SecretText.PromptIntro(SecretPrompt.Unlock, "Das Profil Claude über Mammut braucht einen gespeicherten Schlüssel.")
            .ShouldStartWith("Das Profil Claude über Mammut braucht einen gespeicherten Schlüssel. Der Schlüsselspeicher ist");
        SecretText.StoredNote.ShouldBe(
            "Der Schlüssel liegt verschlüsselt im Datenordner. Eine Sitzung über diese Quelle bekommt ihn; die CLI und was sie startet, können ihn lesen.");
    }

    [Fact]
    public void Unlocking_needs_only_some_password_and_never_complains_before_the_service_does()
    {
        var word = Word();

        SecretText.PromptReady(SecretPrompt.Unlock, string.Empty, string.Empty, string.Empty).ShouldBeFalse();
        SecretText.PromptReady(SecretPrompt.Unlock, string.Empty, "x", string.Empty).ShouldBeTrue();
        SecretText.PromptProblem(SecretPrompt.Unlock, "x", string.Empty).ShouldBeNull();
        SecretText.PromptReady(SecretPrompt.Unlock, string.Empty, word, string.Empty).ShouldBeTrue();
    }

    [Fact]
    public void A_new_password_needs_its_form_and_the_same_entry_twice()
    {
        var word = Word();
        var other = Word();
        var tooShort = Guid.NewGuid().ToString("N")[..8];

        SecretText.PromptReady(SecretPrompt.Create, string.Empty, word, word).ShouldBeTrue();
        SecretText.PromptReady(SecretPrompt.Create, string.Empty, word, other).ShouldBeFalse();
        SecretText.PromptReady(SecretPrompt.Create, string.Empty, word, string.Empty).ShouldBeFalse();
        SecretText.PromptReady(SecretPrompt.Create, string.Empty, tooShort, tooShort).ShouldBeFalse();

        // Wer noch tippt, wird nicht gemahnt; erst mit der Wiederholung steht der Grund da.
        SecretText.PromptProblem(SecretPrompt.Create, tooShort, string.Empty).ShouldBeNull();
        SecretText.PromptProblem(SecretPrompt.Create, tooShort, tooShort).ShouldBe(SecretRules.PasswordProblem(tooShort));
        SecretText.PromptProblem(SecretPrompt.Create, word, other).ShouldBe("Die beiden Eingaben stimmen nicht überein.");
        SecretText.PromptProblem(SecretPrompt.Create, word, word).ShouldBeNull();
    }

    [Fact]
    public void Changing_the_password_also_needs_the_current_one()
    {
        var word = Word();

        SecretText.PromptReady(SecretPrompt.Change, string.Empty, word, word).ShouldBeFalse();
        SecretText.PromptReady(SecretPrompt.Change, Word(), word, word).ShouldBeTrue();
        SecretText.PromptReady(SecretPrompt.Change, Word(), word, Word()).ShouldBeFalse();
    }
}
