using VacuumSim.Core.Model;

namespace VacuumSim.Core.Simulation;

/// <summary>
/// Gas load from a volume's walls. The seam for venting, humidity and bakeout history: such a model can
/// keep state per volume and use the pressure, temperature and elapsed time passed in here.
/// </summary>
public interface IOutgassingModel
{
    /// <summary>Total gas load in Torr·L/s over the coming step.</summary>
    double GasLoad(VolumeDefinition volume, double pressureTorr, double temperatureC, double stepSeconds);
}

/// <summary>A fixed rate per unit area, set explicitly or looked up from the material.</summary>
public sealed class ConstantOutgassing(MaterialLibrary materials) : IOutgassingModel
{
    public double GasLoad(VolumeDefinition volume, double pressureTorr, double temperatureC, double stepSeconds) =>
        RateOf(volume.Outgas, materials) * volume.SurfaceAreaCm2;

    public static double RateOf(OutgasDefinition o, MaterialLibrary materials)
    {
        if (o.Mode == OutgasMode.Explicit) return o.RateTorrLitersPerSecondCm2 ?? 0;
        var m = materials.Find(o.Material);
        return m is null ? 0 : o.Condition == SurfaceCondition.Baked ? m.BakedRate : m.UnbakedRate;
    }
}
