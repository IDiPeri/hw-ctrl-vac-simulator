using VacuumSim.Core.Io;
using VacuumSim.Core.Model;

namespace VacuumSim.Core.Simulation;

/// <summary>
/// Simulated hardware. Reads commands from an <see cref="IIoBus"/> and writes readbacks to it, exactly
/// where real hardware would sit. Time only moves when <see cref="Advance"/> is called, so results do not
/// depend on wall-clock speed and tests can run as fast as the CPU allows. Not thread-safe.
/// </summary>
public sealed class VacuumSimulator
{
    public static readonly TimeSpan Step = TimeSpan.FromMilliseconds(20);
    /// <summary>How often readbacks are refreshed on the bus.</summary>
    public static readonly TimeSpan ScanInterval = TimeSpan.FromMilliseconds(100);

    private const int MaxIterations = 6;
    private static readonly double Dt = Step.TotalSeconds;

    private sealed class ValveUnit(ConnectionDefinition c)
    {
        public readonly ValveDefinition Definition = c.Valve!;
        public double Position;

        public void Advance(IIoBus io)
        {
            if (DeviceIo.RequestedPosition(io, Definition.Io) is not { } open) return;
            double move = Definition.TravelTimeSeconds <= 0 ? 1 : Dt / Definition.TravelTimeSeconds;
            // Snap within rounding error, so a sensor makes on the expected step.
            Position += open ? move : -move;
            if (Position > 1 - 1e-9) Position = 1;
            if (Position < 1e-9) Position = 0;
        }
    }

    private sealed record Path(ConnectionDefinition Definition, int From, int To, double TemperatureK, ValveUnit? Valve);
    private sealed record PumpUnit(PumpDefinition Definition, int Inlet, int Exhaust, IPumpModel Model);

    private readonly IOutgassingModel _outgassing;
    private readonly int _n;                 // simulated volumes come first, then fixed-pressure sources
    private readonly Dictionary<string, int> _index = [];
    private readonly double[] _p, _guess, _next, _load, _b;
    private readonly double[,] _a;
    private readonly Path[] _paths;
    private readonly PumpUnit[] _pumps;
    private readonly Dictionary<string, double> _forced = [];
    private TimeSpan _pending;

    public VacuumSimulator(SystemDefinition system, MaterialLibrary? materials = null, IIoBus? io = null, IOutgassingModel? outgassing = null)
    {
        materials ??= MaterialLibrary.BuiltIn;
        var errors = SystemValidator.Validate(system, materials);
        if (errors.Count > 0) throw new ArgumentException("Invalid system definition: " + string.Join(" ", errors), nameof(system));

        Definition = system;
        Io = io ?? new IoBus(IoMap.PointsOf(system));
        _outgassing = outgassing ?? new ConstantOutgassing(materials);
        _n = system.Volumes.Count;

        int nodes = _n + system.Sources.Count;
        _p = new double[nodes]; _guess = new double[nodes]; _next = new double[nodes];
        _load = new double[_n]; _b = new double[_n]; _a = new double[_n, _n];
        for (int i = 0; i < _n; i++) { _index[system.Volumes[i].Id] = i; _p[i] = system.Volumes[i].InitialPressureTorr; }
        for (int i = 0; i < system.Sources.Count; i++) { _index[system.Sources[i].Id] = _n + i; _p[_n + i] = system.Sources[i].PressureTorr; }

        _paths = system.Connections.Select(c => new Path(c, _index[c.From], _index[c.To],
            (TemperatureOf(_index[c.From]) + TemperatureOf(_index[c.To])) / 2 + 273.15, c.Valve is null ? null : new ValveUnit(c))).ToArray();
        _pumps = system.Pumps.Select(p => new PumpUnit(p, _index[p.Inlet], _index[p.Exhaust], PumpModelFactory.Create(p))).ToArray();

        foreach (var v in Valves)
        {
            v.Position = v.Definition.InitiallyOpen ? 1 : 0;
            DeviceIo.RequestValve(Io, v.Definition.Io, v.Definition.InitiallyOpen);
        }
        foreach (var pump in _pumps)
        {
            DeviceIo.RequestPump(Io, pump.Definition.Io, pump.Definition.InitiallyOn);
            pump.Model.SpeedFraction = pump.Definition.InitiallyOn ? 1 : 0;
            pump.Model.Advance(0, pump.Definition.InitiallyOn, _p[pump.Inlet], _p[pump.Exhaust]);
        }
        PublishReadbacks();
    }

    public SystemDefinition Definition { get; }
    public IIoBus Io { get; }
    /// <summary>Simulated time since construction.</summary>
    public TimeSpan Time { get; private set; }

    private IEnumerable<ValveUnit> Valves => _paths.Where(p => p.Valve is not null).Select(p => p.Valve!);

