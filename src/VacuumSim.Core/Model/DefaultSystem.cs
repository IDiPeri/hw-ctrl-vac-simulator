namespace VacuumSim.Core.Model;

/// <summary>The system created on first run: one air lock, one chamber, one shared rough pump.</summary>
public static class DefaultSystem
{
    public const string Room = "Room", AirLock = "AirLock", Chamber = "Chamber", Manifold = "Manifold", Foreline = "Foreline";
    public const string AirLockN2 = "AirLockN2", ChamberN2 = "ChamberN2";
    public const string Door = "Door", SlitValve = "SlitValve", AirLockVent = "AirLockVent", ChamberVent = "ChamberVent";
    public const string AirLockRough = "AirLockRough", ForelineValve = "ForelineValve";
    public const string TurboPump = "TurboPump", RoughPump = "RoughPump";

    public static SystemDefinition Create() => new()
    {
        Name = "Air Lock and Chamber",
        Description = "3 L air lock and 1 m³ chamber. The turbo pump and the air lock share one rough pump.",
        DefaultTemperatureC = 20,
        Sources =
        [
            new() { Id = Room, Name = "Room", Kind = SourceKind.Atmosphere, Gas = "Air", PressureTorr = 760, Layout = At(95, 230, 110, 90) },
            // Regulated slightly above atmosphere so a vented volume can be opened to the room.
            new() { Id = AirLockN2, Name = "N2 Supply (air lock)", PressureTorr = 780, Layout = At(400, 60, 90, 36) },
            new() { Id = ChamberN2, Name = "N2 Supply (chamber)", PressureTorr = 780, Layout = At(1110, 130, 90, 36) },
        ],
        Volumes =
        [
            // 200 x 4 x 3.75 cm slot-shaped load lock.
            new VesselDefinition
            {
                Id = AirLock, Name = "Air Lock", VolumeLiters = 3, SurfaceAreaCm2 = 3130, Outgas = Steel("ss304l"),
                Gauge = Gauge(AirLock, 1e-2, 2280, 1e-4), Layout = new() { X = 400, Y = 230, AspectRatio = 1.6 },
            },
            // 200 x 100 x 50 cm.
            new VesselDefinition
            {
                Id = Chamber, Name = "Chamber", VolumeLiters = 1000, SurfaceAreaCm2 = 70000, Outgas = Steel("ss304l"),
                Gauge = Gauge(Chamber, 1e-9, 1000, 1e-11), Layout = new() { X = 780, Y = 230, AspectRatio = 1 },
            },
            new ManifoldDefinition
            {
                Id = Foreline, Name = "Turbo Foreline", VolumeLiters = 1, SurfaceAreaCm2 = 800, Outgas = Steel("ss304"),
                Layout = At(780, 545, 110, 26),
            },
            new ManifoldDefinition
            {
                Id = Manifold, Name = "Roughing Manifold", VolumeLiters = 3, SurfaceAreaCm2 = 2400, Outgas = Steel("ss304"),
                Gauge = Gauge(Manifold, 1e-3, 1000, 1e-5), Layout = At(590, 720, 480, 28),
            },
        ],
        Connections =
        [
            new DirectValveDefinition
            {
                Id = Door, Name = "Door", From = Room, To = AirLock, SlotWidthCm = 200, SlotHeightCm = 4,
                Valve = Valve(Door, ValveKind.Door, 1, opened: false, closed: true), Layout = At(222, 230),
            },
            new DirectValveDefinition
            {
                Id = SlitValve, Name = "VAT Slit Valve", From = AirLock, To = Chamber, SlotWidthCm = 200, SlotHeightCm = 4,
                Valve = Valve(SlitValve, ValveKind.Gate, 0.8, opened: true, closed: true), Layout = At(530, 230),
            },
            new TubeDefinition
            {
                Id = AirLockVent, Name = "Air Lock Vent", From = AirLockN2, To = AirLock, DiameterCm = 0.6, LengthCm = 50,
                Valve = Valve(AirLockVent), Layout = At(400, 135),
            },
            new TubeDefinition
            {
                Id = ChamberVent, Name = "Chamber Vent", From = ChamberN2, To = Chamber, DiameterCm = 1.6, LengthCm = 50,
                Valve = Valve(ChamberVent), Layout = At(1000, 130),
            },
            new TubeDefinition
            {
                Id = AirLockRough, Name = "Air Lock Roughing", From = AirLock, To = Manifold, DiameterCm = 2.5, LengthCm = 100,
                Valve = Valve(AirLockRough), Layout = At(400, 500),
            },
            new TubeDefinition
            {
                Id = ForelineValve, Name = "Foreline Valve", From = Foreline, To = Manifold, DiameterCm = 5, LengthCm = 80,
                Valve = Valve(ForelineValve), Layout = At(780, 630),
            },
        ],
        Pumps =
        [
            // DN250 magnetically levitated class.
            new TurboPumpDefinition
            {
                Id = TurboPump, Name = "Turbo Pump", Inlet = Chamber, Exhaust = Foreline, SpeedLitersPerSecond = 2200,
                SpinUpSeconds = 240, SpinDownSeconds = 180, Io = PumpIo(TurboPump), Layout = At(780, 455),
            },
            // 100 m³/h class dry multistage pump.
            new RoughPumpDefinition
            {
                Id = RoughPump, Name = "Rough Pump", Inlet = Manifold, Exhaust = Room, SpeedLitersPerSecond = 28,
                UltimatePressureTorr = 5e-3, Io = PumpIo(RoughPump), Layout = At(590, 820),
            },
        ],
    };

    private static LayoutDefinition At(double x, double y, double? w = null, double? h = null) => new() { X = x, Y = y, Width = w, Height = h };
    private static OutgasDefinition Steel(string id) => new() { Material = id };

    private static GaugeDefinition Gauge(string id, double min, double max, double unplugged) => new()
    {
        Pressure = new(IoTags.Pressure(id)), RangeMinTorr = min, RangeMaxTorr = max, UnpluggedThresholdTorr = unplugged,
    };

    private static ValveDefinition Valve(string id, ValveKind kind = ValveKind.Valve, double travel = 0.2, bool opened = false, bool closed = false) => new()
    {
        Kind = kind, TravelTimeSeconds = travel,
        Io = new()
        {
            Open = new(IoTags.ValveOpen(id)),
            OpenedSensor = opened ? new(IoTags.ValveOpened(id)) : null,
            ClosedSensor = closed ? new(IoTags.ValveClosed(id)) : null,
        },
    };

    private static PumpIoDefinition PumpIo(string id) => new()
    {
        Run = new(IoTags.PumpRun(id)), Ready = new(IoTags.PumpReady(id)),
        GettingToSpeed = new(IoTags.PumpGettingToSpeed(id)), Braking = new(IoTags.PumpBraking(id)),
    };
}

/// <summary>Default naming for IO tags. Files may use any unique tag.</summary>
public static class IoTags
{
    public static string Pressure(string id) => id + ".Pressure";
    public static string ValveOpen(string id) => id + ".Open";
    public static string ValveClose(string id) => id + ".Close";
    public static string ValveOpened(string id) => id + ".IsOpened";
    public static string ValveClosed(string id) => id + ".IsClosed";
    public static string PumpRun(string id) => id + ".Run";
    public static string PumpReady(string id) => id + ".Ready";
    public static string PumpGettingToSpeed(string id) => id + ".GettingToSpeed";
    public static string PumpBraking(string id) => id + ".Braking";
}
