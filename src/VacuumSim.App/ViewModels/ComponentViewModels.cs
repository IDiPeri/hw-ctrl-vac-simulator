using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VacuumSim.Core.Io;
using VacuumSim.Core.Model;

namespace VacuumSim.App.ViewModels;

/// <summary>What the canvas items need from the application: the current mode and a way to edit.</summary>
public interface ICanvasHost
{
    /// <summary>True while a live simulation accepts hardware commands.</summary>
    bool CanOperate { get; }
    /// <summary>True in configuration mode.</summary>
    bool CanConfigure { get; }
    void Configure(ComponentDefinition component);
}

public enum Tone { Off, Good, Busy, Warning, Fault }

/// <summary>A component drawn on the canvas. X and Y are its top left corner.</summary>
public abstract partial class ComponentViewModel : ObservableObject
{
    private readonly ICanvasHost _host;
    private readonly HashSet<string> _tags;

    protected ComponentViewModel(ComponentDefinition definition, Rect bounds, IIoBus bus, ICanvasHost host, params IoPointDefinition?[] points)
    {
        (_host, Bus, Bounds, Definition) = (host, bus, bounds, definition);
        _tags = points.Where(p => p is not null).Select(p => p!.Tag).ToHashSet();
        ConfigureCommand = new RelayCommand(() => _host.Configure(Definition), () => _host.CanConfigure);
    }

    protected IIoBus Bus { get; }
    protected bool CanOperate => _host.CanOperate;
    public ComponentDefinition Definition { get; }
    public string Name => Definition.DisplayName;
    public Rect Bounds { get; }
    public double X => Bounds.X;
    public double Y => Bounds.Y;
    public double Width => Bounds.Width;
    public double Height => Bounds.Height;
    public IRelayCommand ConfigureCommand { get; }

    /// <summary>The IO points behind this item with their live values, for the tooltip.</summary>
    public string IoSummary => _tags.Count == 0 ? "No IO points"
        : string.Join("\n", _tags.Select(t => $"{t} = {Bus.Read(t).ToString("G6", System.Globalization.CultureInfo.InvariantCulture)}"));

    public void OnIoChanged(string tag) { if (_tags.Contains(tag)) Refresh(); }

    public virtual void Refresh() => OnPropertyChanged(nameof(IoSummary));

    public virtual void OnModeChanged() => ConfigureCommand.NotifyCanExecuteChanged();
}

public sealed class SourceViewModel(SourceDefinition d, Rect bounds, IIoBus bus, ICanvasHost host) : ComponentViewModel(d, bounds, bus, host)
{
    public bool IsRoom => d.Kind == SourceKind.Atmosphere;
    public string Label => d.Gas;
    public string PressureText => $"{DeviceIo.Format(d.PressureTorr)} Torr";
}

public sealed partial class VolumeViewModel : ComponentViewModel
{
    private readonly VolumeDefinition _d;

    public VolumeViewModel(VolumeDefinition d, Rect bounds, IIoBus bus, ICanvasHost host) : base(d, bounds, bus, host, d.Gauge?.Pressure)
    {
        _d = d;
        Refresh();
    }

    [ObservableProperty] private string _reading = "";
    [ObservableProperty] private Tone _readingTone;
    [ObservableProperty] private Brush _fill = Brushes.Transparent;
    /// <summary>What the simulator predicts while a recording plays, or null.</summary>
    [ObservableProperty] private string? _simulatedReading;

    public bool HasGauge => _d.Gauge is not null;
    public bool IsManifold => _d is ManifoldDefinition;
    public string Summary => $"{_d.VolumeLiters:0.##} L";
    /// <summary>Room for the gauge and name inside the drawn rectangle.</summary>
    public bool IsLarge => Width >= 180 && Height >= 120;

    public override void Refresh()
    {
        base.Refresh();
        if (_d.Gauge is not { } g) { Fill = PressureBrush(null); return; }
        double torr = Bus.Read(g.Pressure.Tag);
        var s = DeviceIo.ReadGauge(torr, g);
        Reading = s.Text;
        ReadingTone = s.State switch
        {
            GaugeState.Normal => Tone.Good,
            GaugeState.Unplugged or GaugeState.Invalid => Tone.Fault,
            _ => Tone.Warning,
        };
        Fill = PressureBrush(s.State is GaugeState.Unplugged or GaugeState.Invalid ? null : torr);
    }

    public void ShowSimulated(IIoBus? simulated) =>
        SimulatedReading = simulated is null || _d.Gauge is not { } g ? null : DeviceIo.ReadGauge(simulated.Read(g.Pressure.Tag), g).Text;

