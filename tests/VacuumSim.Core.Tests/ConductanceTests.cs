using VacuumSim.Core.Simulation;

namespace VacuumSim.Core.Tests;

public class ConductanceTests
{
    [Fact]
    public void Long_tube_in_molecular_flow_matches_the_textbook_formula() =>
        // 12.1 d³/L for a tube long enough that its entrance does not matter
        Assert.Equal(12.1 * 8 / 1000, Conductance.Round(2, 1000, 1e-7, 1e-8), 3);

    [Fact]
    public void Zero_length_is_a_bare_aperture() =>
        Assert.Equal(11.6 * Math.PI * 25, Conductance.Round(10, 0, 1e-7, 0), 1);

    [Fact]
    public void Venting_from_atmosphere_is_choked_at_20_litres_per_second_per_cm2()
    {
        double flow = Conductance.Round(1, 0, 760, 1) * 759;
        Assert.InRange(flow / 760 / (Math.PI / 4), 19.5, 20.5);
    }

    [Fact]
    public void Viscous_long_tube_matches_poiseuille() =>
        Assert.InRange(Conductance.Round(1, 1000, 10.1, 9.9), 0.95 * 1.82, 1.02 * 1.832);

    [Theory]
    [InlineData(1e-6)] [InlineData(1e-2)] [InlineData(1)] [InlineData(760)]
    public void Conductance_does_not_depend_on_direction(double p)
    {
        Assert.Equal(Conductance.Round(4, 100, p, p / 3), Conductance.Round(4, 100, p / 3, p));
        Assert.Equal(Conductance.Slot(200, 4, 10, p, p / 3), Conductance.Slot(4, 200, 10, p / 3, p));
    }
}
