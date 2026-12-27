using VacuumSim.Core.Io;
using VacuumSim.Core.Model;
using VacuumSim.Core.Simulation;

namespace VacuumSim.Core.Logging;

/// <summary>Reproduces a recording on a bus, change by change.</summary>
public sealed class IoLogPlayer
{
    private int _next;

    public IoLogPlayer(IoLog log, IIoBus? bus = null)
    {
        Log = log;
        Bus = bus ?? new IoBus(IoMap.PointsOf(log.System));
        Seek(TimeSpan.Zero);
    }

    public IoLog Log { get; }
    public IIoBus Bus { get; }
    public TimeSpan Position { get; private set; }
    public bool AtEnd => Position >= Log.Duration;

    /// <summary>Jumps to a time in either direction and restores every point's value.</summary>
    public void Seek(TimeSpan time)
    {
        Position = Clamp(time);
        foreach (var p in Bus.Points) Bus.Write(p.Tag, Log.ValueAt(p.Tag, Position));
        _next = Log.IndexAfter(Position);
    }

    /// <summary>Plays forward, applying each recorded change in order.</summary>
    public void Advance(TimeSpan elapsed)
    {
        Position = Clamp(Position + elapsed);
        for (; _next < Log.Entries.Count && Log.Entries[_next].Time <= Position; _next++)
            Bus.Write(Log.Entries[_next].Tag, Log.Entries[_next].Value);
    }

    private TimeSpan Clamp(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t > Log.Duration ? Log.Duration : t;
}

/// <summary>
/// Runs the simulator alongside a recording from a chosen time. It receives the recorded commands but not
/// the recorded readbacks, so the two sets of pressures can be compared.
/// </summary>
public sealed class LogComparison
{
    private static readonly TimeSpan WarmUp = TimeSpan.FromMinutes(10);
    private readonly IoLog _log;
    private readonly HashSet<string> _commands;
    private int _next;

    public LogComparison(IoLog log, TimeSpan start, MaterialLibrary? materials = null)
    {
        _log = log;
        Position = start;
        Simulator = CreateSimulatorAt(log, start, materials);
        _commands = Simulator.Io.Points.Where(p => p.Direction == IoDirection.Command).Select(p => p.Tag).ToHashSet();
        _next = log.IndexAfter(start);
    }

    public VacuumSimulator Simulator { get; }
    public TimeSpan Position { get; private set; }

    public void AdvanceTo(TimeSpan time)
    {
        for (; _next < _log.Entries.Count && _log.Entries[_next].Time <= time; _next++)
        {
            var e = _log.Entries[_next];
            if (!_commands.Contains(e.Tag)) continue;
            Run(e.Time);
            Simulator.Io.Write(e.Tag, e.Value);
        }
        Run(time);
    }

    private void Run(TimeSpan time)
    {
        if (time <= Position) return;
        Simulator.Advance(time - Position);
        Position = time;
    }

    /// <summary>
    /// Builds a simulator in the state the recorded hardware had at a time. Pressures without a gauge and
    /// rotor speeds are not in the log, so they are estimated by simulating the minutes before, held to the
    /// recorded readbacks.
    /// </summary>
    public static VacuumSimulator CreateSimulatorAt(IoLog log, TimeSpan time, MaterialLibrary? materials = null)
    {
        var simulator = new VacuumSimulator(log.System, materials);
        var t = time > WarmUp ? time - WarmUp : TimeSpan.Zero;
        double At(string tag) => log.ValueAt(tag, t);
        var commands = simulator.Io.Points.Where(p => p.Direction == IoDirection.Command).ToList();

        simulator.SeedFrom(At);
        while (t < time)
        {
            var step = time - t < VacuumSimulator.ScanInterval ? time - t : VacuumSimulator.ScanInterval;
            foreach (var p in commands) simulator.Io.Write(p.Tag, At(p.Tag));
            simulator.Advance(step);
            t += step;
            simulator.CorrectFrom(At);
        }
        foreach (var p in commands) simulator.Io.Write(p.Tag, At(p.Tag));
        return simulator;
    }
}
