using System.Windows;
using System.Windows.Media;
using VacuumSim.Core.Io;
using VacuumSim.Core.Model;

namespace VacuumSim.App.ViewModels;

/// <summary>A system laid out for drawing, with every item bound to one IO bus.</summary>
public sealed class CanvasViewModel : IDisposable
{
    /// <summary>Canvas units per cube root of a litre, so drawn sizes follow real linear sizes.</summary>
    private const double UnitsPerRootLiter = 30;
    private const double Margin = 60;

    private readonly IIoBus _bus;

    public CanvasViewModel(SystemDefinition system, IIoBus bus, ICanvasHost host)
    {
        _bus = bus;
        var nodes = new Dictionary<string, Rect>();
        var positions = Positions(system);

        foreach (var v in system.Volumes) nodes[v.Id] = VolumeBounds(v, positions[v]);
        foreach (var s in system.Sources) nodes[s.Id] = Around(positions[s], s.Layout?.Width ?? 90, s.Layout?.Height ?? 50);

        foreach (var c in system.Connections)
        {
            var at = c.Layout is null ? Middle(nodes[c.From], nodes[c.To]) : positions[c];
            var pipe = new PipeViewModel(Route(nodes[c.From], at, nodes[c.To]));
            Pipes.Add(pipe);
            if (c.Valve is null) continue;
            var target = nodes[c.To];
            Components.Add(new ValveViewModel(c, Around(at, 44, 44), pipe, bus, host)
            {
                IsVertical = at.X > target.Left && at.X < target.Right && !(at.Y > target.Top && at.Y < target.Bottom),
            });
        }
        foreach (var p in system.Pumps)
        {
            var pipe = new PipeViewModel(Route(nodes[p.Inlet], positions[p], nodes[p.Exhaust]));
            Pipes.Add(pipe);
            Components.Add(new PumpViewModel(p, Around(positions[p], 60, 60), pipe, bus, host));
        }
        // Volumes go first so valves and pumps stay clickable on top of them.
        for (int i = 0; i < system.Volumes.Count; i++) Components.Insert(i, new VolumeViewModel(system.Volumes[i], nodes[system.Volumes[i].Id], bus, host));
        foreach (var s in system.Sources) Components.Insert(0, new SourceViewModel(s, nodes[s.Id], bus, host));

        Width = Components.Select(c => c.Bounds.Right).DefaultIfEmpty(0).Max() + 2 * Margin;
        Height = Components.Select(c => c.Bounds.Bottom).DefaultIfEmpty(0).Max() + Margin;
        _bus.Changed += OnIoChanged;
    }

    public List<ComponentViewModel> Components { get; } = [];
    public List<PipeViewModel> Pipes { get; } = [];
    public double Width { get; }
    public double Height { get; }

    private void OnIoChanged(object? sender, IoChangedEventArgs e) { foreach (var c in Components) c.OnIoChanged(e.Point.Tag); }

    public void OnModeChanged() { foreach (var c in Components) c.OnModeChanged(); }

    public void ShowSimulated(IIoBus? simulated) { foreach (var v in Components.OfType<VolumeViewModel>()) v.ShowSimulated(simulated); }

    public void Dispose() => _bus.Changed -= OnIoChanged;

    // ------------------------------------------------------------ geometry

    private static Rect Around(Point c, double w, double h) => new(c.X - w / 2, c.Y - h / 2, w, h);
    private static Point Middle(Rect a, Rect b) => new((a.Left + a.Right + b.Left + b.Right) / 4, (a.Top + a.Bottom + b.Top + b.Bottom) / 4);

    private static Rect VolumeBounds(VolumeDefinition v, Point centre)
    {
        double side = UnitsPerRootLiter * Math.Cbrt(v.VolumeLiters), aspect = v.Layout?.AspectRatio is > 0 and { } a ? a : 1;
        return Around(centre, v.Layout?.Width ?? side * Math.Sqrt(aspect), v.Layout?.Height ?? side / Math.Sqrt(aspect));
    }

    /// <summary>Layout positions, with a simple grid for components of files that have none.</summary>
    private static Dictionary<ComponentDefinition, Point> Positions(SystemDefinition s)
    {
        var result = new Dictionary<ComponentDefinition, Point>();
        double y = s.Components.Where(c => c.Layout is not null).Select(c => c.Layout!.Y + 150).DefaultIfEmpty(0).Max();
        foreach (var row in new[] { s.Sources.Cast<ComponentDefinition>(), s.Volumes, s.Pumps, s.Connections })
        {
            double x = 0, height = 100;
            foreach (var c in row)
            {
                if (c.Layout is { } l) { result[c] = new(l.X, l.Y); continue; }
                double size = c is VolumeDefinition v ? Math.Max(120, UnitsPerRootLiter * Math.Cbrt(v.VolumeLiters)) : 120;
                height = Math.Max(height, size);
                result[c] = new(x + 60 + size / 2, y + 60 + size / 2);
                x += size + 80;
            }
            if (x > 0) y += height + 60;
        }
        return result;
    }

    private static Geometry Route(Rect from, Point via, Rect to)
    {
        var g = new GeometryGroup();
        Add(from); Add(to);
        g.Freeze();
        return g;

        void Add(Rect r)
        {
            // Straight across or down where possible, otherwise one right-angle bend.
            var points = new List<Point> { via };
            if (via.X >= r.Left && via.X <= r.Right) points.Add(new(via.X, via.Y > r.Bottom ? r.Bottom : r.Top));
            else if (via.Y >= r.Top && via.Y <= r.Bottom) points.Add(new(via.X > r.Right ? r.Right : r.Left, via.Y));
            else
            {
                double x = (r.Left + r.Right) / 2;
                points.Add(new(x, via.Y));
                points.Add(new(x, via.Y > r.Bottom ? r.Bottom : r.Top));
            }
            g.Children.Add(new PathGeometry([new PathFigure(points[0], [new PolyLineSegment(points.Skip(1), true)], false)]));
        }
    }
}
