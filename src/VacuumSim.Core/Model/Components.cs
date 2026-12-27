using System.Text.Json;
using System.Text.Json.Serialization;

namespace VacuumSim.Core.Model;

/// <summary>Where a component is drawn. Ignored by the simulation.</summary>
public sealed class LayoutDefinition
{
    /// <summary>Centre of the component, in canvas units.</summary>
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Explicit drawn size. When omitted, volumes are sized from their capacity.</summary>
    public double? Width { get; set; }
    public double? Height { get; set; }
    /// <summary>Width / height used when the size is derived from the volume.</summary>
    public double? AspectRatio { get; set; }
}

public abstract class ComponentDefinition
{
    /// <summary>Unique within a system; used by connections and pumps to refer to this component.</summary>
    [JsonPropertyOrder(-10)] public string Id { get; set; } = "";
    [JsonPropertyOrder(-9)] public string Name { get; set; } = "";
    [JsonPropertyOrder(10)] public LayoutDefinition? Layout { get; set; }

    /// <summary>Properties this version does not know about. Kept so saving a file never drops them.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : Name;
}

/// <summary>Binds a component signal to a hardware IO tag.</summary>
public sealed class IoPointDefinition
{
    public IoPointDefinition() { }
    public IoPointDefinition(string tag) => Tag = tag;
    public string Tag { get; set; } = "";
    [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}

// ---------------------------------------------------------------- volumes

public enum OutgasMode { Material, Explicit }

/// <summary>Surface history that selects which of a material's rates applies.</summary>
public enum SurfaceCondition { Unbaked, Baked }

public sealed class OutgasDefinition
{
    public OutgasMode Mode { get; set; } = OutgasMode.Material;
    /// <summary>Used when <see cref="Mode"/> is Explicit.</summary>
    public double? RateTorrLitersPerSecondCm2 { get; set; }
    /// <summary>Id in the shared material library, used when <see cref="Mode"/> is Material.</summary>
    public string? Material { get; set; }
    public SurfaceCondition Condition { get; set; } = SurfaceCondition.Unbaked;
    [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}

public sealed class GaugeDefinition
{
    /// <summary>Floating point pressure readback, Torr.</summary>
    public IoPointDefinition Pressure { get; set; } = new();
    public double RangeMinTorr { get; set; } = 1e-3;
    public double RangeMaxTorr { get; set; } = 1000;
    /// <summary>Readings at or below this mean the gauge is not connected.</summary>
    public double UnpluggedThresholdTorr { get; set; } = 1e-11;
}

/// <summary>Anything that holds gas and whose pressure is simulated.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(VesselDefinition), "vessel")]
[JsonDerivedType(typeof(ManifoldDefinition), "manifold")]
public abstract class VolumeDefinition : ComponentDefinition
{
    public double VolumeLiters { get; set; } = 1;
    public double SurfaceAreaCm2 { get; set; } = 600;
    public OutgasDefinition Outgas { get; set; } = new();
    /// <summary>Uniform wall temperature. Falls back to the system default when omitted.</summary>
    public double? TemperatureC { get; set; }
    public double InitialPressureTorr { get; set; } = 760;
    public GaugeDefinition? Gauge { get; set; }
}

public sealed class VesselDefinition : VolumeDefinition;
public sealed class ManifoldDefinition : VolumeDefinition;

public enum SourceKind { Atmosphere, Gas }

/// <summary>A constant pressure boundary: the room, or a regulated gas supply.</summary>
public sealed class SourceDefinition : ComponentDefinition
{
    public SourceKind Kind { get; set; } = SourceKind.Gas;
    public string Gas { get; set; } = "N2";
    public double PressureTorr { get; set; } = 760;
}

// ---------------------------------------------------------------- connections

public enum ValveKind { Valve, Gate, Door }

public sealed class ValveIoDefinition
{
    /// <summary>1 = energise the opening side. With no <see cref="Close"/> point, 0 closes the valve.</summary>
    public IoPointDefinition Open { get; set; } = new();
    /// <summary>Optional second solenoid that drives the valve closed.</summary>
    public IoPointDefinition? Close { get; set; }
    public IoPointDefinition? OpenedSensor { get; set; }
    public IoPointDefinition? ClosedSensor { get; set; }
}

public sealed class ValveDefinition
{
    public ValveKind Kind { get; set; } = ValveKind.Valve;
    public double TravelTimeSeconds { get; set; } = 0.2;
    public bool InitiallyOpen { get; set; }
    public ValveIoDefinition Io { get; set; } = new();
    [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownProperties { get; set; }
}

/// <summary>A gas path between two volumes or sources.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TubeDefinition), "tube")]
[JsonDerivedType(typeof(DirectValveDefinition), "directValve")]
public abstract class ConnectionDefinition : ComponentDefinition
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    /// <summary>Bore of a round opening. Not used when a slot size is given.</summary>
    public double? DiameterCm { get; set; }
    /// <summary>Set both slot dimensions for a rectangular opening, e.g. a slit valve.</summary>
    public double? SlotWidthCm { get; set; }
    public double? SlotHeightCm { get; set; }
    public ValveDefinition? Valve { get; set; }

    [JsonIgnore] public bool IsSlot => SlotWidthCm is not null || SlotHeightCm is not null;
    [JsonIgnore] public abstract double EffectiveLengthCm { get; }
}

/// <summary>A conductance tube with an optional valve in the middle.</summary>
public sealed class TubeDefinition : ConnectionDefinition
{
    public double LengthCm { get; set; } = 100;
    [JsonIgnore] public override double EffectiveLengthCm => LengthCm;
}

/// <summary>A valve bolted directly between two volumes: a tube of length zero.</summary>
public sealed class DirectValveDefinition : ConnectionDefinition
{
    [JsonIgnore] public override double EffectiveLengthCm => 0;
}

// ---------------------------------------------------------------- pumps

public sealed class PumpIoDefinition
{
    /// <summary>1 = run, 0 = stop.</summary>
    public IoPointDefinition Run { get; set; } = new();
    public IoPointDefinition? Ready { get; set; }
    public IoPointDefinition? GettingToSpeed { get; set; }
    public IoPointDefinition? Braking { get; set; }
}

/// <summary>
/// Base for all pumps. To add a type: derive from this, add a JsonDerivedType line below, and
/// register its behaviour with <see cref="Simulation.PumpModelFactory"/>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RoughPumpDefinition), "rough")]
[JsonDerivedType(typeof(TurboPumpDefinition), "turbo")]
public abstract class PumpDefinition : ComponentDefinition
{
    public string Inlet { get; set; } = "";
    public string Exhaust { get; set; } = "";
    public double SpeedLitersPerSecond { get; set; } = 10;
    public double SpinUpSeconds { get; set; }
    public double SpinDownSeconds { get; set; }
    public bool InitiallyOn { get; set; }
    public PumpIoDefinition Io { get; set; } = new();
}

public sealed class RoughPumpDefinition : PumpDefinition
{
    public RoughPumpDefinition() { SpinUpSeconds = 3; SpinDownSeconds = 2; }
    public double UltimatePressureTorr { get; set; } = 5e-3;
}

public sealed class TurboPumpDefinition : PumpDefinition
{
    public TurboPumpDefinition() { SpeedLitersPerSecond = 300; SpinUpSeconds = 180; SpinDownSeconds = 120; }
    /// <summary>Exhaust / inlet pressure ratio at full speed with no gas load.</summary>
    public double CompressionRatio { get; set; } = 1e9;
    /// <summary>Compression collapses once the exhaust rises past this.</summary>
    public double MaxForelinePressureTorr { get; set; } = 10;
}
