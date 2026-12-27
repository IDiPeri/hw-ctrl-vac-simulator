namespace VacuumSim.Core.Model;

/// <summary>
/// Representative outgassing for a wall material, Torr·L/s/cm². Real surfaces vary by an order of
/// magnitude with finish and cleaning; use an explicit rate where a measured one exists.
/// </summary>
public sealed class Material
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Cleaned but unbaked, after roughly 10 hours under vacuum.</summary>
    public double UnbakedRate { get; set; }
    /// <summary>After a typical vacuum bakeout for the material.</summary>
    public double BakedRate { get; set; }
}

/// <summary>The list of materials shared by every system definition.</summary>
public sealed class MaterialLibrary(IEnumerable<Material> materials)
{
    private readonly Dictionary<string, Material> _byId = materials.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<Material> Materials => _byId.Values;
    public Material? Find(string? id) => id is not null && _byId.TryGetValue(id, out var m) ? m : null;

    public static MaterialLibrary BuiltIn { get; } = new(
    [
        new() { Id = "ss304",  Name = "304 Stainless Steel",   UnbakedRate = 2e-9,   BakedRate = 3e-12 },
        new() { Id = "ss304l", Name = "304L Stainless Steel",  UnbakedRate = 2e-9,   BakedRate = 2e-12 },
        new() { Id = "ss316l", Name = "316L Stainless Steel",  UnbakedRate = 1.5e-9, BakedRate = 1e-12 },
        new() { Id = "ss316ln", Name = "316LN Stainless Steel", UnbakedRate = 1.5e-9, BakedRate = 5e-13 },
        new() { Id = "al6061", Name = "6061 Aluminum",         UnbakedRate = 4e-9,   BakedRate = 1e-11 },
        new() { Id = "cu-ofhc", Name = "OFHC Copper",          UnbakedRate = 3e-9,   BakedRate = 2e-12 },
        new() { Id = "ti-gr2", Name = "Titanium Grade 2",      UnbakedRate = 2e-9,   BakedRate = 1e-12 },
        new() { Id = "glass-borosilicate", Name = "Borosilicate Glass", UnbakedRate = 5e-9, BakedRate = 1e-11 },
        new() { Id = "alumina", Name = "Alumina Ceramic",      UnbakedRate = 3e-9,   BakedRate = 1e-11 },
        new() { Id = "steel-mild", Name = "Mild Steel (nickel plated)", UnbakedRate = 1e-8, BakedRate = 5e-10 },
        new() { Id = "ptfe",   Name = "PTFE",                  UnbakedRate = 2e-8,   BakedRate = 1e-9 },
        new() { Id = "viton",  Name = "Viton (FKM)",           UnbakedRate = 1e-7,   BakedRate = 2e-9 },
    ]);
}