    /// <summary>The actual pressure in a volume or source, whether or not it has a gauge.</summary>
    public double PressureOf(string id) => _p[_index[id]];

    public void SetPressure(string volumeId, double torr)
    {
        int i = _index[volumeId];
        if (i >= _n) throw new ArgumentException($"'{volumeId}' is a constant pressure source.", nameof(volumeId));
        _p[i] = torr;
    }

    public double PumpSpeedFraction(string pumpId) => _pumps.Single(p => p.Definition.Id == pumpId).Model.SpeedFraction;

    /// <summary>
    /// Fault injection: holds a readback at a value whatever the simulation does, e.g. 0 on a pressure to
    /// unplug its gauge, or 1 on both valve sensors.
    /// </summary>
    public void ForceReadback(string tag, double value)
    {
        if (!Io.Points.Any(p => p.Tag == tag && p.Direction == IoDirection.Readback))
            throw new ArgumentException($"'{tag}' is not a readback.", nameof(tag));
        _forced[tag] = value;
        Io.Write(tag, value);
    }

    public void ReleaseReadback(string tag) { if (_forced.Remove(tag)) PublishReadbacks(); }

    /// <summary>Moves simulated time forward. Remainders smaller than a step carry over to the next call.</summary>
    public void Advance(TimeSpan elapsed)
    {
        for (_pending += elapsed; _pending >= Step; _pending -= Step)
        {
            StepOnce();
            Time += Step;
            if (Time.Ticks % ScanInterval.Ticks == 0) PublishReadbacks();
        }
    }

    /// <summary>Advances until the condition holds, checking once per scan. Returns false on timeout.</summary>
    public bool RunUntil(Func<bool> condition, TimeSpan timeout)
    {
        for (var end = Time + timeout; Time < end; Advance(ScanInterval))
            if (condition()) return true;
        return condition();
    }

    private double TemperatureOf(int node) =>
        (node < _n ? Definition.Volumes[node].TemperatureC : null) ?? Definition.DefaultTemperatureC;

    private void StepOnce()
    {
        foreach (var v in Valves) v.Advance(Io);
        foreach (var u in _pumps) u.Model.Advance(Dt, Io.ReadBit(u.Definition.Io.Run.Tag), _p[u.Inlet], _p[u.Exhaust]);
        for (int i = 0; i < _n; i++)
            _load[i] = _outgassing.GasLoad(Definition.Volumes[i], _p[i], TemperatureOf(i), Dt);

        // Backward Euler: a slit valve can equalise an air lock in under a millisecond, which would make an
        // explicit method unstable at any useful step. Conductances depend on pressure, so iterate on them.
        Array.Copy(_p, _guess, _p.Length);
        Array.Copy(_p, _next, _p.Length);
        for (int iteration = 0; iteration < MaxIterations; iteration++)
        {
            Assemble();
            Solve();
            double change = 0;
            for (int i = 0; i < _n; i++)
            {
                change = Math.Max(change, Math.Abs(_next[i] - _guess[i]) / Math.Max(_next[i], 1e-15));
                _guess[i] = (_guess[i] + _next[i]) / 2;
            }
            if (change < 1e-6) break;
        }
        Array.Copy(_next, _p, _n);
    }

    private void Assemble()
    {
        Array.Clear(_a);
        for (int i = 0; i < _n; i++)
        {
            double c = Definition.Volumes[i].VolumeLiters / Dt;
            _a[i, i] = c;
            _b[i] = c * _p[i] + _load[i];
        }
        foreach (var path in _paths)
        {
            double open = path.Valve?.Position ?? 1;
            if (open <= 0) continue; // closed: not part of the system
            var d = path.Definition;
            double p1 = _guess[path.From], p2 = _guess[path.To];
            double c = open * (d.IsSlot
                ? Conductance.Slot(d.SlotWidthCm!.Value, d.SlotHeightCm!.Value, d.EffectiveLengthCm, p1, p2, path.TemperatureK)
                : Conductance.Round(d.DiameterCm!.Value, d.EffectiveLengthCm, p1, p2, path.TemperatureK));
            AddFlow(path.From, path.To, c, c, 0);
        }
        foreach (var u in _pumps)
        {
            var f = u.Model.Flow(_guess[u.Inlet], _guess[u.Exhaust]);
            AddFlow(u.Inlet, u.Exhaust, f.Forward, f.Reverse, f.Offset);
        }
    }

