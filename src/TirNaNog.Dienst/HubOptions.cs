using TirNaNog.Protocol;

namespace TirNaNog.Dienst;

/// <summary>Wo der Dienst seine Daten hält und auf welcher Pipe er lauscht.</summary>
public sealed record HubOptions(string DataDir, string PipeName)
{
    /// <summary>Schaltet das Aufzeichnen der Signale ein (Vertrag 0003, B5): nur der Wert "1".</summary>
    public const string RecordVariable = "TIRNANOG_RECORD_SIGNALS";

    /// <summary>Legt die Quelle des Skill-Abgleichs um (Vertrag 0006); für Tests und den Probedienst.</summary>
    public const string SkillSourceVariable = "TIRNANOG_SKILLS_SOURCE";

    /// <summary>Legt das Ziel des Skill-Abgleichs um (Vertrag 0006); für Tests und den Probedienst.</summary>
    public const string SkillTargetVariable = "TIRNANOG_SKILLS_TARGET";

    /// <summary>Legt den Katalog der beschriebenen CLIs um (Vertrag 0008, Regel 2); für Tests und den Probedienst.</summary>
    public const string CliCatalogVariable = "TIRNANOG_CLIS";

    /// <summary>Der Ordner, in dem der Katalog neben dem Programm liegt: je CLI eine Datei <c>&lt;id&gt;.json</c>.</summary>
    public const string CliCatalogFolder = "clis";

    /// <summary>
    /// Voller Pfad des Programms, das die Hooks der CLIs aufrufen: der Dienst selbst, denn er ist
    /// tirnanog.exe. Sein Ordner kommt vorn in den PATH jeder Sitzung (Vertrag 0003, Regel 6).
    /// </summary>
    public string SignalProgram { get; init; } = Environment.ProcessPath ?? "tirnanog";

    /// <summary>Der Benutzerordner; dort liegen die Anmeldedateien CLI-eigener Dienste.</summary>
    public string HomeDir { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>
    /// Jedes Signal in den Ordner der Sitzung schreiben: von der Nutzlast die Werte, die der Adapter
    /// auswertet, von allem anderen Name und Art (<see cref="SignalRecording"/>). Auch das kann eine Meldung
    /// oder einen Befehl nennen; deshalb nur auf den ausdrücklichen Schalter hin.
    /// </summary>
    public bool RecordSignals { get; init; } = Environment.GetEnvironmentVariable(RecordVariable) == "1";

    /// <summary>Die führende Quelle der Skills; null: der Ordner <c>skills</c> von Claude Code.</summary>
    public string? SkillSource { get; init; } = Set(SkillSourceVariable);

    /// <summary>Wohin der Abgleich Skills legt; null: <c>.agents\skills</c> im Benutzerordner.</summary>
    public string? SkillTarget { get; init; } = Set(SkillTargetVariable);

    /// <summary>
    /// Der Katalog der beschriebenen CLIs. Der Dienst liest ihn einmal beim Start und schreibt nie hinein.
    /// </summary>
    public string CliCatalog { get; init; } =
        Set(CliCatalogVariable) ?? Path.Combine(AppContext.BaseDirectory, CliCatalogFolder);

    /// <summary>%LOCALAPPDATA%\TirNaNog und die Pipe des angemeldeten Nutzers (Vertrag 0001 und 0002).</summary>
    public static HubOptions Default() => new(DataPaths.Root(), PipeNames.Control());

    private static string? Set(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value : null;
}

/// <summary>
/// Das Protokoll des Dienstes auf der Platte. Hier stehen Ereignisse, nie Umgebungen oder Eingaben:
/// Zugangsdaten können so nicht hineingeraten (Vertrag 0001).
/// </summary>
public sealed class HubLog
{
    private readonly Lock _lock = new();
    private readonly string? _file;

    public HubLog(string? dataDir)
    {
        if (dataDir is null)
        {
            return;
        }

        var folder = Path.Combine(dataDir, "logs");
        Directory.CreateDirectory(folder);
        _file = Path.Combine(folder, "dienst.log");
    }

    public void Write(string message)
    {
        if (_file is null)
        {
            return;
        }

        var line = $"{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ} {message}{Environment.NewLine}";
        lock (_lock)
        {
            try
            {
                File.AppendAllText(_file, line);
            }
            catch (IOException)
            {
                // Ein volles oder gesperrtes Protokoll darf keine Sitzung stören.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
