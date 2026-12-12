using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>Die Adapter der ersten Fassung und die fest eingebauten Profile (Vertrag 0002, Stufe A).</summary>
public static class AdapterCatalog
{
    public const string GenericId = "generic";

    /// <summary>
    /// Alle Adapter. Die Hauptfassungen sind die, gegen die am 2026-12-09 geprüft wurde (ADR 0006):
    /// Claude Code 2.1.340, Codex 0.175.0, OpenCode 2.2.5, AGY 1.5.27.
    /// </summary>
    public static IReadOnlyList<IHarnessAdapter> Create(IHost host) =>
    [
        new ClaudeAdapter(host),
        new CodexAdapter(host),
        new OpenCodeAdapter(host),
        new AgyAdapter(host),
        new CliAdapter(GenericId, "PowerShell", "powershell", host, ["-NoLogo"]),
    ];

    /// <summary>
    /// Der Adapter einer CLI, die nur eine Beschreibung hat (Vertrag 0008, Teil A). Die Kennungen der
    /// eingebauten kann keine Beschreibung tragen; der Adapter lehnt sie ab.
    /// </summary>
    public static IHarnessAdapter Describe(HarnessDescription description, IHost host) =>
        new DescribedAdapter(description, host);

    /// <summary>
    /// Ob ein Adapter sein festes Profil zeigt: die eingebauten immer, auch nicht installiert; eine
    /// beschriebene CLI erst, wenn sie auf dem Rechner ist. Sonst stünde jede CLI des Katalogs als nicht
    /// startbares Profil in der Liste.
    /// </summary>
    public static bool HasProfile(IHarnessAdapter adapter, HarnessInfo info) =>
        adapter is not DescribedAdapter || info.Installed;

    /// <summary>
    /// true: die CLI gehört zu keinem Anbieter mit Abo und läuft ohne Quelle über ihre eigene Anmeldung –
    /// jede beschriebene CLI (Vertrag 0008, Regel 6) und OpenCode, an das der Nutzer selbst Anbieter anbindet
    /// (Vertrag 0004, N44). Claude Code, Codex und AGY gehören fest zu einem Anbieter.
    /// </summary>
    public static bool OwnLogin(IHarnessAdapter adapter) => adapter is DescribedAdapter or OpenCodeAdapter;

    /// <summary>
    /// Je Adapter ein Profil: Claude Code, Codex und AGY über ihr Abo, die Shell lokal, OpenCode und jede
    /// beschriebene CLI über ihre eigene Anmeldung. Die Kennung des OpenCode-Profils bleibt
    /// <c>opencode-abo</c>, damit gespeicherte Sitzungen und Befehle weiter gelten (Vertrag 0004, N44).
    /// </summary>
    public static Profile ProfileFor(IHarnessAdapter adapter, HarnessInfo info)
    {
        var local = adapter.Id == GenericId;
        var described = adapter is DescribedAdapter;
        var ownLogin = OwnLogin(adapter);
        return new Profile(
            Id: local ? "generic-shell" : adapter.Id + (described ? "-eigen" : "-abo"),
            Name: local ? adapter.Name : adapter.Name + (ownLogin ? " (eigene Anmeldung)" : " (Abo)"),
            HarnessId: adapter.Id,
            Billing: ProfileRules.BillingOf(local, hasSource: false, remoteModel: false, ownLogin),
            Startable: info.Installed,
            Reason: info.Installed ? null : Missing(adapter, info))
        {
            BuiltIn = true,
        };
    }

    /// <summary>Warum sich mit dieser CLI nichts starten lässt: abgeschaltet oder nicht auf dem Rechner.</summary>
    public static string Missing(IHarnessAdapter adapter, HarnessInfo info) => info.Disabled
        ? $"{adapter.Name} ist im Hub abgeschaltet. Anschalten mit: tirnanog cli enable {adapter.Id}"
        : $"{adapter.Name} ist auf diesem Rechner nicht installiert.";
}
