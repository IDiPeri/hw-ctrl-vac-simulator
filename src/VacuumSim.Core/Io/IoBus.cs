namespace VacuumSim.Core.Io;

public enum IoDirection
{
    /// <summary>Written by the control software, read by the hardware.</summary>
    Command,
    /// <summary>Written by the hardware, read by the control software.</summary>
    Readback,
}

public enum IoValueKind { Bit, Analog }

public sealed record IoPoint(string Tag, IoDirection Direction, IoValueKind Kind, string Description);

public sealed class IoChangedEventArgs(IoPoint point, double value) : EventArgs
{
    public IoPoint Point { get; } = point;
    public double Value { get; } = value;
}

/// <summary>
/// The boundary between control software and hardware. The simulator, a log playback, or an adapter for
/// real hardware can sit behind it; the UI and control code only ever see this.
/// Bits are 0 or 1, analogs are in engineering units.
/// </summary>
public interface IIoBus
{
    IReadOnlyCollection<IoPoint> Points { get; }
    double Read(string tag);
    void Write(string tag, double value);
    /// <summary>Raised on the writing thread, only when a value actually changes.</summary>
    event EventHandler<IoChangedEventArgs>? Changed;
}

public static class IoBusExtensions
{
    public static bool ReadBit(this IIoBus bus, string tag) => bus.Read(tag) != 0;
    public static void WriteBit(this IIoBus bus, string tag, bool value) => bus.Write(tag, value ? 1 : 0);
}

/// <summary>Thread-safe in-memory <see cref="IIoBus"/>.</summary>
public sealed class IoBus : IIoBus
{
    private readonly object _gate = new();
    private readonly Dictionary<string, IoPoint> _points;
    private readonly Dictionary<string, double> _values;

    public IoBus(IEnumerable<IoPoint> points)
    {
        _points = points.ToDictionary(p => p.Tag);
        _values = _points.Keys.ToDictionary(t => t, _ => 0.0);
    }

    public IReadOnlyCollection<IoPoint> Points => _points.Values;
    public event EventHandler<IoChangedEventArgs>? Changed;

    public double Read(string tag)
    {
        lock (_gate) return _values.TryGetValue(tag, out var v) ? v : throw Unknown(tag);
    }

    public void Write(string tag, double value)
    {
        if (!_points.TryGetValue(tag, out var point)) throw Unknown(tag);
        lock (_gate)
        {
            if (_values[tag].Equals(value)) return;
            _values[tag] = value;
        }
        Changed?.Invoke(this, new(point, value));
    }

    private static KeyNotFoundException Unknown(string tag) => new($"There is no IO point '{tag}'.");
}
