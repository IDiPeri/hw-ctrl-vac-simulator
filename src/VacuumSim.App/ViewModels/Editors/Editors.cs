using VacuumSim.Core.Model;

namespace VacuumSim.App.ViewModels.Editors;

public static class EditorFactory
{
    public static EditorViewModel For(ComponentDefinition component, MaterialLibrary materials) => component switch
    {
        VolumeDefinition v => new VolumeEditor(v, materials),
        PumpDefinition p => new PumpEditor(p),
        ConnectionDefinition c => new ConnectionEditor(c),
        SourceDefinition s => new SourceEditor(s),
        _ => throw new NotSupportedException($"{component.GetType().Name} cannot be edited."),
    };
}

public sealed class SystemEditor : EditorViewModel
{
    private readonly SystemDefinition _d;
    private readonly TextField _name, _description;
    private readonly NumberField _temperature;

    public SystemEditor(SystemDefinition d) : base("System settings")
    {
        _d = d;
        _name = Add(new TextField("Name", d.Name));
        _description = Add(new TextField("Description", d.Description));
        _temperature = Add(new NumberField("Default temperature", "°C", d.DefaultTemperatureC, -273.15, minAllowed: false));
    }

    protected override void Apply() => (_d.Name, _d.Description, _d.DefaultTemperatureC) = (_name.Text, _description.Text, _temperature.Required);
}

public sealed class SourceEditor : EditorViewModel
{
    private readonly SourceDefinition _d;
    private readonly TextField _name, _gas;
    private readonly NumberField _pressure;

    public SourceEditor(SourceDefinition d) : base(d.DisplayName)
    {
        _d = d;
        _name = Add(new TextField("Name", d.Name));
        _gas = Add(new TextField("Gas", d.Gas));
        _pressure = Add(new NumberField("Pressure", "Torr", d.PressureTorr));
    }

    protected override void Apply() => (_d.Name, _d.Gas, _d.PressureTorr) = (_name.Text, _gas.Text, _pressure.Required);
}

public sealed class VolumeEditor : EditorViewModel
{
    private readonly VolumeDefinition _d;
    private readonly TextField _name;
    private readonly NumberField _volume, _area, _temperature, _initial, _rate, _min, _max, _unplugged;
    private readonly ChoiceField _mode, _material, _condition;
    private readonly CheckField _gauge;

    public VolumeEditor(VolumeDefinition d, MaterialLibrary materials) : base(d.DisplayName)
    {
        _d = d;
        _name = Add(new TextField("Name", d.Name));
        _volume = Add(new NumberField("Volume", "L", d.VolumeLiters, minAllowed: false));
        _area = Add(new NumberField("Surface area", "cm²", d.SurfaceAreaCm2));
        _temperature = Add(new NumberField("Temperature (blank = system default)", "°C", d.TemperatureC, -273.15, minAllowed: false, optional: true));
        _initial = Add(new NumberField("Initial pressure", "Torr", d.InitialPressureTorr));

        Add(new Heading("Outgassing"));
        _mode = Add(new ChoiceField("Rate from", [new("Material", OutgasMode.Material), new("Explicit rate", OutgasMode.Explicit)], d.Outgas.Mode));
        _material = Add(new ChoiceField("Material", materials.Materials.Select(m => new Choice(m.Name, m.Id)).ToList(), materials.Find(d.Outgas.Material)?.Id));
        _condition = Add(new ChoiceField("Condition", [new("Unbaked", SurfaceCondition.Unbaked), new("Baked", SurfaceCondition.Baked)], d.Outgas.Condition));
        double rate = d.Outgas.RateTorrLitersPerSecondCm2 ?? Core.Simulation.ConstantOutgassing.RateOf(d.Outgas, materials);
        _rate = Add(new NumberField("Outgas rate", "Torr·L/s/cm²", rate));
        ShowWhen(_mode, () => _mode.Get<OutgasMode>() == OutgasMode.Material, _material, _condition);
        ShowWhen(_mode, () => _mode.Get<OutgasMode>() == OutgasMode.Explicit, _rate);

        Add(new Heading("Pressure gauge"));
        var g = d.Gauge ?? new GaugeDefinition();
        _gauge = Add(new CheckField("Has a pressure readback", d.Gauge is not null));
        _min = Add(new NumberField("Range minimum", "Torr", g.RangeMinTorr, minAllowed: false));
        _max = Add(new NumberField("Range maximum", "Torr", g.RangeMaxTorr, minAllowed: false));
        _unplugged = Add(new NumberField("Unplugged at or below", "Torr", g.UnpluggedThresholdTorr));
        ShowWhen(_gauge, _min, _max, _unplugged);
    }

    protected override string? CrossCheck()
    {
        if (!_gauge.Value) return null;
        if (_max.Required <= _min.Required) return "The gauge's range maximum must be above its minimum.";
        return _unplugged.Required >= _min.Required ? "The unplugged threshold must be below the gauge's range." : null;
    }

    protected override void Apply()
    {
        _d.Name = _name.Text;
        (_d.VolumeLiters, _d.SurfaceAreaCm2, _d.TemperatureC, _d.InitialPressureTorr) = (_volume.Required, _area.Required, _temperature.Value, _initial.Required);
        _d.Outgas.Mode = _mode.Get<OutgasMode>();
        if (_d.Outgas.Mode == OutgasMode.Explicit) _d.Outgas.RateTorrLitersPerSecondCm2 = _rate.Required;
        else (_d.Outgas.Material, _d.Outgas.Condition) = (_material.Get<string>(), _condition.Get<SurfaceCondition>());
        if (!_gauge.Value) { _d.Gauge = null; return; }
        _d.Gauge ??= new() { Pressure = new(IoTags.Pressure(_d.Id)) };
        (_d.Gauge.RangeMinTorr, _d.Gauge.RangeMaxTorr, _d.Gauge.UnpluggedThresholdTorr) = (_min.Required, _max.Required, _unplugged.Required);
    }
}

