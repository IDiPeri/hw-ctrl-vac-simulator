using VacuumSim.Core.Model;

namespace VacuumSim.Core.Io;

/// <summary>Lists the IO points a system definition declares.</summary>
public static class IoMap
{
    public static IReadOnlyList<IoPoint> PointsOf(SystemDefinition s)
    {
        var points = new List<IoPoint>();
        void Add(IoPointDefinition? p, IoDirection d, string text, IoValueKind kind = IoValueKind.Bit)
        {
            if (p is not null) points.Add(new(p.Tag, d, kind, text));
        }
        foreach (var v in s.Volumes)
            Add(v.Gauge?.Pressure, IoDirection.Readback, $"{v.DisplayName} pressure (Torr)", IoValueKind.Analog);
        foreach (var c in s.Connections.Where(c => c.Valve is not null))
        {
            var io = c.Valve!.Io;
            Add(io.Open, IoDirection.Command, $"{c.DisplayName} open");
            Add(io.Close, IoDirection.Command, $"{c.DisplayName} close");
            Add(io.OpenedSensor, IoDirection.Readback, $"{c.DisplayName} opened sensor");
            Add(io.ClosedSensor, IoDirection.Readback, $"{c.DisplayName} closed sensor");
        }
        foreach (var p in s.Pumps)
        {
            Add(p.Io.Run, IoDirection.Command, $"{p.DisplayName} run");
            Add(p.Io.Ready, IoDirection.Readback, $"{p.DisplayName} ready");
            Add(p.Io.GettingToSpeed, IoDirection.Readback, $"{p.DisplayName} getting to speed");
            Add(p.Io.Braking, IoDirection.Readback, $"{p.DisplayName} braking");
        }
        return points;
    }
}
