using VacuumSim.Core.Model;

namespace VacuumSim.Core.Simulation;

/// <summary>Throughput (Torr·L/s) = Forward·inlet − Reverse·exhaust − Offset.</summary>
public readonly record struct PumpFlow(double Forward, double Reverse, double Offset);

public interface IPumpModel
{
    /// <summary>Rotor speed, or the equivalent readiness for pumps without one; 0 to 1.</summary>
    double SpeedFraction { get; set; }
    bool Ready { get; }
    bool GettingToSpeed { get; }
    bool Braking { get; }
    void Advance(double seconds, bool run, double inletTorr, double exhaustTorr);
    PumpFlow Flow(double inletTorr, double exhaustTorr);
}

/// <summary>Maps pump definitions to behaviour.</summary>
public static class PumpModelFactory
{
    private static readonly Dictionary<Type, Func<PumpDefinition, IPumpModel>> Creators = [];

    static PumpModelFactory()
    {
        Register<RoughPumpDefinition>(d => new RoughPumpModel(d));
        Register<TurboPumpDefinition>(d => new TurboPumpModel(d));
    }

    public static void Register<T>(Func<T, IPumpModel> create) where T : PumpDefinition
    {
        lock (Creators) Creators[typeof(T)] = d => create((T)d);
    }

    public static IPumpModel Create(PumpDefinition definition)
    {
        lock (Creators)
            return Creators.TryGetValue(definition.GetType(), out var create)
                ? create(definition)
                : throw new NotSupportedException($"No simulation model is registered for {definition.GetType().Name}.");
    }
}

/// <summary>Shared run-up, ready and braking behaviour.</summary>
public abstract class RotatingPumpModel(PumpDefinition definition) : IPumpModel
{
    public const double ReadyFraction = 0.95;
    private bool _run;

    public double SpeedFraction { get; set; }
    public bool Ready => _run && SpeedFraction >= ReadyFraction;
    public bool GettingToSpeed => _run && SpeedFraction < ReadyFraction;
    public bool Braking => !_run && SpeedFraction > 0;

    /// <summary>Fraction of full speed the motor can hold against the gas at the inlet.</summary>
    protected virtual double AttainableSpeed(double inletTorr) => 1;
    /// <summary>Extra slowdown from gas friction, fraction per second.</summary>
    protected virtual double GasDragRate(double inletTorr) => 0;

    public void Advance(double seconds, bool run, double inletTorr, double exhaustTorr)
    {
        _run = run;
        double target = run ? AttainableSpeed(inletTorr) : 0;
        if (target >= SpeedFraction)
            SpeedFraction = Math.Min(target, SpeedFraction + Ramp(seconds, definition.SpinUpSeconds));
        else
            SpeedFraction = Math.Max(target, SpeedFraction - Ramp(seconds, definition.SpinDownSeconds) - seconds * GasDragRate(inletTorr));
    }

    private static double Ramp(double seconds, double full) => full <= 0 ? 1 : seconds / full;

    public abstract PumpFlow Flow(double inletTorr, double exhaustTorr);
}

/// <summary>Constant volume speed down to an ultimate pressure. Valved shut when stopped.</summary>
public sealed class RoughPumpModel(RoughPumpDefinition d) : RotatingPumpModel(d)
{
    public override PumpFlow Flow(double inletTorr, double exhaustTorr)
    {
        double s = d.SpeedLitersPerSecond * SpeedFraction;
        return new(s, 0, s * d.UltimatePressureTorr);
    }
}

/// <summary>
/// Full speed only in molecular flow, with a compression ratio that grows exponentially with rotor speed
/// and collapses when the foreline pressure is too high. Stopped, it is just a restriction, so a chamber
/// can be rough pumped through it, and it leaks back if its foreline is vented.
/// </summary>
public sealed class TurboPumpModel(TurboPumpDefinition d) : RotatingPumpModel(d)
{
    private const double StoppedConductanceFraction = 0.1;
    // Caps throughput at speed x this: about 20 Torr·L/s for a 2000 L/s pump, typical of the class.
    private const double InletRollOffTorr = 0.01;
    private const double DragTorr = 2;

    protected override double AttainableSpeed(double inletTorr) => 1 / (1 + inletTorr / DragTorr);
    protected override double GasDragRate(double inletTorr) => 0.2 * inletTorr / (inletTorr + DragTorr);

    public override PumpFlow Flow(double inletTorr, double exhaustTorr)
    {
        double stopped = StoppedConductanceFraction * d.SpeedLitersPerSecond;
        // The blades only pump gas whose molecules reach them without colliding with each other.
        double molecular = SpeedFraction / (1 + inletTorr / InletRollOffTorr);
        double s = stopped + (d.SpeedLitersPerSecond - stopped) * molecular;
        double x = exhaustTorr / d.MaxForelinePressureTorr;
        double compression = Math.Exp(molecular * Math.Log(d.CompressionRatio) / (1 + x * x));
        return new(s, s / compression, 0);
    }
}
