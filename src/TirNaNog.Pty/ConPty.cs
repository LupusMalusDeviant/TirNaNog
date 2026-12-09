using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace TirNaNog.Pty;

/// <summary>Startet Programme in einem Windows-Pseudo-Terminal (ConPTY).</summary>
[SupportedOSPlatform("windows")]
public sealed class ConPtyFactory : IPtyFactory
{
    public IPty Start(PtyStart start)
    {
        var resolved = CommandLine.Resolve(
            start.Program,
            Lookup(start.Environment, "PATH"),
            Lookup(start.Environment, "PATHEXT"))
            ?? throw new PtyStartException($"Programm nicht gefunden: {start.Program}");

        if (!Directory.Exists(start.Cwd))
        {
            throw new PtyStartException($"Ordner fehlt: {start.Cwd}");
        }

        var current = new List<KeyValuePair<string, string>>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            current.Add(new((string)entry.Key, (string?)entry.Value ?? string.Empty));
        }

        return ConPty.Start(
            CommandLine.Build(resolved, start.Arguments),
            CommandLine.EnvironmentBlock(current, start.Environment),
            start.Cwd,
            start.Cols,
            start.Rows);
    }

    private static string? Lookup(IReadOnlyDictionary<string, string?> changes, string name)
    {
        foreach (var (key, value) in changes)
        {
            if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return Environment.GetEnvironmentVariable(name);
    }
}

