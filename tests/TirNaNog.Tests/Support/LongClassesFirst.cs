using Xunit.Sdk;
using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(TirNaNog.Tests.Support.LongClassesFirst))]

namespace TirNaNog.Tests.Support;

/// <summary>
/// Lässt die Testklassen zuerst beginnen, deren Tests zusammen am längsten warten – auf eine Frist, auf das
/// Ende eines Kindes, auf den Takt des Dienstes (Plan 0006, Schritt 34).
/// <para>
/// Klassen laufen nebeneinander, aber nur so viele zugleich, wie der Rechner Kerne hat; die übrigen warten.
/// Der Lauf dauert so lange wie die Klasse, die zuletzt endet – und das war eine lange, die erst nach einer
/// Viertelminute an die Reihe kam. An der Last ändert das hier nichts: es laufen dieselben Tests mit
/// derselben Zahl von Fäden, nur in anderer Reihenfolge. Die übrigen Klassen behalten die Reihenfolge von
/// xUnit.
/// </para>
/// <para>
/// In die Liste gehört eine Klasse, deren Tests zusammen länger als etwa zehn Sekunden brauchen, die
/// längste zuerst. Fehlt eine, wird der Lauf länger, nicht falsch.
/// </para>
/// </summary>
public sealed class LongClassesFirst : ITestCollectionOrderer
{
    private static readonly Type[] Long =
    [
        typeof(GitChildTests),
        typeof(HubHelloLimitTests),
        typeof(HostLeftoverTests),
        typeof(ProjectGitAnswerTests),
        typeof(WorktreeGitAnswerTests),
        typeof(HubServiceTests),
        typeof(PipeTakenTests),
        typeof(ProjectServiceTests),
        typeof(HostCommandTests),
        typeof(McpSyncTests),
        typeof(ProjectReadOnceTests),
    ];

    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(
        IReadOnlyCollection<TTestCollection> testCollections)
        where TTestCollection : ITestCollection
    {
        var usual = DefaultTestCollectionOrderer.Instance.OrderTestCollections(testCollections);
        return [.. usual.OrderBy(collection => Place(collection.TestCollectionDisplayName))];
    }

    /// <summary>
    /// Der Platz einer Klasse in der Liste; wer nicht darin steht, kommt danach. Jede Klasse ist ihre eigene
    /// Sammlung, und deren Name nennt die Klasse: „Test collection for Namensraum.Klasse (id: …)".
    /// </summary>
    public static int Place(string collection)
    {
        for (var i = 0; i < Long.Length; i++)
        {
            if (collection.Contains(" " + Long[i].FullName + " ", StringComparison.Ordinal))
            {
                return i;
            }
        }

        return Long.Length;
    }
}
