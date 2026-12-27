using VacuumSim.Core.Io;
using VacuumSim.Core.Logging;
using VacuumSim.Core.Model;
using VacuumSim.Core.Simulation;

namespace VacuumSim.Core.Tests;

public class LoggingTests
{
    /// <summary>Records a short run and also keeps the full bus state at every scan as the reference.</summary>
    private static (string Text, List<(TimeSpan Time, Dictionary<string, double> Values)> Truth, VacuumSimulator Sim) Record(int seconds = 120)
    {
        var sim = new VacuumSimulator(DefaultSystem.Create());
        var text = new StringWriter();
        var truth = new List<(TimeSpan, Dictionary<string, double>)>();
        using (new IoLogRecorder(text, sim.Io, sim.Definition, () => sim.Time))
        {
            sim.Io.Write("RoughPump.Run", 1);
            for (int i = 0; i < seconds * 10; i++)
            {
                if (i == 50) sim.Io.Write("AirLockRough.Open", 1);
                if (i == 400) sim.Io.Write("AirLockRough.Open", 0);
                if (i == 450) { sim.Io.Write("ForelineValve.Open", 1); sim.Io.Write("TurboPump.Run", 1); }
                if (i == 700) sim.Io.Write("SlitValve.Open", 1);
                truth.Add((sim.Time, sim.Io.Points.ToDictionary(p => p.Tag, p => sim.Io.Read(p.Tag))));
                sim.Advance(TimeSpan.FromMilliseconds(100));
            }
        }
        return (text.ToString(), truth, sim);
    }

    private static IoLog Parse(string text) => IoLog.Load(new StringReader(text));

    [Fact]
    public void Playback_reproduces_every_point_exactly_forwards_and_after_seeking()
    {
        var (text, truth, _) = Record();
        var player = new IoLogPlayer(Parse(text));
        Assert.Equal(TimeSpan.FromSeconds(120), player.Log.Duration);

        foreach (var (time, values) in truth)
        {
            player.Advance(time - player.Position);
            foreach (var (tag, value) in values) Assert.Equal(value, player.Bus.Read(tag));
        }
        foreach (int i in new[] { 1100, 3, 701, 700, 0, 449, 451 })
        {
            player.Seek(truth[i].Time);
            foreach (var (tag, value) in truth[i].Values) Assert.Equal(value, player.Bus.Read(tag));
        }
    }

    [Theory]
    [InlineData(0)] [InlineData(20.3)] [InlineData(60)] [InlineData(100)]
    public void Simulating_from_any_point_tracks_the_recording(double start)
    {
        // The recording came from the same simulator, so a faithful hand-over has to agree with it.
        var log = Parse(Record().Text);
        var compare = new LogComparison(log, TimeSpan.FromSeconds(start));
        foreach (double after in new[] { 1.0, 5, 15 })
        {
            var t = TimeSpan.FromSeconds(start + after);
            compare.AdvanceTo(t);
            foreach (var tag in new[] { "Chamber.Pressure", "AirLock.Pressure", "Manifold.Pressure" })
            {
                double ratio = compare.Simulator.Io.Read(tag) / log.ValueAt(tag, t);
                Assert.True(ratio is > 0.97 and < 1.03, $"{tag} at {t}: {ratio}");
            }
        }
    }

    [Fact]
    public void Starting_a_comparison_deep_into_a_log_is_quick_enough_to_do_on_a_seek()
    {
        var log = Parse(Record(700).Text);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _ = new LogComparison(log, TimeSpan.FromSeconds(690));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1.5), $"took {watch.ElapsedMilliseconds} ms");
        Console.WriteLine($"comparison start: {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Comparison_shows_when_hardware_differs_from_the_model()
    {
        var log = Parse(Record().Text);
        log.System.Pumps.Single(p => p.Id == "RoughPump").SpeedLitersPerSecond /= 2;
        var compare = new LogComparison(log, TimeSpan.FromSeconds(60));
        compare.AdvanceTo(TimeSpan.FromSeconds(110));
        Assert.True(compare.Simulator.Io.Read("Chamber.Pressure") > 1.2 * log.ValueAt("Chamber.Pressure", TimeSpan.FromSeconds(110)));
    }

    [Fact]
    public void A_log_cut_off_mid_line_still_opens_but_a_damaged_one_does_not()
    {
        var text = Record(5).Text;
        Assert.NotEmpty(Parse(text.TrimEnd()[..^8]).Entries);
        var lines = text.Split('\n').ToList();
        lines[30] = "{ broken";
        Assert.Contains("Line 31", Assert.Throws<InvalidDataException>(() => Parse(string.Join('\n', lines))).Message);
        Assert.Throws<InvalidDataException>(() => Parse("hello"));
    }

    [Fact]
    public void Hardware_nan_readings_are_recorded()
    {
        var system = DefaultSystem.Create();
        var bus = new IoBus(IoMap.PointsOf(system));
        var text = new StringWriter();
        var now = TimeSpan.Zero;
        using (new IoLogRecorder(text, bus, system, () => now)) { now = TimeSpan.FromSeconds(1); bus.Write("Chamber.Pressure", double.NaN); }
        Assert.True(double.IsNaN(Parse(text.ToString()).ValueAt("Chamber.Pressure", now)));
    }
}