/// <summary>
/// Ein Prozess an einem ConPTY. Er hängt an einem Job-Objekt, das beim Schließen alles beendet, was der
/// Prozess gestartet hat; stirbt der Dienst, sterben die CLIs mit (Vertrag 0001).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class ConPty : IPty
{
    private readonly Lock _lock = new();
    private readonly nint _process;
    private readonly nint _job;
    private nint _console;
    private bool _disposed;

    private ConPty(nint console, nint process, nint job, int processId, FileStream input, FileStream output)
    {
        _console = console;
        _process = process;
        _job = job;
        ProcessId = processId;
        Input = input;
        Output = output;
        Exited = Task.Factory.StartNew(WaitForExit, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public int ProcessId { get; }

    public Stream Output { get; }

    public Stream Input { get; }

    public Task<int> Exited { get; }

    public static unsafe ConPty Start(string commandLine, string environmentBlock, string cwd, int cols, int rows)
    {
        SafeFileHandle? inputRead = null, inputWrite = null, outputRead = null, outputWrite = null;
        nint console = 0, attributes = 0, job = 0;
        var attributesReady = false;
        Native.ProcessInformation info = default;
        try
        {
            if (!Native.CreatePipe(out inputRead, out inputWrite, 0, 0)
                || !Native.CreatePipe(out outputRead, out outputWrite, 0, 0))
            {
                throw Failure("CreatePipe");
            }

            var result = Native.CreatePseudoConsole(Size(cols, rows), inputRead, outputWrite, 0, out console);
            if (result != 0)
            {
                throw new PtyStartException("CreatePseudoConsole: " + new Win32Exception(result).Message);
            }

            // Erst die Größe erfragen, dann die Liste anlegen; der erste Aufruf scheitert absichtlich.
            nint size = 0;
            Native.InitializeProcThreadAttributeList(0, 1, 0, ref size);
            attributes = Marshal.AllocHGlobal(size);
            if (!Native.InitializeProcThreadAttributeList(attributes, 1, 0, ref size))
            {
                throw Failure("InitializeProcThreadAttributeList");
            }

            attributesReady = true;
            if (!Native.UpdateProcThreadAttribute(
                attributes, 0, Native.ProcThreadAttributePseudoConsole, console, nint.Size, 0, 0))
            {
                throw Failure("UpdateProcThreadAttribute");
            }

            job = Native.CreateJobObject(0, 0);
            if (job == 0)
            {
                throw Failure("CreateJobObject");
            }

            var limits = default(Native.JobExtendedLimits);
            limits.Basic.LimitFlags = Native.JobObjectLimitKillOnJobClose;
            if (!Native.SetInformationJobObject(
                job, Native.JobObjectExtendedLimitInformation, &limits, sizeof(Native.JobExtendedLimits)))
            {
                throw Failure("SetInformationJobObject");
            }

            var startup = default(Native.StartupInfoEx);
            startup.StartupInfo.Cb = sizeof(Native.StartupInfoEx);
            startup.AttributeList = attributes;

            // Ohne diese Angabe erbt das Kind die Standardkanäle des Dienstes, sobald dessen Ausgabe umgeleitet
            // ist, und schreibt am Pseudo-Terminal vorbei. Leere Kanäle heißen: nimm die des Pseudo-Terminals.
            startup.StartupInfo.Flags = Native.StartfUseStdHandles;

            // CreateProcess darf die Befehlszeile verändern: sie braucht einen eigenen, beschreibbaren Puffer.
            var line = (commandLine + '\0').ToCharArray();
            bool created;
            fixed (char* linePointer = line)
            fixed (char* environmentPointer = environmentBlock)
            fixed (char* cwdPointer = cwd)
            {
                // Angehalten starten, damit der Prozess im Job ist, bevor er selbst etwas starten kann.
                created = Native.CreateProcess(
                    null,
                    linePointer,
                    0,
                    0,
                    false,
                    Native.ExtendedStartupInfoPresent | Native.CreateUnicodeEnvironment | Native.CreateSuspended,
                    environmentPointer,
                    cwdPointer,
                    &startup,
                    &info);
            }

            if (!created)
            {
                throw Failure("CreateProcess");
            }

            if (!Native.AssignProcessToJobObject(job, info.Process))
            {
                var failure = Failure("AssignProcessToJobObject");
                Native.TerminateProcess(info.Process, 1);
                throw failure;
            }

            _ = Native.ResumeThread(info.Thread);
            Native.CloseHandle(info.Thread);
            info.Thread = 0;

            // Die Enden, die jetzt dem Pseudo-Terminal gehören, gibt der Dienst ab.
            inputRead.Dispose();
            outputWrite.Dispose();

            var pty = new ConPty(
                console,
                info.Process,
                job,
                info.ProcessId,
                new FileStream(inputWrite, FileAccess.Write, 1, isAsync: false),
                new FileStream(outputRead, FileAccess.Read, 1, isAsync: false));
            console = 0;
            job = 0;
            info.Process = 0;
            inputWrite = null;
            outputRead = null;
            return pty;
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

            if (console != 0)
            {
                Native.ClosePseudoConsole(console);
            }

            if (job != 0)
            {
                Native.CloseHandle(job);
            }

            inputRead?.Dispose();
            inputWrite?.Dispose();
            outputRead?.Dispose();
            outputWrite?.Dispose();
        }
    }

    public void Resize(int cols, int rows)
    {
        lock (_lock)
        {
            if (_console != 0)
            {
                _ = Native.ResizePseudoConsole(_console, Size(cols, rows));
            }
        }
    }

    public void Kill()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                Native.TerminateJobObject(_job, 1);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            Native.TerminateJobObject(_job, 1);
        }

        await Exited.ConfigureAwait(false);
        lock (_lock)
        {
            _disposed = true;
            Native.CloseHandle(_job);
            Native.CloseHandle(_process);
        }

        await Input.DisposeAsync().ConfigureAwait(false);
        await Output.DisposeAsync().ConfigureAwait(false);
    }

    private static Native.Coord Size(int cols, int rows) => new()
    {
        X = (short)Math.Clamp(cols, 1, short.MaxValue),
        Y = (short)Math.Clamp(rows, 1, short.MaxValue),
    };

    private static PtyStartException Failure(string call) =>
        new($"{call}: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");

    private int WaitForExit()
    {
        _ = Native.WaitForSingleObject(_process, Native.Infinite);
        Native.GetExitCodeProcess(_process, out var code);

        // Erst jetzt das Pseudo-Terminal schließen: das spült den Rest der Ausgabe und beendet den Lesestrom.
        // Gelesen wird währenddessen weiter (der Dienst liest in einer eigenen Schleife), sonst hinge der Aufruf.
        nint console;
        lock (_lock)
        {
            console = _console;
            _console = 0;
        }

        if (console != 0)
        {
            Native.ClosePseudoConsole(console);
        }

        return unchecked((int)code);
    }
}
