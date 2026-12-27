using VacuumSim.Core.Model;
using VacuumSim.Core.Persistence;

namespace VacuumSim.Core.Tests;

public class PersistenceTests
{
    [Fact]
    public void Round_trip_is_lossless()
    {
        var json = SystemDefinitionSerializer.Serialize(DefaultSystem.Create());
        Assert.Equal(json, SystemDefinitionSerializer.Serialize(SystemDefinitionSerializer.Deserialize(json)));
        Assert.Contains("\"schemaVersion\": 1", json);
    }

    [Fact]
    public void Type_may_appear_anywhere_and_unknown_properties_are_kept()
    {
        var s = SystemDefinitionSerializer.Deserialize("""
            { "schemaVersion": 1, "futureSetting": 7,
              "volumes": [ { "id": "A", "volumeLiters": 5, "bakeoutHours": 24, "type": "vessel" } ] }
            """);
        Assert.IsType<VesselDefinition>(Assert.Single(s.Volumes));
        var json = SystemDefinitionSerializer.Serialize(s);
        Assert.Contains("futureSetting", json);
        Assert.Contains("bakeoutHours", json);
    }

    [Theory]
    [InlineData("{ \"schemaVersion\": 99 }", "Update the application")]
    [InlineData("{ }", "schemaVersion")]
    [InlineData("[]", "not a valid")]
    [InlineData("nonsense", "not a valid")]
    [InlineData("{ \"schemaVersion\": 1, \"pumps\": [ { \"type\": \"cryo\", \"id\": \"C\" } ] }", "cryo")]
    public void Unusable_files_give_a_clear_error(string json, string expected) =>
        Assert.Contains(expected, Assert.Throws<SystemDefinitionException>(() => SystemDefinitionSerializer.Deserialize(json)).Message);

    [Fact]
    public void Store_creates_and_reloads_its_files()
    {
        var root = Path.Combine(Path.GetTempPath(), "vacsim-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SystemStore(root);
            store.Initialize();
            var system = store.Load(store.DefaultSystemPath);
            system.Name = "Edited";
            store.Save(system, store.DefaultSystemPath);

            File.WriteAllText(store.MaterialsPath, """[ { "id": "ss304l", "name": "Measured", "unbakedRate": 5e-10 }, { "id": "custom", "name": "Custom" } ]""");
            var again = new SystemStore(root);
            again.Initialize();
            Assert.Equal("Edited", again.Load(again.DefaultSystemPath).Name);
            Assert.Equal(5e-10, again.Materials.Find("ss304l")!.UnbakedRate);
            Assert.NotNull(again.Materials.Find("custom"));
            Assert.NotNull(again.Materials.Find("viton"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Validation_reports_every_problem_at_once()
    {
        var s = DefaultSystem.Create();
        s.Volumes[0].VolumeLiters = 0;
        s.Volumes[1].Outgas.Material = "unobtainium";
        s.Connections[0].Valve!.Io.Open.Tag = "RoughPump.Run";
        s.Connections[2].Valve = null;
        var errors = string.Join("\n", SystemValidator.Validate(s, MaterialLibrary.BuiltIn));
        Assert.Contains("volume must be greater", errors);
        Assert.Contains("unobtainium", errors);
        Assert.Contains("'RoughPump.Run' is used by 2", errors);
        Assert.Contains("needs a valve", errors);
    }
}