public sealed class PumpEditor : EditorViewModel
{
    private readonly PumpDefinition _d;
    private readonly TextField _name;
    private readonly NumberField _speed, _up, _down;
    private readonly NumberField? _ultimate, _compression, _foreline;
    private readonly CheckField _on, _ready, _accelerating, _braking;

    public PumpEditor(PumpDefinition d) : base(d.DisplayName)
    {
        _d = d;
        _name = Add(new TextField("Name", d.Name));
        _speed = Add(new NumberField("Pumping speed", "L/s", d.SpeedLitersPerSecond, minAllowed: false));
        if (d is RoughPumpDefinition r) _ultimate = Add(new NumberField("Ultimate pressure", "Torr", r.UltimatePressureTorr));
        if (d is TurboPumpDefinition t)
        {
            _compression = Add(new NumberField("Compression ratio", "", t.CompressionRatio, 1));
            _foreline = Add(new NumberField("Maximum foreline pressure", "Torr", t.MaxForelinePressureTorr, minAllowed: false));
        }
        _up = Add(new NumberField("Time to reach speed", "s", d.SpinUpSeconds));
        _down = Add(new NumberField("Time to stop", "s", d.SpinDownSeconds));
        _on = Add(new CheckField("On at start", d.InitiallyOn));
        Add(new Heading("Feedback signals"));
        _ready = Add(new CheckField("Ready", d.Io.Ready is not null));
        _accelerating = Add(new CheckField("Getting to speed", d.Io.GettingToSpeed is not null));
        _braking = Add(new CheckField("Braking", d.Io.Braking is not null));
    }

    protected override void Apply()
    {
        _d.Name = _name.Text;
        (_d.SpeedLitersPerSecond, _d.SpinUpSeconds, _d.SpinDownSeconds, _d.InitiallyOn) = (_speed.Required, _up.Required, _down.Required, _on.Value);
        if (_d is RoughPumpDefinition r) r.UltimatePressureTorr = _ultimate!.Required;
        if (_d is TurboPumpDefinition t) (t.CompressionRatio, t.MaxForelinePressureTorr) = (_compression!.Required, _foreline!.Required);
        _d.Io.Ready = Point(_ready.Value, _d.Io.Ready, IoTags.PumpReady(_d.Id));
        _d.Io.GettingToSpeed = Point(_accelerating.Value, _d.Io.GettingToSpeed, IoTags.PumpGettingToSpeed(_d.Id));
        _d.Io.Braking = Point(_braking.Value, _d.Io.Braking, IoTags.PumpBraking(_d.Id));
    }
}

public sealed class ConnectionEditor : EditorViewModel
{
    private readonly ConnectionDefinition _d;
    private readonly TextField _name;
    private readonly ChoiceField _shape;
    private readonly NumberField _diameter, _width, _height;
    private readonly NumberField? _length, _travel;
    private readonly ChoiceField? _controls;
    private readonly CheckField? _opened, _closed, _open;

    public ConnectionEditor(ConnectionDefinition d) : base(d.DisplayName)
    {
        _d = d;
        _name = Add(new TextField("Name", d.Name));
        _shape = Add(new ChoiceField("Opening", [new("Round", false), new("Slot", true)], d.IsSlot));
        _diameter = Add(new NumberField("Diameter", "cm", d.DiameterCm ?? 4, minAllowed: false));
        _width = Add(new NumberField("Slot width", "cm", d.SlotWidthCm ?? 20, minAllowed: false));
        _height = Add(new NumberField("Slot height", "cm", d.SlotHeightCm ?? 4, minAllowed: false));
        ShowWhen(_shape, () => !_shape.Get<bool>(), _diameter);
        ShowWhen(_shape, () => _shape.Get<bool>(), _width, _height);
        if (d is TubeDefinition t) _length = Add(new NumberField("Length", "cm", t.LengthCm));

        if (d.Valve is not { } v) return;
        Add(new Heading("Valve"));
        _travel = Add(new NumberField("Time to open or close", "s", v.TravelTimeSeconds));
        _open = Add(new CheckField("Open at start", v.InitiallyOpen));
        _controls = Add(new ChoiceField("Pneumatic controls",
            [new("1: on opens, off closes", 1), new("2: separate open and close", 2)], v.Io.Close is null ? 1 : 2));
        _opened = Add(new CheckField("Opened sensor", v.Io.OpenedSensor is not null));
        _closed = Add(new CheckField("Closed sensor", v.Io.ClosedSensor is not null));
    }

    protected override void Apply()
    {
        _d.Name = _name.Text;
        bool slot = _shape.Get<bool>();
        _d.DiameterCm = slot ? null : _diameter.Required;
        _d.SlotWidthCm = slot ? _width.Required : null;
        _d.SlotHeightCm = slot ? _height.Required : null;
        if (_d is TubeDefinition t) t.LengthCm = _length!.Required;
        if (_d.Valve is not { } v) return;
        (v.TravelTimeSeconds, v.InitiallyOpen) = (_travel!.Required, _open!.Value);
        v.Io.Close = Point(_controls!.Get<int>() == 2, v.Io.Close, IoTags.ValveClose(_d.Id));
        v.Io.OpenedSensor = Point(_opened!.Value, v.Io.OpenedSensor, IoTags.ValveOpened(_d.Id));
        v.Io.ClosedSensor = Point(_closed!.Value, v.Io.ClosedSensor, IoTags.ValveClosed(_d.Id));
    }
}
