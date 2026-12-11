using System.Text.Json.Serialization;

namespace TirNaNog.Core;

/// <summary>Zustand einer Sitzung (Vertrag 0003). Die JSON-Namen sind Teil des Protokolls.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SessionState>))]
public enum SessionState
{
    [JsonStringEnumMemberName("starting")]
    Starting,

    [JsonStringEnumMemberName("idle")]
    Idle,

    [JsonStringEnumMemberName("working")]
    Working,

    [JsonStringEnumMemberName("blocked")]
    Blocked,

    [JsonStringEnumMemberName("done")]
    Done,

    [JsonStringEnumMemberName("exited")]
    Exited,

    [JsonStringEnumMemberName("failed")]
    Failed,
}

/// <summary>Woher ein Zustand stammt, aufsteigend nach Vertrauen. Der Prozess gilt immer sofort.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StateSource>))]
public enum StateSource
{
    [JsonStringEnumMemberName("process")]
    Process,

    [JsonStringEnumMemberName("output")]
    Output,

    [JsonStringEnumMemberName("log")]
    Log,

    [JsonStringEnumMemberName("signal")]
    Signal,
}

/// <summary>Wie ein Profil abgerechnet wird; daran hängt der Abo-Schutz (ADR 0001).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Billing>))]
public enum Billing
{
    [JsonStringEnumMemberName("subscription")]
    Subscription,

    [JsonStringEnumMemberName("local")]
    Local,

    /// <summary>Über eine Quelle auf diesem Rechner, die das Modell ins Netz weiterreicht (Vertrag 0004, E4).</summary>
    [JsonStringEnumMemberName("remote")]
    Remote,

    /// <summary>
    /// Über die eigene Anmeldung einer beschriebenen CLI (Vertrag 0008, Regel 6): ob dahinter ein Abo steht
    /// oder ein Schlüssel, den die CLI selbst gespeichert hat, sieht der Hub nicht.
    /// </summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown,
}
