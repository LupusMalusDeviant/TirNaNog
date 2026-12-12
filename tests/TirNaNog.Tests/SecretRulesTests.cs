using System.Text.Json;
using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für die Regeln des Schlüsselspeichers im Kern, gegen Vertrag 0009: Form von Schlüssel und Passwort,
/// Vorrang, Wartezeit nach Fehlversuchen und der feste Name. Hier wird nichts gespeichert und nichts
/// verschlüsselt. Die Werte sind erfunden und entstehen zur Laufzeit; keiner sieht aus wie der Schlüssel
/// eines Anbieters.
/// </summary>
public sealed class SecretRulesTests
{
    /// <summary>Ein erfundener Wert der gewünschten Länge.</summary>
    private static string Text(int length, char letter = 'a') => new(letter, length);

    [Fact]
    public void A_key_loses_the_white_space_around_it()
    {
        var value = "blaubeer-" + Guid.NewGuid().ToString("N");

        SecretRules.NormalizeKey("  " + value + "\r\n", out var problem).ShouldBe(value);
        problem.ShouldBeNull();
    }

    [Fact]
    public void A_key_keeps_a_space_in_the_middle()
    {
        var value = Text(8) + " " + Text(8, 'b');

        SecretRules.NormalizeKey(value, out var problem).ShouldBe(value);
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n")]
    public void An_empty_key_is_refused(string? key)
    {
        SecretRules.NormalizeKey(key, out var problem).ShouldBeNull();
        problem.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_key_has_at_most_4096_characters()
    {
        SecretRules.MaxKeyLength.ShouldBe(4096);

        SecretRules.NormalizeKey(Text(SecretRules.MaxKeyLength), out var fits).ShouldNotBeNull();
        fits.ShouldBeNull();

        SecretRules.NormalizeKey(Text(SecretRules.MaxKeyLength + 1), out var tooLong).ShouldBeNull();
        tooLong.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData('\n')]
    [InlineData('\t')]
    [InlineData('\0')]
    [InlineData('\u001b')]
    public void A_key_with_a_control_character_in_the_middle_is_refused(char control)
    {
        SecretRules.NormalizeKey(Text(6) + control + Text(6), out var problem).ShouldBeNull();
        problem.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void No_reason_names_the_key()
    {
        var marker = Guid.NewGuid().ToString("N");

        SecretRules.NormalizeKey(marker + "\n" + marker, out var control);
        SecretRules.NormalizeKey(marker + Text(SecretRules.MaxKeyLength), out var tooLong);

        control.ShouldNotBeNull().ShouldNotContain(marker);
        tooLong.ShouldNotBeNull().ShouldNotContain(marker);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(40)]
    [InlineData(256)]
    public void A_password_has_12_to_256_characters(int length)
    {
        SecretRules.PasswordProblem(Text(length)).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(257)]
    public void A_password_that_is_too_short_or_too_long_is_refused(int length)
    {
        SecretRules.PasswordProblem(Text(length)).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_missing_password_is_refused()
    {
        SecretRules.PasswordProblem(null).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void White_space_at_the_ends_of_a_password_counts()
    {
        SecretRules.PasswordProblem(Text(10)).ShouldNotBeNull();
        SecretRules.PasswordProblem(" " + Text(10) + " ").ShouldBeNull();
    }

    [Theory]
    [InlineData('\n')]
    [InlineData('\t')]
    [InlineData('\0')]
    public void A_password_with_a_control_character_is_refused(char control)
    {
        SecretRules.PasswordProblem(Text(8) + control + Text(8)).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void No_reason_names_the_password()
    {
        var marker = Guid.NewGuid().ToString("N");

        SecretRules.PasswordProblem(marker[..8]).ShouldNotBeNull().ShouldNotContain(marker[..8]);
        SecretRules.PasswordProblem(marker + "\n").ShouldNotBeNull().ShouldNotContain(marker);
        SecretRules.PasswordProblem(marker + Text(SecretRules.MaxPasswordLength)).ShouldNotBeNull().ShouldNotContain(marker);
    }

    [Fact]
    public void A_stored_key_goes_before_the_variable()
    {
        SecretRules.Origin(stored: true, keyVariable: "MAMMUT_KEY").ShouldBe(SourceKeyOrigin.Store);
        SecretRules.Origin(stored: true, keyVariable: null).ShouldBe(SourceKeyOrigin.Store);
    }

    [Fact]
    public void Without_a_stored_key_the_variable_counts()
    {
        SecretRules.Origin(stored: false, keyVariable: "MAMMUT_KEY").ShouldBe(SourceKeyOrigin.Variable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_stored_key_and_a_variable_the_source_has_no_key(string? keyVariable)
    {
        SecretRules.Origin(stored: false, keyVariable).ShouldBe(SourceKeyOrigin.None);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void The_first_five_wrong_passwords_cost_no_wait(int failedAttempts)
    {
        SecretRules.FreeAttempts.ShouldBe(5);
        SecretRules.DelayAfter(failedAttempts).ShouldBe(TimeSpan.Zero);
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(7, 4)]
    [InlineData(8, 8)]
    [InlineData(9, 16)]
    [InlineData(10, 32)]
    public void After_five_wrong_passwords_the_wait_doubles_from_one_second(int failedAttempts, int seconds)
    {
        SecretRules.DelayAfter(failedAttempts).ShouldBe(TimeSpan.FromSeconds(seconds));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(500)]
    [InlineData(int.MaxValue)]
    public void The_wait_never_exceeds_one_minute(int failedAttempts)
    {
        SecretRules.MaxDelay.ShouldBe(TimeSpan.FromMinutes(1));
        SecretRules.DelayAfter(failedAttempts).ShouldBe(SecretRules.MaxDelay);
    }

    [Fact]
    public void The_fixed_name_belongs_to_the_hub_and_cannot_be_the_variable_of_a_source()
    {
        SecretRules.SourceKeyVariable.ShouldBe("TIRNANOG_SOURCE_KEY");
        SourceRules.KeyVariableProblem(SecretRules.SourceKeyVariable).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Only_a_reason_that_starts_with_the_locked_store_waits_for_the_password()
    {
        SecretRules.WaitsForUnlock(SecretRules.LockedProblem).ShouldBeTrue();
        SecretRules.WaitsForUnlock(SecretRules.LockedProblem + " Schließe ihn auf: dort liegt der Schlüssel der Quelle Mammut.").ShouldBeTrue();
        SecretRules.WaitsForUnlock(SecretRules.UnreadableProblem).ShouldBeFalse();
        SecretRules.WaitsForUnlock("Die Quelle Mammut läuft nicht.").ShouldBeFalse();
        SecretRules.WaitsForUnlock(null).ShouldBeFalse();
    }

    [Theory]
    [InlineData(SourceKeyOrigin.None, "none")]
    [InlineData(SourceKeyOrigin.Variable, "variable")]
    [InlineData(SourceKeyOrigin.Store, "store")]
    public void The_origin_of_a_key_has_its_name_in_the_protocol(SourceKeyOrigin origin, string name)
    {
        JsonSerializer.Serialize(origin).ShouldBe($"\"{name}\"");
    }

    [Theory]
    [InlineData(SecretStoreState.None, "none")]
    [InlineData(SecretStoreState.Locked, "locked")]
    [InlineData(SecretStoreState.Open, "open")]
    public void The_state_of_the_store_has_its_name_in_the_protocol(SecretStoreState state, string name)
    {
        JsonSerializer.Serialize(state).ShouldBe($"\"{name}\"");
    }
}
