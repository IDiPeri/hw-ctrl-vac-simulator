namespace VacuumSim.Core.Simulation;

/// <summary>
/// Conductance of round and slot-shaped openings for room-temperature air/N2, in L/s with cm and Torr.
/// Covers molecular through viscous (including choked) flow. A length of zero gives a bare aperture.
/// </summary>
public static class Conductance
{
    private const double MolecularAperture = 11.6;    // L/s per cm²
    private const double ChokedAperture = 20;         // L/s per cm², referred to upstream pressure
    private const double ChokedRatio = 0.525;
    private const double TransitionTorrCm = 0.1;      // pressure x width where an aperture turns viscous

    public static double Round(double diameterCm, double lengthCm, double p1, double p2, double temperatureK = 293.15)
    {
        double d = diameterCm, mean = (p1 + p2) / 2;
        double tube = lengthCm <= 0 ? double.PositiveInfinity
            : (12.1 * d * d * d + 182 * d * d * d * d * mean) / lengthCm;
        return Combine(tube, Math.PI * d * d / 4, d, p1, p2, temperatureK);
    }

    public static double Slot(double widthCm, double heightCm, double lengthCm, double p1, double p2, double temperatureK = 293.15)
    {
        double w = Math.Max(widthCm, heightCm), h = Math.Min(widthCm, heightCm), mean = (p1 + p2) / 2;
        double tube = lengthCm <= 0 ? double.PositiveInfinity
            : (30.9 * w * w * h * h / (w + h) + 618 * w * h * h * h * (1 - 0.63 * h / w) * mean) / lengthCm;
        return Combine(tube, w * h, h, p1, p2, temperatureK);
    }

    private static double Combine(double tube, double area, double width, double p1, double p2, double temperatureK)
    {
        double high = Math.Max(p1, p2);
        double x = (p1 + p2) / 2 * width / TransitionTorrCm;
        double viscousShare = x / (1 + x);
        double aperture = area * (MolecularAperture * (1 - viscousShare) + ViscousAperture(high > 0 ? Math.Min(p1, p2) / high : 1) * viscousShare);
        double c = double.IsInfinity(tube) ? aperture : tube * aperture / (tube + aperture);
        return c * Math.Sqrt(temperatureK / 293.15);
    }

    // Isentropic orifice flow, expressed as a conductance (flow / pressure difference).
    private static double ViscousAperture(double ratio)
    {
        if (ratio <= ChokedRatio) return ChokedAperture / (1 - ratio);
        ratio = Math.Min(ratio, 0.9999); // conductance grows without limit as the pressures meet
        return 76.6 * Math.Pow(ratio, 0.712) * Math.Sqrt(1 - Math.Pow(ratio, 0.288)) / (1 - ratio);
    }
}
