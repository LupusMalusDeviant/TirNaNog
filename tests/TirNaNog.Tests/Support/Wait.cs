namespace TirNaNog.Tests.Support;

/// <summary>Warten auf etwas, das ein anderer Prozess tut – ein Kind, das endet, eine Datei, die es anlegt.</summary>
public static class Wait
{
    /// <summary>Fragt alle 50 ms nach. false: die Bedingung galt bis zum Ende der Frist nicht.</summary>
    public static bool Eventually(Func<bool> condition, TimeSpan limit)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > limit)
            {
                return false;
            }

            Thread.Sleep(50);
        }

        return true;
    }
}
