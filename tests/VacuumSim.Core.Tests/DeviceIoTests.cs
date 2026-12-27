using VacuumSim.Core.Io;

namespace VacuumSim.Core.Tests;

public class DeviceIoTests
{
    private static IoBus Bus(params string[] tags) => new(tags.Select(t => new IoPoint(t, IoDirection.Command, IoValueKind.Bit, "")));

    [Theory]
    [InlineData(0, 0, 0, 0, PumpState.Off)]
    [InlineData(1, 0, 1, 0, PumpState.GettingToSpeed)]
    [InlineData(1, 1, 0, 0, PumpState.Ready)]
    [InlineData(0, 0, 0, 1, PumpState.Braking)]
    [InlineData(1, 0, 0, 0, PumpState.Running)]
    [InlineData(0, 1, 0, 0, PumpState.Stopping)]
    [InlineData(1, 1, 0, 1, PumpState.Invalid)]
    [InlineData(1, 1, 1, 0, PumpState.Invalid)]
    [InlineData(0, 0, 1, 1, PumpState.Invalid)]
    [InlineData(1, 1, 1, 1, PumpState.Invalid)]
    public void Pump_state(int run, int ready, int accel, int brake, PumpState expected)
    {
        var bus = Bus("run", "ready", "accel", "brake");
        bus.Write("run", run); bus.Write("ready", ready); bus.Write("accel", accel); bus.Write("brake", brake);
        var status = DeviceIo.ReadPump(bus, new() { Run = new("run"), Ready = new("ready"), GettingToSpeed = new("accel"), Braking = new("brake") });
        Assert.Equal(expected, status.State);
    }

    [Fact]
    public void Invalid_pump_state_names_the_conflicting_signals()
    {
        var bus = Bus("run", "ready", "brake");
        bus.Write("ready", 1); bus.Write("brake", 1);
        Assert.Equal("Invalid: Ready + Braking", DeviceIo.ReadPump(bus, new() { Run = new("run"), Ready = new("ready"), Braking = new("brake") }).Text);
    }

    [Theory]
    [InlineData(1, 1, 0, ValveState.Open)]
    [InlineData(0, 0, 1, ValveState.Closed)]
    [InlineData(1, 0, 1, ValveState.Opening)]
    [InlineData(1, 0, 0, ValveState.Opening)]
    [InlineData(0, 0, 0, ValveState.Closing)]
    [InlineData(0, 1, 0, ValveState.Closing)]
    [InlineData(0, 1, 1, ValveState.Invalid)]
    public void Valve_state_with_both_sensors(int request, int opened, int closed, ValveState expected)
    {
        var bus = Bus("cmd", "opened", "closed");
        bus.Write("cmd", request); bus.Write("opened", opened); bus.Write("closed", closed);
        Assert.Equal(expected, DeviceIo.ReadValve(bus, new() { Open = new("cmd"), OpenedSensor = new("opened"), ClosedSensor = new("closed") }).State);
    }

    [Fact]
    public void Dual_solenoid_requests_are_never_both_energised()
    {
        var bus = Bus("o", "c");
        var io = new Model.ValveIoDefinition { Open = new("o"), Close = new("c") };
        bus.Changed += (_, _) => Assert.False(bus.ReadBit("o") && bus.ReadBit("c"));
        DeviceIo.RequestValve(bus, io, true);
        Assert.Equal(ValveState.Open, DeviceIo.ReadValve(bus, io).State);
        DeviceIo.RequestValve(bus, io, false);
        Assert.Equal(ValveState.Closed, DeviceIo.ReadValve(bus, io).State);
        bus.Write("c", 0);
        Assert.Equal(ValveState.Unknown, DeviceIo.ReadValve(bus, io).State);
    }

    [Theory] // the LN2 dewar jacket gauge from the requirements
    [InlineData(0, GaugeState.Unplugged)]
    [InlineData(1e-10, GaugeState.Unplugged)]
    [InlineData(1e-6, GaugeState.UnderRange)]
    [InlineData(1e-3, GaugeState.Normal)]
    [InlineData(10, GaugeState.OverRange)]
    [InlineData(double.NaN, GaugeState.Invalid)]
    public void Gauge_state(double torr, GaugeState expected) =>
        Assert.Equal(expected, DeviceIo.ReadGauge(torr, new() { RangeMinTorr = 2e-5, RangeMaxTorr = 10, UnpluggedThresholdTorr = 1e-10 }).State);
}
