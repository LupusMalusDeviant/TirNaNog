namespace TirNaNog.Pty;

/// <summary>Was zu starten ist. In der Umgebung heißt null: diese Variable entfernen.</summary>
public sealed record PtyStart(
    string Program,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    string Cwd,
    int Cols,
    int Rows);

/// <summary>Ein laufendes Programm in einem Pseudo-Terminal.</summary>
public interface IPty : IAsyncDisposable
{
    int ProcessId { get; }

    /// <summary>Was das Programm auf das Terminal schreibt. Endet, wenn es beendet ist.</summary>
    Stream Output { get; }

    /// <summary>Tastatureingabe an das Programm.</summary>
    Stream Input { get; }

    /// <summary>Der Exit-Code, sobald das Programm beendet ist.</summary>
    Task<int> Exited { get; }

    void Resize(int cols, int rows);

    /// <summary>Beendet das Programm mit allem, was es gestartet hat.</summary>
    void Kill();
}

/// <summary>Startet Programme in Pseudo-Terminals. Der Dienst kennt nur diese Schnittstelle.</summary>
public interface IPtyFactory
{
    /// <exception cref="PtyStartException">Der Start ist gescheitert.</exception>
    IPty Start(PtyStart start);
}

/// <summary>Der Start ist gescheitert; die Meldung ist die des Betriebssystems.</summary>
public sealed class PtyStartException : Exception
{
    public PtyStartException()
    {
    }

    public PtyStartException(string message)
        : base(message)
    {
    }

    public PtyStartException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
