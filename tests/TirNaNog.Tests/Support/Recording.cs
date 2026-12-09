using System.Text.Json;
using TirNaNog.Adapters;
using TirNaNog.Core;

namespace TirNaNog.Tests.Support;

/// <summary>Ein Signal aus einer Aufzeichnung und der Weg, auf dem es kam.</summary>
public sealed record Recorded(string Way, Signal Signal);

/// <summary>
/// Liest Signalfolgen aus <c>Signale\&lt;cli&gt;\&lt;name&gt;.jsonl</c> – dasselbe Format, das der Dienst mit
/// TIRNANOG_RECORD_SIGNALS schreibt – und spielt sie durch Adapter und Zustandsautomat.
/// </summary>
public static class Recording
{
    public static IReadOnlyList<Recorded> Load(string cli, string name)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Signale", cli, name + ".jsonl");
        var signals = new List<Recorded>();
        foreach (var line in File.ReadLines(file))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            JsonElement? payload = root.TryGetProperty("payload", out var p) ? p.Clone() : null;
            signals.Add(new Recorded(
                root.GetProperty("way").GetString()!, new Signal(root.GetProperty("event").GetString()!, payload)));
        }

        signals.ShouldNotBeEmpty(file);
        return signals;
    }

    /// <summary>
    /// Wendet jedes Signal an und liefert, was sich dadurch jeweils geändert hat: "working", "blocked [Bash]".
    /// Signale ohne Wirkung hinterlassen keinen Eintrag.
    /// </summary>
    public static IReadOnlyList<string> Replay(IHarnessAdapter adapter, IEnumerable<Recorded> signals, SessionTracker tracker)
    {
        var now = DateTimeOffset.UnixEpoch;
        var seen = new List<string>();
        foreach (var recorded in signals)
        {
            now += TimeSpan.FromSeconds(1);
            if (adapter.Interpret(recorded.Signal) is not { } change)
            {
                continue;
            }

            var before = (tracker.State, tracker.Detail);
            tracker.Apply(change, StateSource.Signal, now);
            if (before != (tracker.State, tracker.Detail))
            {
                seen.Add(Describe(tracker));
            }
        }

        return seen;
    }

    public static IReadOnlyList<string> Replay(IHarnessAdapter adapter, IEnumerable<Recorded> signals) =>
        Replay(adapter, signals, new SessionTracker(DateTimeOffset.UnixEpoch));

    public static string Describe(SessionTracker tracker)
    {
        var state = tracker.State.ToString().ToLowerInvariant();
        return tracker.Detail is null ? state : $"{state} [{tracker.Detail}]";
    }

    /// <summary>Eine Anfrage, wie der Dienst sie einem Adapter stellt.</summary>
    public static LaunchRequest Request(string harnessId = "claude") => new(
        "01JE0000000000ABCDEFGHJKMN",
        "zufall",
        @"C:\projekt",
        new Profile(harnessId + "-abo", harnessId, harnessId, Billing.Subscription, true, null),
        @"C:\daten",
        80,
        24,
        @"C:\hub\tirnanog.exe");

    /// <summary>Eine beendete Sitzung mit dieser Kennung bei der CLI.</summary>
    public static Session Ended(string harnessId, string? harnessSessionId) => new(
        "01JE0000000000000000000001", "Alt", harnessId + "-abo", harnessId, null, @"C:\projekt", SessionState.Exited,
        DateTimeOffset.UnixEpoch, null, StateSource.Process, false, null, harnessSessionId, DateTimeOffset.UnixEpoch,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0);
}
