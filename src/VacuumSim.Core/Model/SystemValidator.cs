using VacuumSim.Core.Io;

namespace VacuumSim.Core.Model;

public static class SystemValidator
{
    /// <summary>Returns every problem that would stop the system being simulated; empty when valid.</summary>
    public static IReadOnlyList<string> Validate(SystemDefinition s, MaterialLibrary materials)
    {
        var errors = new List<string>();
        void Check(bool ok, string message) { if (!ok) errors.Add(message); }
        static bool Positive(double v) => double.IsFinite(v) && v > 0;
        static bool NotNegative(double v) => double.IsFinite(v) && v >= 0;
        static bool Temperature(double v) => double.IsFinite(v) && v > -273.15;

        Check(Temperature(s.DefaultTemperatureC), "The default temperature must be above absolute zero.");

        foreach (var c in s.Components) Check(!string.IsNullOrWhiteSpace(c.Id), $"{c.GetType().Name} '{c.Name}' has no id.");
        foreach (var g in s.Components.GroupBy(c => c.Id).Where(g => g.Count() > 1)) errors.Add($"The id '{g.Key}' is used {g.Count()} times.");

        var volumes = s.Volumes.Select(v => v.Id).ToHashSet();
        var sources = s.Sources.Select(v => v.Id).ToHashSet();
        bool Node(string id) => volumes.Contains(id) || sources.Contains(id);

        foreach (var x in s.Sources) Check(NotNegative(x.PressureTorr), $"{x.DisplayName}: pressure cannot be negative.");

        foreach (var v in s.Volumes)
        {
            var n = v.DisplayName;
            Check(Positive(v.VolumeLiters), $"{n}: volume must be greater than zero.");
            Check(NotNegative(v.SurfaceAreaCm2), $"{n}: surface area cannot be negative.");
            Check(NotNegative(v.InitialPressureTorr), $"{n}: initial pressure cannot be negative.");
            Check(v.TemperatureC is null || Temperature(v.TemperatureC.Value), $"{n}: temperature must be above absolute zero.");
            if (v.Outgas.Mode == OutgasMode.Explicit)
                Check(v.Outgas.RateTorrLitersPerSecondCm2 is { } r && NotNegative(r), $"{n}: an explicit outgas rate of zero or more is required.");
            else
                Check(materials.Find(v.Outgas.Material) is not null, $"{n}: material '{v.Outgas.Material}' is not in the material library.");
            if (v.Gauge is { } g)
            {
                Check(Positive(g.RangeMinTorr) && double.IsFinite(g.RangeMaxTorr) && g.RangeMaxTorr > g.RangeMinTorr, $"{n}: gauge range must be positive with its maximum above its minimum.");
                Check(NotNegative(g.UnpluggedThresholdTorr) && g.UnpluggedThresholdTorr < g.RangeMinTorr, $"{n}: gauge unplugged threshold must be below its range.");
            }
        }

        foreach (var c in s.Connections)
        {
            var n = c.DisplayName;
            Check(Node(c.From), $"{n}: 'from' refers to unknown volume '{c.From}'.");
            Check(Node(c.To), $"{n}: 'to' refers to unknown volume '{c.To}'.");
            Check(c.From != c.To, $"{n}: connects '{c.From}' to itself.");
            if (c.IsSlot) Check(c.SlotWidthCm is { } w && Positive(w) && c.SlotHeightCm is { } h && Positive(h), $"{n}: slot width and height must both be greater than zero.");
            else Check(c.DiameterCm is { } d && Positive(d), $"{n}: diameter must be greater than zero.");
            Check(NotNegative(c.EffectiveLengthCm), $"{n}: length cannot be negative.");
            Check(c is not DirectValveDefinition || c.Valve is not null, $"{n}: a direct valve needs a valve definition.");
            Check(c.Valve is not null || !(sources.Contains(c.From) || sources.Contains(c.To)), $"{n}: a connection to a pressure source needs a valve.");
            Check(c.Valve is null || NotNegative(c.Valve.TravelTimeSeconds), $"{n}: valve travel time cannot be negative.");
        }

        foreach (var p in s.Pumps)
        {
            var n = p.DisplayName;
            Check(volumes.Contains(p.Inlet), $"{n}: inlet refers to unknown volume '{p.Inlet}'.");
            Check(Node(p.Exhaust), $"{n}: exhaust refers to unknown volume '{p.Exhaust}'.");
            Check(p.Inlet != p.Exhaust, $"{n}: inlet and exhaust are the same volume.");
            Check(Positive(p.SpeedLitersPerSecond), $"{n}: pumping speed must be greater than zero.");
            Check(NotNegative(p.SpinUpSeconds) && NotNegative(p.SpinDownSeconds), $"{n}: spin times cannot be negative.");
            if (p is RoughPumpDefinition r) Check(NotNegative(r.UltimatePressureTorr), $"{n}: ultimate pressure cannot be negative.");
            if (p is TurboPumpDefinition t)
            {
                Check(volumes.Contains(p.Exhaust), $"{n}: a turbo pump must exhaust into a volume backed by another pump.");
                Check(double.IsFinite(t.CompressionRatio) && t.CompressionRatio >= 1, $"{n}: compression ratio must be at least 1.");
                Check(Positive(t.MaxForelinePressureTorr), $"{n}: maximum foreline pressure must be greater than zero.");
            }
        }

        var points = IoMap.PointsOf(s);
        Check(points.All(p => !string.IsNullOrWhiteSpace(p.Tag)), "Every IO point needs a tag.");
        foreach (var g in points.Where(p => p.Tag != "").GroupBy(p => p.Tag).Where(g => g.Count() > 1))
            errors.Add($"The IO tag '{g.Key}' is used by {g.Count()} points.");
        return errors;
    }
}
