namespace TirNaNog.Tests.Support;

/// <summary>
/// Die Fristen für Tests, die ein Skript an der Stelle eines Programms starten (Plan 0006, Schritt 32).
/// <para>
/// Wie lange ein Skript braucht, bis es läuft, hängt vom Rechner ab: allein sind es unter Windows rund
/// 30 ms, neben sechzehn rechnenden Prozessen auf sechzehn Kernen bis zu einer Sekunde. Eine Frist von einer
/// halben Sekunde lief dann auch bei Aufrufen ab, die antworten sollten – der Test sah „keine Antwort", wo
/// er eine erwartete, und der Dienst beendete das Kind mit, auf das der Test noch wartete.
/// </para>
/// </summary>
public static class Limits
{
    /// <summary>
    /// Für Aufrufe, die antworten sollen. Sie läuft im Test nie ab und kostet deshalb nichts; wer keine
    /// Frist abwarten will, nimmt diese.
    /// </summary>
    public static readonly TimeSpan Answer = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Für Tests, die darauf warten, dass die Frist abläuft – ein Programm, das schweigt, oder eine Ausgabe,
    /// die ein Kind offen hält. Jeder solche Aufruf dauert so lange; und jeder Aufruf desselben Tests, der
    /// antworten soll, muss in dieser Zeit fertig sein. Deshalb nicht kürzer.
    /// </summary>
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(2);

    /// <summary>
    /// So lange darf es nach einem Aufruf dauern, bis kein Leseauftrag mehr an ihm hängt. Der Dienst zählt
    /// ihn herunter, wenn das Lesen endet, und das kann einen Augenblick nach der Rückkehr des Aufrufs sein
    /// (Plan 0006, Punkt 72). Viel kürzer als das Leben der Kinder in diesen Tests: ein Lesen, das am Kind
    /// hängen bleibt, fällt weiter auf.
    /// </summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
}
