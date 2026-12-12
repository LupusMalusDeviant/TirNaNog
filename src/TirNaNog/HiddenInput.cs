using System.Text;

namespace TirNaNog;

/// <summary>
/// Eine Zeile vom Terminal, ohne sie anzuzeigen: für Schlüssel und Passwörter (Vertrag 0009). Die Frage geht
/// auf die Fehlerausgabe, damit die Standardausgabe eines Befehls sauber bleibt.
/// </summary>
internal static class HiddenInput
{
    /// <summary>Liefert die Eingabe bis zur Eingabetaste; null, wenn der Nutzer mit Esc abbricht.</summary>
    public static string? Read(string question)
    {
        Console.Error.Write(question);
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.Error.WriteLine();
                    return text.ToString();

                case ConsoleKey.Escape:
                    Console.Error.WriteLine();
                    return null;

                case ConsoleKey.Backspace:
                    if (text.Length > 0)
                    {
                        text.Length--;
                    }

                    break;

                default:
                    // Auch Eingefügtes kommt Zeichen für Zeichen hier an.
                    if (!char.IsControl(key.KeyChar))
                    {
                        text.Append(key.KeyChar);
                    }

                    break;
            }
        }
    }
}
