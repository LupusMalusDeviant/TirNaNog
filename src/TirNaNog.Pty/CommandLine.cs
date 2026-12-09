using System.Text;

namespace TirNaNog.Pty;

/// <summary>Findet Programme wie die Shell und baut Befehlszeilen und Umgebungsblöcke für Windows.</summary>
public static class CommandLine
{
    private static readonly string[] DefaultExtensions = [".COM", ".EXE", ".BAT", ".CMD"];

    /// <summary>
    /// Sucht <paramref name="program"/> wie die Shell: mit Pfad genau dort, sonst in jedem Ordner aus
    /// <paramref name="path"/> mit den Endungen aus <paramref name="pathExt"/>. Liefert null, wenn es fehlt.
    /// </summary>
    public static string? Resolve(string program, string? path, string? pathExt)
    {
        var extensions = string.IsNullOrWhiteSpace(pathExt)
            ? DefaultExtensions
            : pathExt.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (program.Contains('\\', StringComparison.Ordinal) || program.Contains('/', StringComparison.Ordinal))
        {
            return Probe(Path.GetFullPath(program), extensions);
        }

        foreach (var folder in (path ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate;
            try
            {
                candidate = Path.Combine(folder, program);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (Probe(candidate, extensions) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Die Befehlszeile für CreateProcess. Skripte (.cmd, .bat, .ps1) kann Windows nicht direkt starten;
    /// sie laufen über ihren Interpreter.
    /// </summary>
    public static string Build(string resolvedProgram, IReadOnlyList<string> arguments)
    {
        var extension = Path.GetExtension(resolvedProgram);
        if (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase))
        {
            // /s mit einem äußeren Anführungspaar: cmd nimmt den Inhalt wörtlich.
            return $"cmd.exe /d /s /c \"{Join(resolvedProgram, arguments)}\"";
        }

        if (extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            return "powershell.exe -NoLogo -ExecutionPolicy Bypass -File " + Join(resolvedProgram, arguments);
        }

        return Join(resolvedProgram, arguments);
    }

    /// <summary>Setzt ein Argument so in Anführungszeichen, dass CommandLineToArgvW es unverändert liest.</summary>
    public static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.AsSpan().IndexOfAny(' ', '\t', '"') < 0)
        {
            return argument;
        }

        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                // Rückstriche vor einem Anführungszeichen verdoppeln, das Zeichen selbst schützen.
                quoted.Append('\\', (backslashes * 2) + 1);
            }
            else
            {
                quoted.Append('\\', backslashes);
            }

            quoted.Append(c);
            backslashes = 0;
        }

        // Rückstriche am Ende stehen vor dem schließenden Anführungszeichen: verdoppeln.
        quoted.Append('\\', backslashes * 2).Append('"');
        return quoted.ToString();
    }

    /// <summary>
    /// Der Umgebungsblock für CreateProcess: die laufende Umgebung, darüber <paramref name="changes"/>
    /// (null entfernt), nach Namen sortiert, jede Zeile und der Block mit Null beendet.
    /// </summary>
    public static string EnvironmentBlock(
        IEnumerable<KeyValuePair<string, string>> current, IReadOnlyDictionary<string, string?> changes)
    {
        var merged = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in current)
        {
            merged[name] = value;
        }

        foreach (var (name, value) in changes)
        {
            if (value is null)
            {
                merged.Remove(name);
            }
            else
            {
                merged[name] = value;
            }
        }

        var block = new StringBuilder();
        foreach (var (name, value) in merged)
        {
            block.Append(name).Append('=').Append(value).Append('\0');
        }

        return block.Append('\0').ToString();
    }

    private static string Join(string program, IReadOnlyList<string> arguments)
    {
        var line = new StringBuilder(Quote(program));
        foreach (var argument in arguments)
        {
            line.Append(' ').Append(Quote(argument));
        }

        return line.ToString();
    }

    private static string? Probe(string candidate, string[] extensions)
    {
        if (Path.HasExtension(candidate) && File.Exists(candidate))
        {
            return candidate;
        }

        foreach (var extension in extensions)
        {
            var withExtension = candidate + extension.ToLowerInvariant();
            if (File.Exists(withExtension))
            {
                return withExtension;
            }
        }

        return null;
    }
}
