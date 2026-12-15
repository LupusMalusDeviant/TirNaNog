using System.Diagnostics;
using TirNaNog.Dienst;
using TirNaNog.Tests.Support;

namespace TirNaNog.Tests;

/// <summary>
/// Tests für den Abfluss selbst, an Lesern, die sich nicht anhalten lassen (Plan 0006, Schritt 40; Vertrag
/// 0006, N37 g). Mit wirklichen Kindprozessen kommt dieser Fall nicht zustande – dort bricht Windows das
/// Lesen ab –, deshalb liest der Abfluss hier aus einer Leitung, die erst endet, wenn der Test sie freigibt.
/// Was mit wirklichen Kindern gilt, prüft <see cref="HostLeftoverTests"/>. Unter Linux liest der Abfluss ohne
/// Faden, und es gibt nichts, worauf er beim Verdrängen wartet; dort laufen diese Tests nicht.
/// </summary>
public sealed class OutputDrainTests
{
    private const string OnlyWindows = "Nur unter Windows liest der Abfluss auf eigenen Fäden, die er anhalten muss.";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Der älteste Befehl hat zwei Leser, und keiner lässt sich anhalten. Das Verdrängen wartet einmal auf
    /// beide zusammen, nicht auf jeden für sich.
    /// </summary>
    [Fact]
    public void Evicting_a_command_whose_readers_do_not_stop_costs_one_deadline_for_both()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var drain = new OutputDrain(1);
        using var stuck = new Held();
        using var next = new Held();
        drain.Take(stuck.Readers());
        Blocked(stuck);

        var watch = Stopwatch.StartNew();
        drain.Take(next.Readers());
        watch.Stop();

        watch.Elapsed.ShouldBeGreaterThan(TimeSpan.FromSeconds(1.5));
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
        Release(drain, stuck, next);
    }

    /// <summary>
    /// Lässt sich keiner der Befehle anhalten, die ein Aufruf verdrängt, kostet das trotzdem eine Frist und
    /// nicht eine Frist und danach noch ein Warten je Leser (aus dem Review vor dem Push, 2026-12-15).
    /// </summary>
    [Fact]
    public void Evicting_many_commands_whose_readers_do_not_stop_still_costs_one_deadline()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        const int Limit = 100;
        var drain = new OutputDrain(Limit);
        var stuck = Enumerable.Range(0, Limit).Select(_ => new Held()).ToArray();
        using var next = new Held();
        foreach (var held in stuck)
        {
            drain.Take(held.Readers());
        }

        Wait.Eventually(() => stuck.All(held => held.Reading == 2), Limits.Answer).ShouldBeTrue();

        var watch = Stopwatch.StartNew();
        drain.Take(next.Readers());
        watch.Stop();
        var reads = drain.Reads;

        watch.Elapsed.ShouldBeGreaterThan(TimeSpan.FromSeconds(1.5));
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
        reads.ShouldBe(2 * Limit);
        Release(drain, [.. stuck, next]);
    }

    /// <summary>
    /// Was sich nicht anhalten ließ, liest weiter und belegt deshalb weiter seinen Platz: mehr Leitungen, als
    /// die Grenze erlaubt, liest der Abfluss auch dann nicht. Ist der Leser doch zu Ende, ist der Platz frei.
    /// </summary>
    [Fact]
    public void A_command_whose_readers_do_not_stop_keeps_its_place_until_they_have_ended()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var drain = new OutputDrain(1);
        using var stuck = new Held();
        using var second = new Held();
        using var third = new Held();
        using var fourth = new Held();
        drain.Take(stuck.Readers());
        Blocked(stuck);
        drain.Reads.ShouldBe(2);

        drain.Take(second.Readers());
        var afterSecond = drain.Reads;
        drain.Take(third.Readers());
        var afterThird = drain.Reads;
        stuck.Release();
        var ended = Wait.Eventually(() => drain.Reads == 0, Limits.Answer);
        drain.Take(fourth.Readers());
        var afterFourth = drain.Reads;

        afterSecond.ShouldBe(2);
        afterThird.ShouldBe(2);
        ended.ShouldBeTrue();
        afterFourth.ShouldBe(2);
        Release(drain, second, third, fourth);
    }

    /// <summary>
    /// Liest der älteste Befehl nur noch mit einem Leser, der sich nicht anhalten lässt, gilt dasselbe: er
    /// behält seinen Platz, bis der Leser zu Ende ist.
    /// </summary>
    [Fact]
    public void One_reader_that_does_not_stop_is_enough_to_keep_the_place()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var drain = new OutputDrain(1);
        using var stuck = new Held();
        using var next = new Held();
        drain.Take([stuck.Readers()[0]]);
        Blocked(stuck, 1);

        drain.Take(next.Readers());

        drain.Reads.ShouldBe(1);
        Release(drain, stuck, next);
    }

    /// <summary>
    /// Zwei Befehle enden zugleich, und keiner der Leser lässt sich anhalten. Der zweite Aufruf kommt, während
    /// der erste noch auf die Leser wartet, die er verdrängt. Auch dann liest der Abfluss danach nicht mehr
    /// Leitungen, als die Grenze erlaubt (Plan 0006, Punkt 48; Vertrag 0006, N37 h).
    /// </summary>
    [Fact]
    public async Task Two_commands_that_end_at_once_do_not_get_past_the_limit()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var drain = new OutputDrain(1);
        using var stuck = new Held();
        using var second = new Held();
        using var third = new Held();
        drain.Take(stuck.Readers());
        Blocked(stuck);

        var first = Task.Run(() => drain.Take(second.Readers()), Cancel);
        await Task.Delay(300, Cancel);
        var other = Task.Run(() => drain.Take(third.Readers()), Cancel);
        await Task.WhenAll(first, other).WaitAsync(Limits.Answer, Cancel);
        var reads = drain.Reads;

        reads.ShouldBe(2);
        Release(drain, stuck, second, third);
    }

    /// <summary>
    /// Wartet, bis die Leser eines Befehls im Lesen stehen. Davor hielte sie schon die Aufforderung an, und
    /// der Test prüfte nicht, was er prüfen soll.
    /// </summary>
    private static void Blocked(Held held, int readers = 2) =>
        Wait.Eventually(() => held.Reading == readers, Limits.Answer).ShouldBeTrue();

    /// <summary>Gibt alle Leitungen frei und wartet, bis der Abfluss nichts mehr liest.</summary>
    private static void Release(OutputDrain drain, params Held[] all)
    {
        foreach (var held in all)
        {
            held.Release();
        }

        Wait.Eventually(() => drain.Reads == 0, Limits.Answer).ShouldBeTrue();
    }

    /// <summary>
    /// Die zwei Ausgaben eines Befehls, dessen Kind sie offen hält und nichts schreibt. Der Abfluss bekommt
    /// keinen Griff, an dem er das Lesen abbrechen könnte: zu Ende ist es erst mit <see cref="Release"/>.
    /// </summary>
    private sealed class Held : IDisposable
    {
        private readonly ManualResetEventSlim _released = new();
        private int _reading;

        /// <summary>Wie viele der Leser schon im Lesen stehen, aus dem sie erst <see cref="Release"/> holt.</summary>
        public int Reading => Volatile.Read(ref _reading);

        public StreamReader[] Readers() => [new StreamReader(new Open(this)), new StreamReader(new Open(this))];

        public void Release() => _released.Set();

        public void Dispose()
        {
            _released.Set();
        }

        private sealed class Open(Held held) : Stream
        {
            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                Interlocked.Increment(ref held._reading);
                held._released.Wait();
                return 0;
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
