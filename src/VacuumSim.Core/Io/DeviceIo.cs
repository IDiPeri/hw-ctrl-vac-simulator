using System.Globalization;
using VacuumSim.Core.Model;

namespace VacuumSim.Core.Io;

public enum PumpState { Off, GettingToSpeed, Ready, Braking, Running, Stopping, Invalid }
public enum ValveState { Closed, Open, Opening, Closing, Unknown, Invalid }
public enum GaugeState { Normal, UnderRange, OverRange, Unplugged, Invalid }

public readonly record struct DeviceStatus<T>(T State, string Text) where T : struct;

/// <summary>Turns raw IO bits into device states and operator requests into raw IO bits.</summary>
public static class DeviceIo
{
    public static DeviceStatus<PumpState> ReadPump(IIoBus bus, PumpIoDefinition io)
    {
        bool run = bus.ReadBit(io.Run.Tag);
        bool Bit(IoPointDefinition? p) => p is not null && bus.ReadBit(p.Tag);
        bool ready = Bit(io.Ready), accel = Bit(io.GettingToSpeed), brake = Bit(io.Braking);

        var on = new List<string>();
        if (ready) on.Add("Ready");
        if (accel) on.Add("Getting to speed");
        if (brake) on.Add("Braking");
        // The hardware reports these independently, so impossible combinations have to be shown, not hidden.
        if (on.Count > 1) return new(PumpState.Invalid, "Invalid: " + string.Join(" + ", on));

        if (accel) return new(PumpState.GettingToSpeed, "Getting to speed");
        if (brake) return new(PumpState.Braking, "Braking");
        if (ready) return run ? new(PumpState.Ready, "Ready") : new(PumpState.Stopping, "Stop requested, still ready");
        if (run) return new(PumpState.Running, io.Ready is null ? "On" : "On, not ready");
        return new(PumpState.Off, "Off");
    }

    public static void RequestPump(IIoBus bus, PumpIoDefinition io, bool run) => bus.WriteBit(io.Run.Tag, run);

    /// <summary>What the solenoids ask for: open, closed, or null when they hold the last position.</summary>
    public static bool? RequestedPosition(IIoBus bus, ValveIoDefinition io)
    {
        bool open = bus.ReadBit(io.Open.Tag);
        if (io.Close is null) return open;
        bool close = bus.ReadBit(io.Close.Tag);
        return open == close ? null : open;
    }

    public static DeviceStatus<ValveState> ReadValve(IIoBus bus, ValveIoDefinition io)
    {
        bool? opened = io.OpenedSensor is { } o ? bus.ReadBit(o.Tag) : null;
        bool? closed = io.ClosedSensor is { } c ? bus.ReadBit(c.Tag) : null;
        bool? request = RequestedPosition(bus, io);

        if (io.Close is not null && bus.ReadBit(io.Open.Tag) && bus.ReadBit(io.Close.Tag))
            return new(ValveState.Invalid, "Invalid: open + close requested");
        if (opened == true && closed == true) return new(ValveState.Invalid, "Invalid: opened + closed");

        if (opened == true) return request == false ? new(ValveState.Closing, "Closing") : new(ValveState.Open, "Open");
        if (closed == true) return request == true ? new(ValveState.Opening, "Opening") : new(ValveState.Closed, "Closed");

        // No sensor is made. If the sensor for the requested end exists, the valve has not arrived there yet.
        return request switch
        {
            true => opened is null ? new(ValveState.Open, "Open") : new(ValveState.Opening, "Opening"),
            false => closed is null ? new(ValveState.Closed, "Closed") : new(ValveState.Closing, "Closing"),
            null => new(ValveState.Unknown, "Unknown position"),
        };
    }

    public static void RequestValve(IIoBus bus, ValveIoDefinition io, bool open)
    {
        // Release one side before driving the other so both are never energised together.
        if (io.Close is null) bus.WriteBit(io.Open.Tag, open);
        else if (open) { bus.WriteBit(io.Close.Tag, false); bus.WriteBit(io.Open.Tag, true); }
        else { bus.WriteBit(io.Open.Tag, false); bus.WriteBit(io.Close.Tag, true); }
    }

    public static DeviceStatus<GaugeState> ReadGauge(double torr, GaugeDefinition g)
    {
        if (double.IsNaN(torr) || double.IsInfinity(torr)) return new(GaugeState.Invalid, "Invalid reading");
        if (torr <= g.UnpluggedThresholdTorr) return new(GaugeState.Unplugged, "Unplugged");
        if (torr <= g.RangeMinTorr) return new(GaugeState.UnderRange, $"< {Format(g.RangeMinTorr)} Torr");
        if (torr >= g.RangeMaxTorr) return new(GaugeState.OverRange, $"> {Format(g.RangeMaxTorr)} Torr");
        return new(GaugeState.Normal, $"{Format(torr)} Torr");
    }

    public static string Format(double torr) =>
        torr is >= 0.1 and < 10000 ? torr.ToString(torr >= 100 ? "0.0" : "0.00", CultureInfo.InvariantCulture)
            : torr.ToString("0.00E+0", CultureInfo.InvariantCulture);
}
