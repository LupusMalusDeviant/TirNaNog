using System.IO.Pipes;
using TirNaNog.Protocol;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dazu, dass die Pipes des Dienstes nur Clients von diesem Rechner annehmen (Vertrag 0002, Nachtrag
/// vom 2026-12-12). Der Weg über das Netz ist hier der eigene Rechner unter seiner Netzadresse:
/// <c>\\127.0.0.1\pipe\name</c> läuft über den Dateidienst von Windows, und der Dienst sieht den Client als
/// entfernt. Ein Test prüft genau ein Verhalten, und sein Name sagt, welches.
/// </summary>
public sealed class LocalPipeTests
{
    private const string OverTheNetwork = "127.0.0.1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task ConnectAsync(string server, string pipeName)
    {
        await using var client = new NamedPipeClientStream(server, pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TimeSpan.FromSeconds(5), Cancel);
    }

    /// <summary>
    /// Stellt fest, ob der Weg über das Netz auf diesem Rechner überhaupt offen ist: eine Pipe, wie die
    /// Laufzeit sie mit CurrentUserOnly anlegt, muss darüber erreichbar sein. Sonst sagt eine Abweisung
    /// nichts, und der Test wird übersprungen statt grundlos grün.
    /// </summary>
    private static async Task RequireNetworkPathAsync()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Den Weg über das Netz zu einer Pipe gibt es so nur unter Windows.");
        var name = "tirnanog-test-" + Guid.NewGuid().ToString("N");
        await using var control = new NamedPipeServerStream(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var reason = "Der Weg über das Netz ist auf diesem Rechner zu (kein Dateidienst?): ";
        try
        {
            await ConnectAsync(OverTheNetwork, name);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Assert.Skip(reason + e.GetType().Name);
        }
    }

    [Fact]
    public async Task The_control_pipe_refuses_a_client_that_comes_over_the_network()
    {
        await RequireNetworkPathAsync();
        await using var hub = new HubFixture();

        await Should.ThrowAsync<UnauthorizedAccessException>(() => ConnectAsync(OverTheNetwork, hub.Options.PipeName));

        // Derselbe Nutzer auf diesem Rechner kommt weiter hinein, auch nach der Abweisung.
        var client = await hub.ConnectAsync();
        client.Hub.Pid.ShouldBe(Environment.ProcessId);
    }

    [Fact]
    public async Task The_data_pipe_of_a_terminal_refuses_a_client_that_comes_over_the_network()
    {
        await RequireNetworkPathAsync();
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);

        await Should.ThrowAsync<UnauthorizedAccessException>(() => ConnectAsync(OverTheNetwork, attached.DataPipe));

        // Die eine Instanz des Datenkanals ist danach noch frei für den, dem sie gehört.
        await using var data = await HubClient.OpenDataPipeAsync(attached.DataPipe, HubFixture.Limit, Cancel);
        data.CanWrite.ShouldBeTrue();
    }

    [Fact]
    public async Task The_control_pipe_belongs_to_the_user_and_admits_nobody_else()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Besitzer und Zugriffsregeln einer Pipe gibt es so nur unter Windows.");
        await using var hub = new HubFixture();
        await using var raw = new NamedPipeClientStream(".", hub.Options.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await raw.ConnectAsync(HubFixture.Limit, Cancel);

        if (OperatingSystem.IsWindows())
        {
            OnlyTheUser(raw);
        }
    }

    [Fact]
    public async Task The_data_pipe_of_a_terminal_belongs_to_the_user_and_admits_nobody_else()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Besitzer und Zugriffsregeln einer Pipe gibt es so nur unter Windows.");
        await using var hub = new HubFixture();
        var client = await hub.ConnectAsync();
        var session = await hub.CreateAsync(client);
        var attached = await client.AttachAsync(session.Id, 80, 24, Cancel);
        await using var raw = new NamedPipeClientStream(".", attached.DataPipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await raw.ConnectAsync(HubFixture.Limit, Cancel);

        if (OperatingSystem.IsWindows())
        {
            OnlyTheUser(raw);
        }
    }

    [Fact]
    public async Task The_client_refuses_a_pipe_that_does_not_belong_to_the_user()
    {
        // Eine Pipe mit den Vorgaben von Windows gehört nur dann nicht dem Nutzer, wenn der Prozess mit
        // erhöhten Rechten läuft (dann der Gruppe der Administratoren), etwa in der CI. Sonst lässt sich
        // der Fall ohne ein zweites Konto nicht nachstellen.
        Assert.SkipUnless(
            OperatingSystem.IsWindows() && TestPipes.OwnerIsNotTheUser(),
            "Ohne erhöhte Rechte gehört jede eigene Pipe dem Nutzer; der fremde Besitzer lässt sich nicht nachstellen.");
        var name = "tirnanog-test-" + Guid.NewGuid().ToString("N");
        await using var foreign = new NamedPipeServerStream(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        var refused = await Should.ThrowAsync<UnauthorizedAccessException>(
            () => HubClient.OpenDataPipeAsync(name, HubFixture.Limit, Cancel));

        refused.Message.ShouldContain("gehört nicht dem angemeldeten Nutzer");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void OnlyTheUser(NamedPipeClientStream connected)
    {
        var user = TestPipes.CurrentUser();
        var (owner, rules) = TestPipes.SecurityOf(connected);

        owner.ShouldBe(user);
        var rule = rules.ShouldHaveSingleItem();
        rule.IdentityReference.ShouldBe(user);
        rule.AccessControlType.ShouldBe(System.Security.AccessControl.AccessControlType.Allow);
    }
}
