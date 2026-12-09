using System.Globalization;
using TirNaNog.Core;

namespace TirNaNog.App.Model;

/// <summary>Die Farbe einer Zustandsmarke; zu jedem Ton gibt es in Theme.xaml ein Paar aus Schrift und Grund.</summary>
public enum Tone
{
    Working,
    Blocked,
    Done,
    Idle,
    Failed,
}

/// <summary>Wie die Oberfläche Zustände und Zeiten nennt. An einer Stelle, damit es überall gleich heißt.</summary>
public static class Labels
{
    public static Tone ToneOf(SessionState state) => state switch
    {
        SessionState.Starting or SessionState.Working => Tone.Working,
        SessionState.Blocked => Tone.Blocked,
        SessionState.Done => Tone.Done,
        SessionState.Failed => Tone.Failed,
        _ => Tone.Idle,
    };

    public static string State(SessionState state) => state switch
    {
        SessionState.Starting => "startet",
        SessionState.Idle => "bereit",
        SessionState.Working => "arbeitet",
        SessionState.Blocked => "wartet auf dich",
        SessionState.Done => "fertig",
        SessionState.Exited => "beendet",
        _ => "fehlgeschlagen",
    };

    /// <summary>Der Zustand mit seinem Anlass, etwa „wartet auf dich: Freigabe".</summary>
    public static string StateWithDetail(Session session) =>
        string.IsNullOrWhiteSpace(session.StateDetail) ? State(session.State) : $"{State(session.State)}: {session.StateDetail}";

    public static string Source(StateSource source) => source switch
    {
        StateSource.Signal => "Signal der CLI",
        StateSource.Log => "Protokoll der CLI",
        StateSource.Output => "aus der Ausgabe gedeutet",
        _ => "Prozess",
    };

    /// <summary>Eine Dauer, wie man sie sagt: „gerade eben", „12 min", „3 h 05 min", „2 Tage".</summary>
    public static string Elapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return "gerade eben";
        }

        if (elapsed < TimeSpan.FromHours(1))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalMinutes} min");
        }

        if (elapsed < TimeSpan.FromDays(1))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours} h {elapsed.Minutes:00} min");
        }

        var days = (int)elapsed.TotalDays;
        return days == 1 ? "1 Tag" : string.Create(CultureInfo.InvariantCulture, $"{days} Tage");
    }
}
