using VacuumSim.Core.Io;
using VacuumSim.Core.Model;
using VacuumSim.Core.Simulation;

namespace VacuumSim.Core.Tests;

public class SimulatorTests
{
    private static VesselDefinition Vessel(string id, double liters, double torr) => new()
    {
        Id = id, VolumeLiters = liters, InitialPressureTorr = torr, SurfaceAreaCm2 = 0,
        Outgas = new() { Mode = OutgasMode.Explicit, RateTorrLitersPerSecondCm2 = 0 },
    };

    private static ValveDefinition Valve(string id, bool dual = false) => new()
    {
        Io = new() { Open = new(id + ".Open"), Close = dual ? new(id + ".Close") : null },
    };

    [Theory]
    [InlineData(760, 1e-6)] [InlineData(1, 0.5)] [InlineData(1e-5, 1e-8)]
    public void Two_connected_vessels_conserve_gas_and_equalise(double pa, double pb)
    {
        var sim = new VacuumSimulator(new()
        {
            Volumes = [Vessel("A", 3, pa), Vessel("B", 50, pb)],
            Connections = [new DirectValveDefinition { Id = "V", From = "A", To = "B", SlotWidthCm = 200, SlotHeightCm = 4, Valve = Valve("V") }],
        });
        sim.Io.Write("V.Open", 1);
        double before = 3 * pa + 50 * pb;
        for (int i = 0; i < 200; i++)
        {
            sim.Advance(TimeSpan.FromMilliseconds(20));
            Assert.Equal(1, (3 * sim.PressureOf("A") + 50 * sim.PressureOf("B")) / before, 9);
        }
        Assert.Equal(1, sim.PressureOf("A") / sim.PressureOf("B"), 6);
    }

    [Fact]
    public void Closed_valve_passes_nothing()
    {
        var sim = new VacuumSimulator(new()
        {
            Volumes = [Vessel("A", 1, 760), Vessel("B", 1, 1e-9)],
            Connections = [new TubeDefinition { Id = "T", From = "A", To = "B", DiameterCm = 10, LengthCm = 1, Valve = Valve("T") }],
        });
        sim.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(1, sim.PressureOf("B") / 1e-9, 9);
    }

    [Fact]
    public void Rough_pump_follows_the_exponential_pumpdown_curve()
    {
        var sim = new VacuumSimulator(new()
        {
            Sources = [new() { Id = "Room" }],
            Volumes = [Vessel("A", 100, 760)],
            Pumps = [new RoughPumpDefinition { Id = "P", Inlet = "A", Exhaust = "Room", SpeedLitersPerSecond = 10, InitiallyOn = true, UltimatePressureTorr = 0, Io = new() { Run = new("P.Run") } }],
        });
        sim.Advance(TimeSpan.FromSeconds(50));
        Assert.InRange(sim.PressureOf("A") / (760 * Math.Exp(-5)), 0.99, 1.01);
    }

    [Fact]
    public void Outgassing_raises_pressure_at_the_set_rate()
    {
        var v = Vessel("A", 10, 0);
        v.SurfaceAreaCm2 = 1000;
        v.Outgas.RateTorrLitersPerSecondCm2 = 1e-8;
        var sim = new VacuumSimulator(new() { Volumes = [v] });
        sim.Advance(TimeSpan.FromSeconds(100));
        Assert.Equal(1e-8 * 1000 * 100 / 10, sim.PressureOf("A"), 12);
    }

    [Fact]
    public void Dual_solenoid_valve_holds_position_when_neither_side_is_energised()
    {
        var sim = new VacuumSimulator(new()
        {
            Volumes = [Vessel("A", 1, 10), Vessel("B", 1, 1)],
            Connections = [new DirectValveDefinition { Id = "V", From = "A", To = "B", DiameterCm = 0.05, Valve = Valve("V", dual: true) }],
        });
        Assert.Equal(1, sim.Io.Read("V.Close"));
        sim.Io.Write("V.Close", 0); sim.Io.Write("V.Open", 1);
        sim.Advance(TimeSpan.FromSeconds(1));
        sim.Io.Write("V.Open", 0);
        sim.Advance(TimeSpan.FromSeconds(1));
        double held = sim.PressureOf("B");
        sim.Advance(TimeSpan.FromSeconds(5));
        Assert.True(sim.PressureOf("B") > held, "still open");
        sim.Io.Write("V.Close", 1);
        sim.Advance(TimeSpan.FromSeconds(1));
        held = sim.PressureOf("B");
        sim.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(held, sim.PressureOf("B"), 12);
    }

    [Fact]
    public void Forced_readback_overrides_the_simulation_until_released()
    {
        var sim = new VacuumSimulator(DefaultSystem.Create());
        sim.ForceReadback("Chamber.Pressure", 0);
        sim.Advance(TimeSpan.FromSeconds(1));
        var gauge = sim.Definition.Volumes.Single(v => v.Id == "Chamber").Gauge!;
        Assert.Equal(GaugeState.Unplugged, DeviceIo.ReadGauge(sim.Io.Read("Chamber.Pressure"), gauge).State);
        sim.ReleaseReadback("Chamber.Pressure");
        Assert.InRange(sim.Io.Read("Chamber.Pressure"), 759, 761);
        Assert.Throws<ArgumentException>(() => sim.ForceReadback("RoughPump.Run", 1));
    }

    [Fact]
    public void Invalid_definitions_are_refused()
    {
        var bad = DefaultSystem.Create();
        bad.Pumps[0].Exhaust = "Nowhere";
        var e = Assert.Throws<ArgumentException>(() => new VacuumSimulator(bad));
        Assert.Contains("Nowhere", e.Message);
    }
}
