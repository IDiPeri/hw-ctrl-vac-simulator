using System.Text.Json;
using VacuumSim.Core.Model;

namespace VacuumSim.Core.Persistence;

/// <summary>Reads and writes the application's files, by default under %ProgramData%\VacuumSimulator.</summary>
public sealed class SystemStore
{
    public SystemStore(string? root = null)
    {
        Root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VacuumSimulator");
        SystemsFolder = Path.Combine(Root, "Systems");
        LogsFolder = Path.Combine(Root, "Logs");
        DefaultSystemPath = Path.Combine(SystemsFolder, "DefaultSystem.json");
        MaterialsPath = Path.Combine(Root, "Materials.json");
    }

    public string Root { get; }
    public string SystemsFolder { get; }
    public string LogsFolder { get; }
    public string DefaultSystemPath { get; }
    public string MaterialsPath { get; }
    public MaterialLibrary Materials { get; private set; } = MaterialLibrary.BuiltIn;

    /// <summary>Creates the folders, and the default system and material list if they are missing.</summary>
    public void Initialize()
    {
        Directory.CreateDirectory(SystemsFolder);
        Directory.CreateDirectory(LogsFolder);
        if (!File.Exists(DefaultSystemPath)) Save(DefaultSystem.Create(), DefaultSystemPath);
        if (!File.Exists(MaterialsPath))
            WriteAtomically(MaterialsPath, JsonSerializer.Serialize(MaterialLibrary.BuiltIn.Materials, SystemDefinitionSerializer.Options));
        else
            Materials = LoadMaterials();
    }

    private MaterialLibrary LoadMaterials()
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<Material>>(File.ReadAllText(MaterialsPath), SystemDefinitionSerializer.Options) ?? [];
            // File entries win over built-in ones, so sites can correct a rate or add a material.
            return new(list.Concat(MaterialLibrary.BuiltIn.Materials).DistinctBy(m => m.Id, StringComparer.OrdinalIgnoreCase));
        }
        catch (JsonException e) { throw new SystemDefinitionException($"The material list {MaterialsPath} could not be read. {e.Message}", e); }
    }

    public SystemDefinition Load(string path)
    {
        var system = SystemDefinitionSerializer.Deserialize(File.ReadAllText(path));
        var errors = SystemValidator.Validate(system, Materials);
        if (errors.Count > 0) throw new SystemDefinitionException("The system definition has problems:\n\n• " + string.Join("\n• ", errors));
        return system;
    }

    public void Save(SystemDefinition system, string path) => WriteAtomically(path, SystemDefinitionSerializer.Serialize(system));

    // A crash part way through must not destroy the previous file.
    private static void WriteAtomically(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}
