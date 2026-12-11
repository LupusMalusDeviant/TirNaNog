using TirNaNog.Core;

namespace TirNaNog.Adapters;

/// <summary>
/// Der Adapter einer CLI, die nur eine Beschreibung hat (Vertrag 0008, Teil A). Er kann, was die
/// Beschreibung nennt, und sonst so viel wie der für die Shell: finden, interaktiv starten, den Zustand aus
/// Ausgabe und Ruhe lesen. Signale, Verbrauch und MCP kennt er nicht.
/// </summary>
public sealed class DescribedAdapter : CliAdapter
{
    /// <summary>Der Ordner, in den der Abgleich Skills legt, wenn niemand ihn verlegt (Vertrag 0006).</summary>
    public const string StandardSkillFolder = "~/.agents/skills";

    private readonly IReadOnlyList<string> _keyVariables;

    /// <exception cref="ArgumentException">
    /// Die Beschreibung nennt etwas, das nicht gestartet werden darf. Bei einer geprüften kommt das nicht vor.
    /// </exception>
    public DescribedAdapter(HarnessDescription description, IHost host)
        : base(
            Checked(description).Id,
            description.Name,
            description.Program,
            host,
            description.LaunchArguments,
            checkedMajor: null,
            versionArguments: description.VersionArguments)
    {
        Description = description;
        Skills = description.Skills.Any(IsStandardSkillFolder) ? SkillReads.Target : SkillReads.None;
        Capabilities = new HarnessCapabilities(
            Signals: false,
            Resume: description.ResumeArguments is not null,
            Usage: false,
            Skills: Skills != SkillReads.None,
            Mcp: false);

        // Was die Beschreibung mit dem Schlüssel einer Quelle füllt, ist eine Schlüsselvariable dieser CLI,
        // auch wenn sie nicht eigens genannt ist: ohne Quelle darf sie nicht gesetzt sein.
        _keyVariables =
        [
            .. description.KeyVariables
                .Concat(description.Source?.Environment
                    .Where(entry => HarnessDescriptionRules.IsKeyValue(entry.Value))
                    .Select(entry => entry.Key) ?? [])
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>Die Beschreibung, aus der dieser Adapter gefüllt ist.</summary>
    public HarnessDescription Description { get; }

    public override HarnessCapabilities Capabilities { get; }

    /// <summary>
    /// Ziel des Abgleichs, wenn die Beschreibung dessen Standardordner nennt. Ist das Ziel verlegt, vergleicht
    /// der Dienst selbst mit <see cref="HarnessDescription.Skills"/>.
    /// </summary>
    public override SkillReads Skills { get; }

    public override string? SourceApi => Description.Source?.Api;

    protected override IReadOnlyList<string> KeyVariables => _keyVariables;

    /// <summary>Wege, eigene Befehle und Seite, wie die Beschreibung sie nennt.</summary>
    public override HarnessUpkeep Upkeep => new(
        Description.Program,
        Description.Install,
        Description.UpdateArguments,
        Description.UninstallArguments,
        Description.Homepage,
        _keyVariables);

    /// <summary>
    /// Füllt die Platzhalter der Beschreibung mit Quelle und Modell. null, wenn die Beschreibung keine Quelle
    /// kennt, die Quelle eine andere Sprache spricht oder der Name des Modells nicht taugt.
    /// </summary>
    public override SourceBinding? Bind(SourceInfo source, string model)
    {
        if (Description.Source is not { } described
            || !source.Apis.Contains(described.Api)
            || HarnessDescriptionRules.ModelProblem(model) is not null)
        {
            return null;
        }

        // {base} ist die Adresse, hinter die die CLI ihre Aufrufe hängt (Vertrag 0004, B1; Vertrag 0008, N58).
        var address = described.Api == SourceApis.Anthropic ? source.AnthropicBase : source.OpenAiBase;
        if (address is null)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [HarnessDescriptionRules.ModelPlaceholder] = model,
            [HarnessDescriptionRules.EndpointPlaceholder] = source.Address,
            [HarnessDescriptionRules.BasePlaceholder] = address,
            [HarnessDescriptionRules.KeyPlaceholder] = HarnessDescriptionRules.NoKey,
        };

        // Wo {key} steht, setzt der Dienst beim Start den Wert der Schlüsselvariable ein (Vertrag 0008, N62);
        // hier steht nur ihr Name. Ohne Schlüsselvariable bleibt der Platzhalter.
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var secrets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in described.Environment)
        {
            if (source.KeyVariable is { } key && HarnessDescriptionRules.IsKeyValue(value))
            {
                secrets[name] = key;
            }
            else
            {
                environment[name] = HarnessDescriptionRules.Fill(value, values);
            }
        }

        return new SourceBinding([.. described.Arguments.Select(a => HarnessDescriptionRules.Fill(a, values))], environment, [])
        {
            Secrets = secrets,
        };
    }

    public override string? BindProblem(SourceInfo source) =>
        Description.Source is { Api: SourceApis.Anthropic } && source.Apis.Contains(SourceApis.Anthropic) && source.AnthropicBase is null
            ? $"{Name} hängt /v1/messages selbst an die Adresse: der Grundpfad der Quelle muss auf /v1 enden, er ist {source.BasePath}."
            : null;

    public override IReadOnlyList<string>? ModelArguments(string model)
    {
        if (Description.ModelArguments is not { } arguments || HarnessDescriptionRules.ModelProblem(model) is not null)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal) { [HarnessDescriptionRules.ModelPlaceholder] = model };
        return [.. arguments.Select(a => HarnessDescriptionRules.Fill(a, values))];
    }

    /// <summary>
    /// Fortsetzen mit den Argumenten aus <c>resume</c> an der Stelle derer aus <c>launch</c>. Welche
    /// Unterhaltung das ist, bestimmt die CLI: der Hub kennt bei einer beschriebenen keine Kennung
    /// (Vertrag 0008, Regel 4).
    /// </summary>
    public override LaunchSpec? BuildResume(Session ended, LaunchRequest request) =>
        Description.ResumeArguments is { } resume
            ? Start(request) with { Arguments = [.. resume, .. Extra(request)] }
            : null;

    /// <summary><c>~/.agents/skills</c> in jeder Schreibweise der Trenner, mit oder ohne Trenner am Ende.</summary>
    public static bool IsStandardSkillFolder(string folder) =>
        string.Equals(
            folder.Replace('\\', '/').TrimEnd('/'),
            StandardSkillFolder,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static HarnessDescription Checked(HarnessDescription description) =>
        HarnessDescriptionRules.StartProblem(description) is { } problem
            ? throw new ArgumentException(problem, nameof(description))
            : description;
}
