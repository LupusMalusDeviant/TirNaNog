using TirNaNog.Tests.Support;
using Xunit.Sdk;

namespace TirNaNog.Tests;

/// <summary>
/// Tests dafür, dass die Testklassen, die am längsten warten, zuerst beginnen (Plan 0006, Schritt 34;
/// <see cref="LongClassesFirst"/>). Die Reihenfolge hängt am Namen, den xUnit der Sammlung einer Klasse
/// gibt; ändert er sich, wird der Lauf wieder länger, ohne dass etwas rot würde – außer hier. Als Vorlage
/// dient deshalb der wirkliche Name der Sammlung, in der dieser Test läuft.
/// </summary>
public sealed class TestOrderTests
{
    private static ITestCollection Own => TestContext.Current.TestCollection.ShouldNotBeNull();

    [Fact]
    public void The_long_classes_start_first_in_the_order_of_the_list_and_the_others_after_them()
    {
        var hello = Named(typeof(HubHelloLimitTests).FullName!);
        var child = Named(typeof(GitChildTests).FullName!);

        var ordered = new LongClassesFirst().OrderTestCollections<ITestCollection>([Own, hello, child]);

        ordered.Select(collection => collection.TestCollectionDisplayName).ShouldBe(
            [child.TestCollectionDisplayName, hello.TestCollectionDisplayName, Own.TestCollectionDisplayName]);
    }

    [Fact]
    public void A_class_whose_name_only_begins_like_a_long_one_is_not_moved_forward()
    {
        var other = Named(typeof(GitChildTests).FullName + "Mehr");
        var child = Named(typeof(GitChildTests).FullName!);

        LongClassesFirst.Place(other.TestCollectionDisplayName)
            .ShouldBe(LongClassesFirst.Place(Own.TestCollectionDisplayName));
        LongClassesFirst.Place(child.TestCollectionDisplayName).ShouldBe(0);
    }

    /// <summary>Die Sammlung dieser Klasse, als wäre sie die einer anderen: derselbe Aufbau des Namens.</summary>
    private static Renamed Named(string className)
    {
        var mine = typeof(TestOrderTests).FullName!;
        Own.TestCollectionDisplayName.ShouldContain(mine);
        return new Renamed(Own, Own.TestCollectionDisplayName.Replace(mine, className, StringComparison.Ordinal), className);
    }

    private sealed class Renamed(ITestCollection real, string name, string id) : ITestCollection
    {
        public ITestAssembly TestAssembly => real.TestAssembly;

        public string? TestCollectionClassName => real.TestCollectionClassName;

        public string TestCollectionDisplayName => name;

        public IReadOnlyDictionary<string, IReadOnlyCollection<string>> Traits => real.Traits;

        public string UniqueID => real.UniqueID + id;
    }
}