    // Shades from slate at atmosphere to deep blue at high vacuum, on a log scale.
    private static SolidColorBrush PressureBrush(double? torr)
    {
        if (torr is null) return Frozen(Color.FromRgb(0x22, 0x26, 0x2E));
        double x = Math.Clamp((Math.Log10(Math.Max(torr.Value, 1e-9)) + 8) / 11, 0, 1);
        static byte Mix(int vacuum, int air, double x) => (byte)(vacuum + (air - vacuum) * x);
        return Frozen(Color.FromRgb(Mix(0x10, 0x3A, x), Mix(0x22, 0x42, x), Mix(0x48, 0x50, x)));
    }

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
}

/// <summary>The line of a connection or pump, and the valve on it if there is one.</summary>
public sealed partial class PipeViewModel(Geometry geometry) : ObservableObject
{
    public Geometry Geometry { get; } = geometry;
    [ObservableProperty] private bool _isOpen = true;
}

public sealed partial class ValveViewModel : ComponentViewModel
{
    private readonly ConnectionDefinition _d;
    private readonly PipeViewModel _pipe;

    public ValveViewModel(ConnectionDefinition d, Rect bounds, PipeViewModel pipe, IIoBus bus, ICanvasHost host)
        : base(d, bounds, bus, host, d.Valve!.Io.Open, d.Valve.Io.Close, d.Valve.Io.OpenedSensor, d.Valve.Io.ClosedSensor)
    {
        (_d, _pipe) = (d, pipe);
        OpenCommand = new RelayCommand(() => DeviceIo.RequestValve(Bus, d.Valve.Io, true), () => CanOperate);
        CloseCommand = new RelayCommand(() => DeviceIo.RequestValve(Bus, d.Valve.Io, false), () => CanOperate);
        Refresh();
    }

    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private Tone _tone;
    [ObservableProperty] private ValveState _state;

    public ValveKind Kind => _d.Valve!.Kind;
    /// <summary>True when the gas path through the valve runs up and down.</summary>
    public bool IsVertical { get; init; }
    public IRelayCommand OpenCommand { get; }
    public IRelayCommand CloseCommand { get; }

    public override void Refresh()
    {
        base.Refresh();
        var s = DeviceIo.ReadValve(Bus, _d.Valve!.Io);
        (State, StateText) = (s.State, s.Text);
        Tone = s.State switch
        {
            ValveState.Open => Tone.Good,
            ValveState.Closed => Tone.Off,
            ValveState.Opening or ValveState.Closing => Tone.Busy,
            ValveState.Unknown => Tone.Warning,
            _ => Tone.Fault,
        };
        _pipe.IsOpen = s.State is ValveState.Open or ValveState.Opening or ValveState.Closing;
    }

    public override void OnModeChanged()
    {
        base.OnModeChanged();
        OpenCommand.NotifyCanExecuteChanged();
        CloseCommand.NotifyCanExecuteChanged();
    }
}

public sealed partial class PumpViewModel : ComponentViewModel
{
    private readonly PumpDefinition _d;
    private readonly PipeViewModel _pipe;

    public PumpViewModel(PumpDefinition d, Rect bounds, PipeViewModel pipe, IIoBus bus, ICanvasHost host)
        : base(d, bounds, bus, host, d.Io.Run, d.Io.Ready, d.Io.GettingToSpeed, d.Io.Braking)
    {
        (_d, _pipe) = (d, pipe);
        TurnOnCommand = new RelayCommand(() => DeviceIo.RequestPump(Bus, d.Io, true), () => CanOperate);
        TurnOffCommand = new RelayCommand(() => DeviceIo.RequestPump(Bus, d.Io, false), () => CanOperate);
        Refresh();
    }

    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private Tone _tone;
    [ObservableProperty] private PumpState _state;

    public bool IsTurbo => _d is TurboPumpDefinition;
    public string Summary => $"{_d.SpeedLitersPerSecond:0.##} L/s";
    public IRelayCommand TurnOnCommand { get; }
    public IRelayCommand TurnOffCommand { get; }

    public override void Refresh()
    {
        base.Refresh();
        var s = DeviceIo.ReadPump(Bus, _d.Io);
        (State, StateText) = (s.State, s.Text);
        Tone = s.State switch
        {
            PumpState.Off => Tone.Off,
            PumpState.Ready => Tone.Good,
            PumpState.Running => _d.Io.Ready is null ? Tone.Good : Tone.Warning,
            PumpState.GettingToSpeed or PumpState.Braking => Tone.Busy,
            PumpState.Stopping => Tone.Warning,
            _ => Tone.Fault,
        };
        _pipe.IsOpen = s.State != PumpState.Off;
    }

    public override void OnModeChanged()
    {
        base.OnModeChanged();
        TurnOnCommand.NotifyCanExecuteChanged();
        TurnOffCommand.NotifyCanExecuteChanged();
    }
}