    /// <summary>Adds a flow of forward·P(from) − reverse·P(to) − offset from one node to the other.</summary>
    private void AddFlow(int from, int to, double forward, double reverse, double offset)
    {
        if (from < _n)
        {
            _a[from, from] += forward;
            if (to < _n) _a[from, to] -= reverse; else _b[from] += reverse * _p[to];
            _b[from] += offset;
        }
        if (to < _n)
        {
            _a[to, to] += reverse;
            if (from < _n) _a[to, from] -= forward; else _b[to] += forward * _p[from];
            _b[to] -= offset;
        }
    }

    // Gaussian elimination. The matrix is column diagonally dominant, so no pivoting is needed.
    private void Solve()
    {
        for (int k = 0; k < _n; k++)
            for (int i = k + 1; i < _n; i++)
            {
                if (_a[i, k] == 0) continue;
                double m = _a[i, k] / _a[k, k];
                for (int j = k + 1; j < _n; j++) _a[i, j] -= m * _a[k, j];
                _b[i] -= m * _b[k];
            }
        for (int i = _n - 1; i >= 0; i--)
        {
            double sum = _b[i];
            for (int j = i + 1; j < _n; j++) sum -= _a[i, j] * _next[j];
            _next[i] = Math.Max(0, sum / _a[i, i]);
        }
    }

    private void PublishReadbacks()
    {
        void Publish(IoPointDefinition? point, double value)
        {
            if (point is not null) Io.Write(point.Tag, _forced.TryGetValue(point.Tag, out var forced) ? forced : value);
        }
        for (int i = 0; i < _n; i++)
            if (Definition.Volumes[i].Gauge is { } g) Publish(g.Pressure, Math.Clamp(_p[i], g.RangeMinTorr, g.RangeMaxTorr));
        foreach (var v in Valves)
        {
            Publish(v.Definition.Io.OpenedSensor, v.Position >= 1 ? 1 : 0);
            Publish(v.Definition.Io.ClosedSensor, v.Position <= 0 ? 1 : 0);
        }
        foreach (var u in _pumps)
        {
            Publish(u.Definition.Io.Ready, u.Model.Ready ? 1 : 0);
            Publish(u.Definition.Io.GettingToSpeed, u.Model.GettingToSpeed ? 1 : 0);
            Publish(u.Definition.Io.Braking, u.Model.Braking ? 1 : 0);
        }
    }

    // ------------------------------------------------------------ following recorded hardware

    /// <summary>Starts from what a set of IO values says about the hardware.</summary>
    internal void SeedFrom(Func<string, double> read)
    {
        foreach (var point in Io.Points.Where(p => p.Direction == IoDirection.Command)) Io.Write(point.Tag, read(point.Tag));
        foreach (var v in Valves)
        {
            var io = v.Definition.Io;
            if (io.OpenedSensor is { } o && read(o.Tag) != 0) v.Position = 1;
            else if (io.ClosedSensor is { } c && read(c.Tag) != 0) v.Position = 0;
            else if (DeviceIo.RequestedPosition(Io, io) is { } open) v.Position = open ? 1 : 0;
        }
        foreach (var u in _pumps)
        {
            var io = u.Definition.Io;
            bool Bit(IoPointDefinition? p) => p is not null && read(p.Tag) != 0;
            bool run = read(io.Run.Tag) != 0;
            u.Model.SpeedFraction = Bit(io.Ready) ? 1 : Bit(io.GettingToSpeed) || Bit(io.Braking) ? 0.5 : run && io.Ready is null ? 1 : 0;
            u.Model.Advance(0, run, 0, 0);
        }
        foreach (var v in Definition.Volumes) CorrectPressure(v, read);
        PublishReadbacks();
    }

    /// <summary>Pulls gauged pressures and pump speeds to recorded readbacks, leaving the rest as simulated.</summary>
    internal void CorrectFrom(Func<string, double> read)
    {
        foreach (var v in Definition.Volumes) CorrectPressure(v, read);
        foreach (var u in _pumps)
        {
            if (u.Definition.Io.Ready is not { } ready) continue;
            const double limit = RotatingPumpModel.ReadyFraction;
            u.Model.SpeedFraction = read(ready.Tag) != 0 ? Math.Max(limit, u.Model.SpeedFraction) : Math.Min(limit - 1e-6, u.Model.SpeedFraction);
        }
        PublishReadbacks();
    }

    private void CorrectPressure(VolumeDefinition v, Func<string, double> read)
    {
        if (v.Gauge is not { } g) return;
        double torr = read(g.Pressure.Tag);
        int i = _index[v.Id];
        switch (DeviceIo.ReadGauge(torr, g).State)
        {
            case GaugeState.Normal: _p[i] = torr; break;
            // Off scale only bounds the pressure.
            case GaugeState.UnderRange: _p[i] = Math.Min(_p[i], g.RangeMinTorr); break;
            case GaugeState.OverRange: _p[i] = Math.Max(_p[i], g.RangeMaxTorr); break;
        }
    }
}
