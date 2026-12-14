namespace TirNaNog.Tests.Support;

/// <summary>
/// Skripte an der Stelle eines Programms, für Tests, die wirklich etwas starten: sie tun nichts außer
/// auszugeben, höchstens ein kurzlebiges Kind zu starten und zu enden.
/// </summary>
public static class Scripts
{
    /// <summary>
    /// Ein Skript für diesen Rechner: unter Windows für cmd.exe, sonst für die Shell. Gibt den Pfad zurück,
    /// unter dem es sich starten lässt.
    /// </summary>
    public static string Write(string folder, string name, string[] windows, string[] unix, int code)
    {
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(folder, name + ".cmd");
            File.WriteAllLines(path, ["@echo off", .. windows, $"exit /b {code}"]);
            return path;
        }

        var shell = Path.Combine(folder, name);
        Executable.Write(shell, string.Join('\n', ["#!/bin/sh", .. unix, $"exit {code}"]) + "\n");
        return shell;
    }
}
