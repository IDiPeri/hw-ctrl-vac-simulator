using System.Text.Json;
using System.Text.Json.Serialization;

namespace VacuumSim.Core.Model;

/// <summary>Root of a system configuration file.</summary>
public sealed class SystemDefinition
{
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyOrder(-10)] public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    [JsonPropertyOrder(-9)] public string Name { get; set; } = "Untitled system";
    [JsonPropertyOrder(-8)] public string Description { get; set; } = "";
    public double DefaultTemperatureC { get; set; } = 20;
    public List<SourceDefinition> Sources { get; set; } = [];
    public List<VolumeDefinition> Volumes { get; set; } = [];
    public List<ConnectionDefinition> Connections { get; set; } = [];
    public List<PumpDefinition> Pumps { get; set; } = [];
    [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownProperties { get; set; }

    [JsonIgnore]
    public IEnumerable<ComponentDefinition> Components =>
        Sources.Cast<ComponentDefinition>().Concat(Volumes).Concat(Connections).Concat(Pumps);

    public ComponentDefinition Find(string id) =>
        Components.FirstOrDefault(c => c.Id == id) ?? throw new KeyNotFoundException($"No component with id '{id}'.");
}
