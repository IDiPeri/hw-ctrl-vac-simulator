using VacuumSim.Core.Io;
using VacuumSim.Core.Model;
using VacuumSim.Core.Persistence;
using VacuumSim.Core.Simulation;
using static VacuumSim.Core.Model.DefaultSystem;

namespace VacuumSim.Core.Tests;

/// <summary>Operates the default system purely through its IO points, as control software would.</summary>
public class DefaultSystemTests
{
    private readonly VacuumSimulator _sim = new(DefaultSystem.Create());

    private void Set(string tag, bool on) => _sim.Io.WriteBit(tag, on);
    private double Gauge(string id) => _sim.Io.Read(IoTags.Pressure(id));
    private bool WaitForGauge(string id, double below, double minutes) => _sim.RunUntil(() => Gauge(id) < below, TimeSpan.FromMinutes(minutes));

    private void PumpDownChamber()
    {
        Set("RoughPump.Run", true);
        Set("ForelineValve.Open", true);
        Set("TurboPump.Run", true);
        Assert.True(WaitForGauge(Chamber, 1e-7, 30), $"Chamber stopped at {_sim.PressureOf(Chamber):E2} Torr");
    }

    [Fact]
    public void Default_system_is_valid() => Assert.Empty(SystemValidator.Validate(DefaultSystem.Create(), MaterialLibrary.BuiltIn));

    [Fact]
    public void Chamber_reaches_1e_7_Torr_in_a_realistic_time()
    {
        PumpDownChamber();
        Assert.InRange(_sim.Time.TotalMinutes, 4, 20);
        // Settles where outgassing balances pumping speed.
        _sim.Advance(TimeSpan.FromMinutes(5));
        Assert.True(_sim.Io.ReadBit("TurboPump.Ready"));
        Assert.Equal(2e-9 * 70000 / 2200, _sim.PressureOf(Chamber), 9);
    }

    [Fact]
    public void Above_1_Torr_the_turbo_pump_does_not_speed_up_rough_pumping()
    {
        Set("RoughPump.Run", true);
        Set("ForelineValve.Open", true);
        Set("TurboPump.Run", true);
        Assert.True(WaitForGauge(Chamber, 1, 10));
        // Never faster than V/S·ln(P0/P), and not much slower as the lines are wide.
        double ideal = 1000 / 28.0 * Math.Log(760);
        Assert.InRange(_sim.Time.TotalSeconds / ideal, 0.97, 1.15);
    }

    [Fact]
    public void Air_lock_reaches_rough_vacuum()
    {
        Set("RoughPump.Run", true);
        Set("AirLockRough.Open", true);
        Assert.True(WaitForGauge(AirLock, 0.05, 2));
        _sim.Advance(TimeSpan.FromMinutes(2));
        Assert.InRange(_sim.PressureOf(AirLock), 5e-3, 1e-2);
        Assert.Equal(1e-2, Gauge(AirLock)); // below the gauge's range, so it sits at its lower limit
    }

    [Fact]
    public void Full_load_cycle_leaves_the_chamber_under_vacuum()
    {
        PumpDownChamber();

        // Pump the air lock with the shared rough pump while the turbo's foreline is isolated.
        Set("ForelineValve.Open", false);
        _sim.Advance(TimeSpan.FromSeconds(1));
        Set("AirLockRough.Open", true);
        Assert.True(WaitForGauge(AirLock, 0.05, 2));
        Set("AirLockRough.Open", false);
        Set("ForelineValve.Open", true);
        _sim.Advance(TimeSpan.FromSeconds(1));
        Assert.True(Gauge(Chamber) < 1.5e-7);

        Set("SlitValve.Open", true);
        Assert.True(_sim.RunUntil(() => _sim.Io.ReadBit("SlitValve.IsOpened"), TimeSpan.FromSeconds(1)));
        Assert.True(WaitForGauge(Chamber, 2e-7, 1));

        Set("SlitValve.Open", false);
        Assert.True(_sim.RunUntil(() => _sim.Io.ReadBit("SlitValve.IsClosed"), TimeSpan.FromSeconds(1)));
        Set("AirLockVent.Open", true);
        Assert.True(_sim.RunUntil(() => Gauge(AirLock) > 760, TimeSpan.FromMinutes(1)));
        Set("AirLockVent.Open", false);
        Set("Door.Open", true);
        _sim.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(760, Gauge(AirLock), 0);
        Assert.True(Gauge(Chamber) < 1e-7);
    }

    [Fact]
    public void Opening_the_slit_valve_to_a_vented_air_lock_spoils_the_chamber_vacuum()
    {
        PumpDownChamber();
        Set("SlitValve.Open", true);
        _sim.Advance(TimeSpan.FromSeconds(1));
        // 3 L at 760 Torr shared with 1000 L, less what was pumped away.
        Assert.InRange(_sim.PressureOf(Chamber), 0.5, 3 * 760 / 1003.0);
        Assert.True(_sim.Io.ReadBit("TurboPump.GettingToSpeed"));
    }

    [Fact]
    public void Chamber_can_be_vented_independently_of_the_air_lock()
    {
        _sim.SetPressure(Chamber, 1e-7);
        _sim.SetPressure(AirLock, 0.01);
        Set("ChamberVent.Open", true);
        Assert.True(_sim.RunUntil(() => Gauge(Chamber) > 760, TimeSpan.FromMinutes(5)));
        Assert.True(Gauge(AirLock) < 0.1);
    }

    [Fact]
    public void Slit_valve_drops_one_sensor_then_makes_the_other_within_a_second()
    {
        Assert.True(_sim.Io.ReadBit("SlitValve.IsClosed"));
        Set("SlitValve.Open", true);
        _sim.Advance(TimeSpan.FromSeconds(0.4));
        Assert.False(_sim.Io.ReadBit("SlitValve.IsClosed"));
        Assert.False(_sim.Io.ReadBit("SlitValve.IsOpened"));
        _sim.Advance(TimeSpan.FromSeconds(0.4));
        Assert.True(_sim.Io.ReadBit("SlitValve.IsOpened"));
    }

    [Fact]
    public void Turbo_reports_braking_until_stopped()
    {
        PumpDownChamber();
        Set("TurboPump.Run", false);
        _sim.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(PumpState.Braking, DeviceIo.ReadPump(_sim.Io, _sim.Definition.Pumps[0].Io).State);
        Assert.True(_sim.RunUntil(() => !_sim.Io.ReadBit("TurboPump.Braking"), TimeSpan.FromMinutes(5)));
        Assert.Equal(PumpState.Off, DeviceIo.ReadPump(_sim.Io, _sim.Definition.Pumps[0].Io).State);
    }

    [Fact]
    public void Result_does_not_depend_on_how_time_is_sliced()
    {
        var other = new VacuumSimulator(DefaultSystem.Create());
        foreach (var s in new[] { _sim, other }) { s.Io.Write("RoughPump.Run", 1); s.Io.Write("AirLockRough.Open", 1); }
        _sim.Advance(TimeSpan.FromSeconds(30));
        for (int i = 0; i < 3000; i++) other.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal(_sim.PressureOf(AirLock), other.PressureOf(AirLock));
    }

    [Fact]
    public void Behaviour_survives_a_save_and_load()
    {
        var copy = new VacuumSimulator(SystemDefinitionSerializer.Clone(DefaultSystem.Create()));
        foreach (var s in new[] { _sim, copy }) { s.Io.Write("ChamberVent.Open", 1); s.Advance(TimeSpan.FromSeconds(5)); }
        Assert.Equal(_sim.PressureOf(Chamber), copy.PressureOf(Chamber));
    }
}
