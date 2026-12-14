using System.Diagnostics;
using System.Text;

namespace TirNaNog.Tests.Support;

/// <summary>
/// Schreibt Dateien, die ein Test gleich danach startet: Skripte an der Stelle eines Programms. Jede Klasse,
/// die so etwas braucht, geht hier durch (Plan 0006, Schritt 26).
/// <para>
/// Außerhalb von Windows schreibt nicht der Testprozess die Datei, sondern ein Kind. Der Grund: Linux startet
/// keine Datei, die irgendein Prozess zum Schreiben offen hat („Text file busy"). Schreibt der Testprozess
/// selbst, und spaltet ein anderer Test in dem Augenblick einen Prozess ab, erbt dessen Kind die offene Datei
/// und hält sie, bis es sein eigenes Programm lädt – der Start gleich danach scheitert dann gelegentlich. Was
/// ein Kind öffnet, erbt kein anderer Test.
/// </para>
/// </summary>
public static class Executable
{
    /// <summary>Schreibt den Text als UTF-8 ohne Marke; außerhalb von Windows darf der Besitzer die Datei danach ausführen.</summary>
    public static void Write(string path, string text)
    {
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(path, text);
            return;
        }

        Shell("cat > \"$1\" && chmod 700 \"$1\"", text, path);
    }

    /// <summary>Kopiert eine Datei mit ihren Rechten, etwa ein Skript aus dem Ausgabeordner, das der Test startet.</summary>
    public static void Copy(string source, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            File.Copy(source, target);
            return;
        }

        Shell("cp -p \"$1\" \"$2\"", string.Empty, source, target);
    }

    private static void Shell(string script, string input, params string[] arguments)
    {
        var start = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(script);
        start.ArgumentList.Add("sh");
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("/bin/sh ließ sich nicht starten.");
        var error = process.StandardError.ReadToEndAsync();
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{script}: Exitcode {process.ExitCode}. {error.Result.Trim()}");
        }
    }
}
