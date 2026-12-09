using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>Die Adapter der ersten Fassung und die fest eingebauten Profile (Vertrag 0002, Stufe A).</summary>
public static class AdapterCatalog
{
    public const string GenericId = "generic";

    /// <summary>
    /// Alle Adapter. Die Hauptfassungen sind die, gegen die am 2026-12-09 geprüft wurde (ADR 0006):
    /// Claude Code 2.1.340, Codex 0.174.0, OpenCode 2.2.5, AGY 1.5.27.
    /// </summary>
    public static IReadOnlyList<IHarnessAdapter> Create(IHost host) =>
    [
        new CliAdapter("claude", "Claude Code", "claude", host, checkedMajor: 2),
        new CliAdapter("codex", "Codex", "codex", host, checkedMajor: 0),
        new CliAdapter("opencode", "OpenCode", "opencode", host, checkedMajor: 2),
        new CliAdapter("agy", "AGY", "agy", host, checkedMajor: 1),
        new CliAdapter(GenericId, "PowerShell", "powershell", host, ["-NoLogo"]),
    ];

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
            Reason: info.Installed ? null : $"{adapter.Name} ist auf diesem Rechner nicht installiert.");
    }
}
