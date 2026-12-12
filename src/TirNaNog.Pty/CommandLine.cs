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
    /// <exception cref="PtyStartException">Ein Argument lässt sich an ein Skript für cmd.exe nicht wörtlich übergeben.</exception>
    public static string Build(string resolvedProgram, IReadOnlyList<string> arguments)
    {
        if (IsBatch(resolvedProgram))
        {
            return "cmd.exe " + BatchArguments(resolvedProgram, arguments);
        }

        if (Path.GetExtension(resolvedProgram).Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            return "powershell.exe -NoLogo -ExecutionPolicy Bypass -File " + Join(resolvedProgram, arguments);
        }

        return Join(resolvedProgram, arguments);
    }

    /// <summary>Ob <paramref name="program"/> ein Skript für cmd.exe ist (.cmd, .bat).</summary>
    public static bool IsBatch(string program)
    {
        var extension = Path.GetExtension(program);
        return extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Was hinter <c>cmd.exe</c> steht, damit es <paramref name="script"/> mit genau diesen Argumenten
    /// ausführt. cmd.exe liest seine Zeile anders als andere Programme: <c>&amp;</c>, <c>|</c>, <c>&lt;</c>,
    /// <c>&gt;</c> und <c>^</c> gelten außerhalb von Anführungszeichen als Befehl, <c>\"</c> schützt ein
    /// Anführungszeichen nicht, und <c>%NAME%</c> wird auch innerhalb ersetzt. Deshalb steht hier jedes
    /// Argument in Anführungszeichen, das mehr als Buchstaben, Ziffern und einige harmlose Zeichen trägt, ein
    /// Anführungszeichen wird verdoppelt, und vor jedem <c>%</c> steht eine Ersetzung, die nichts ergibt.
    /// </summary>
    /// <exception cref="PtyStartException">Ein Argument trägt einen Zeilenumbruch oder ein Nullzeichen.</exception>
    public static string BatchArguments(string script, IReadOnlyList<string> arguments)
    {
        if (script.Contains('"', StringComparison.Ordinal) || HasBreak(script))
        {
            throw new PtyStartException("Der Pfad eines Skripts darf weder Anführungszeichen noch Zeilenumbruch enthalten.");
        }

        // /e:on, damit die Ersetzung vor „%" gilt; /v:off, damit „!NAME!" nicht ersetzt wird; /s mit einem
        // äußeren Anführungspaar, damit cmd genau dieses Paar entfernt und sonst nichts.
        var line = new StringBuilder("/e:ON /v:OFF /d /s /c \"\"");
        AppendForBatch(line, script);
        line.Append('"');
        foreach (var argument in arguments)
        {
            if (HasBreak(argument))
            {
                throw new PtyStartException(
                    "Ein Argument mit Zeilenumbruch oder Nullzeichen lässt sich an ein Skript (.cmd, .bat) nicht übergeben.");
            }

            line.Append(' ');
            var quote = argument.Length == 0 || argument[^1] == '\\' || argument.Any(NeedsQuotes);
            if (quote)
            {
                line.Append('"');
            }

            var backslashes = AppendForBatch(line, argument);
            if (quote)
            {
                // Rückstriche am Ende stehen vor dem schließenden Anführungszeichen: verdoppeln.
                line.Append('\\', backslashes).Append('"');
            }
        }

        return line.Append('"').ToString();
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

    private static bool HasBreak(string text) => text.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0;

    /// <summary>Alles außer Buchstaben, Ziffern und diesen Zeichen gilt als etwas, das cmd.exe deuten könnte.</summary>
    private static bool NeedsQuotes(char c) =>
        char.IsControl(c) || (c < 128 && !char.IsAsciiLetterOrDigit(c) && !@"#$*+-./:?@\_".Contains(c, StringComparison.Ordinal));

    /// <summary>
    /// Hängt <paramref name="text"/> für cmd.exe an und liefert die Zahl der Rückstriche an seinem Ende.
    /// Ein Anführungszeichen wird verdoppelt (so bleibt cmd im selben Zustand, und das Programm dahinter liest
    /// eines), die Rückstriche davor ebenfalls. Vor „%" steht „%%cd:~,": die Ersetzung ergibt nichts und
    /// hält cmd davon ab, „%NAME%" zu ersetzen.
    /// </summary>
    private static int AppendForBatch(StringBuilder line, string text)
    {
        var backslashes = 0;
        foreach (var c in text)
        {
            if (c == '\\')
            {
                backslashes++;
            }
            else
            {
                if (c == '"')
                {
                    line.Append('\\', backslashes).Append('"');
                }
                else if (c == '%')
                {
                    line.Append("%%cd:~,");
                }

                backslashes = 0;
            }

            line.Append(c);
        }

        return backslashes;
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
