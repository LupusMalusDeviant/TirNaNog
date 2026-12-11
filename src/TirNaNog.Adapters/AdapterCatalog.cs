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

    /// <summary>Je Adapter ein Profil: die CLIs über ihr Abo, die Shell lokal.</summary>
    public static Profile ProfileFor(IHarnessAdapter adapter, HarnessInfo info)
    {
        var local = adapter.Id == GenericId;
        return new Profile(
            Id: local ? "generic-shell" : adapter.Id + "-abo",
            Name: local ? adapter.Name : adapter.Name + " (Abo)",
            HarnessId: adapter.Id,
            Billing: local ? Billing.Local : Billing.Subscription,
            Startable: info.Installed,
            Reason: info.Installed ? null : $"{adapter.Name} ist auf diesem Rechner nicht installiert.")
        {
            BuiltIn = true,
        };
    }
}
