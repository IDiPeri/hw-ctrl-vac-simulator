using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using VacuumSim.Core.Model;

namespace VacuumSim.Core.Persistence;

public sealed class SystemDefinitionException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Upgrades a raw document from one schema version to the next, before it is bound to the model.</summary>
public interface ISchemaMigration
{
    int FromVersion { get; }
    void Apply(JsonObject document);
}

public static class SystemDefinitionSerializer
{
    /// <summary>Add one entry here each time <see cref="SystemDefinition.CurrentSchemaVersion"/> is raised.</summary>
    private static readonly ISchemaMigration[] Migrations = [];

    public static JsonSerializerOptions Options { get; } = CreateOptions(indented: true);
    internal static JsonSerializerOptions Compact { get; } = CreateOptions(indented: false);

    private static JsonSerializerOptions CreateOptions(bool indented) => new()
    {
        WriteIndented = indented,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize(SystemDefinition system) => JsonSerializer.Serialize(system, Options);
    public static SystemDefinition Clone(SystemDefinition system) => Deserialize(Serialize(system));

    /// <summary>Parses and upgrades a definition. Does not validate it; see <see cref="SystemValidator"/>.</summary>
    public static SystemDefinition Deserialize(string json)
    {
        try
        {
            var node = JsonNode.Parse(json, documentOptions: new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return FromNode(node);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException or FormatException)
        {
            throw new SystemDefinitionException($"The file is not a valid system definition. {e.Message}", e);
        }
    }

    private static SystemDefinition FromNode(JsonNode? node)
    {
        if (node is not JsonObject doc) throw new SystemDefinitionException("The file is not a valid system definition.");
        if (doc["schemaVersion"] is not JsonValue v || !v.TryGetValue(out int version))
            throw new SystemDefinitionException("The file has no schemaVersion number, so it is not a system definition.");
        if (version > SystemDefinition.CurrentSchemaVersion)
            throw new SystemDefinitionException($"The file uses schema version {version}, but this version supports up to {SystemDefinition.CurrentSchemaVersion}. Update the application to open it.");
        for (; version < SystemDefinition.CurrentSchemaVersion; version++)
        {
            var step = Migrations.FirstOrDefault(m => m.FromVersion == version)
                ?? throw new SystemDefinitionException($"Schema version {version} is not supported.");
            step.Apply(doc);
            doc["schemaVersion"] = version + 1;
        }
        PutTypeFirst(doc);
        return doc.Deserialize<SystemDefinition>(Options) ?? throw new SystemDefinitionException("The file is empty.");
    }

    /// <summary>System.Text.Json needs "type" to be the first property; hand-edited files need not comply.</summary>
    private static void PutTypeFirst(JsonNode? node)
    {
        if (node is JsonArray array) { foreach (var item in array) PutTypeFirst(item); return; }
        if (node is not JsonObject obj) return;
        if (obj.ContainsKey("type") && obj.First().Key != "type")
        {
            var properties = obj.ToList();
            obj.Clear();
            foreach (var p in properties.OrderBy(p => p.Key == "type" ? 0 : 1)) obj.Add(p.Key, p.Value);
        }
        foreach (var p in obj) PutTypeFirst(p.Value);
    }
}
