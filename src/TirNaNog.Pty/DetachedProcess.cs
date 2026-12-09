using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace TirNaNog.Pty;

/// <summary>
/// Startet ein Programm ohne Terminal und ohne Fenster, das den Dienst überlebt: eine Modell-Quelle
/// (Vertrag 0004, Regeln 14 und 15, Entscheidung E3 a). Anders als eine Sitzung hängt der Prozess an keinem
/// Job-Objekt, und was er schreibt, geht ohne Umweg über den Dienst in eine Datei – sonst risse seine
/// Ausgabe ab, sobald der Dienst endet.
/// </summary>
[SupportedOSPlatform("windows")]
public static class DetachedProcess
{
    /// <summary>Startet das Programm und liefert seine Prozesskennung.</summary>
    /// <param name="environment">Änderungen an der Umgebung des Dienstes; null entfernt die Variable.</param>
    /// <param name="logFile">Dorthin schreibt der Prozess Ausgabe und Fehler, angehängt.</param>
    /// <exception cref="PtyStartException">Der Start ist gescheitert.</exception>
    public static unsafe int Start(
        string program,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string?> environment,
        string cwd,
        string logFile)
    {
        var resolved = CommandLine.Resolve(
            program, Environment.GetEnvironmentVariable("PATH"), Environment.GetEnvironmentVariable("PATHEXT"))
            ?? throw new PtyStartException($"Programm nicht gefunden: {program}");
        if (!Directory.Exists(cwd))
        {
            throw new PtyStartException($"Ordner fehlt: {cwd}");
        }

        var current = new List<KeyValuePair<string, string>>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            current.Add(new((string)entry.Key, (string?)entry.Value ?? string.Empty));
        }

        var environmentBlock = CommandLine.EnvironmentBlock(current, environment);
        var line = (CommandLine.Build(resolved, arguments) + '\0').ToCharArray();

        SafeFileHandle? log = null, input = null;
        nint attributes = 0;
        var attributesReady = false;
        Native.ProcessInformation info = default;
        try
        {
            // Vererbbar, denn der Prozess schreibt selbst hinein; geteilt, damit der Dienst mitlesen kann. Nur
            // das Recht zum Anhängen: so landet jede Zeile am Ende, gleich wo der Zeiger des Kanals steht, und
            // ein früherer Lauf bleibt lesbar.
            var inheritable = new Native.SecurityAttributes { Length = sizeof(Native.SecurityAttributes), InheritHandle = 1 };
            log = Native.CreateFile(
                logFile,
                Native.FileAppendData | Native.Synchronize,
                Native.FileShareAll,
                &inheritable,
                Native.OpenAlways,
                Native.FileAttributeNormal,
                0);
            if (log.IsInvalid)
            {
                throw new PtyStartException(
                    $"Protokolldatei nicht schreibbar: {logFile} ({new Win32Exception(Marshal.GetLastPInvokeError()).Message})");
            }

            try
            {
                // Eine Eingabe, die sofort zu Ende ist: die Quelle soll auf keine Taste warten.
                input = File.OpenHandle("NUL", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Inheritable);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new PtyStartException($"Leere Eingabe nicht zu öffnen ({e.Message})", e);
            }

            // Nur diese beiden Kanäle gehen an das Kind, auch wenn der Dienst gerade andere vererbbare hält.
            var inherited = stackalloc nint[2];
            inherited[0] = input.DangerousGetHandle();
            inherited[1] = log.DangerousGetHandle();

            nint size = 0;
            Native.InitializeProcThreadAttributeList(0, 1, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            if (!Native.InitializeProcThreadAttributeList(attributes, 1, 0, ref size))
            {
                throw Failure("InitializeProcThreadAttributeList");
            }

            attributesReady = true;
            if (!Native.UpdateProcThreadAttribute(
                attributes, 0, Native.ProcThreadAttributeHandleList, (nint)inherited, 2 * nint.Size, 0, 0))
            {
                throw Failure("UpdateProcThreadAttribute");
            }

            var startup = default(Native.StartupInfoEx);
            startup.StartupInfo.Cb = sizeof(Native.StartupInfoEx);
            startup.StartupInfo.Flags = Native.StartfUseStdHandles;
            startup.StartupInfo.StdInput = inherited[0];
            startup.StartupInfo.StdOutput = inherited[1];
            startup.StartupInfo.StdError = inherited[1];
            startup.AttributeList = attributes;

            bool created;
            fixed (char* linePointer = line)
            fixed (char* environmentPointer = environmentBlock)
            fixed (char* cwdPointer = cwd)
            {
                created = Native.CreateProcess(
                    null,
                    linePointer,
                    0,
                    0,
                    true,
                    Native.ExtendedStartupInfoPresent | Native.CreateUnicodeEnvironment | Native.CreateNoWindow,
                    environmentPointer,
                    cwdPointer,
                    &startup,
                    &info);
            }

            if (!created)
            {
                throw Failure("CreateProcess");
            }

            return info.ProcessId;
        }
        finally
        {
            if (attributesReady)
            {
                Native.DeleteProcThreadAttributeList(attributes);
            }

            if (attributes != 0)
            {
                Marshal.FreeHGlobal(attributes);
            }

            if (info.Thread != 0)
            {
                Native.CloseHandle(info.Thread);
            }

            if (info.Process != 0)
            {
                Native.CloseHandle(info.Process);
            }

            input?.Dispose();
            log?.Dispose();
        }
    }

    private static PtyStartException Failure(string call) =>
        new($"{call}: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
}

/// <summary>Sagt, welcher Prozess auf einem TCP-Port dieses Rechners lauscht (Vertrag 0004, Regel 14).</summary>
[SupportedOSPlatform("windows")]
public static class LocalPorts
{
    private const int Ipv4 = 2;
    private const int Ipv6 = 23;

    /// <summary>Die Kennung des Prozesses, der auf dem Port lauscht; null, wenn der Port frei ist.</summary>
    public static int? Listener(int port) => Find(port, Ipv4, rowSize: 24, portOffset: 8, pidOffset: 20)
        ?? Find(port, Ipv6, rowSize: 56, portOffset: 20, pidOffset: 52);

    private static int? Find(int port, int family, int rowSize, int portOffset, int pidOffset)
    {
        var size = 0;
        _ = Native.GetExtendedTcpTable(0, ref size, false, family, Native.TcpTableOwnerPidListener, 0);

        // Zwischen den beiden Aufrufen kann die Tabelle wachsen: mit etwas Luft und notfalls noch einmal.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            size += 4 * rowSize;
            var table = Marshal.AllocHGlobal(size);
            try
            {
                var result = Native.GetExtendedTcpTable(table, ref size, false, family, Native.TcpTableOwnerPidListener, 0);
                if (result == Native.ErrorInsufficientBuffer)
                {
                    continue;
                }

                if (result != 0)
                {
                    return null;
                }

                var count = Marshal.ReadInt32(table);
                for (var i = 0; i < count; i++)
                {
                    var row = table + 4 + (i * rowSize);

                    // Der Port steht in Netzwerk-Reihenfolge in den unteren zwei Bytes.
                    var raw = Marshal.ReadInt32(row + portOffset);
                    var listening = ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);
                    if (listening == port)
                    {
                        return Marshal.ReadInt32(row + pidOffset);
                    }
                }

                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(table);
            }
        }

        return null;
    }
}
