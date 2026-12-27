using VacuumSim.App.Services;
using VacuumSim.App.ViewModels;
using VacuumSim.App.ViewModels.Editors;
using VacuumSim.Core.Io;
using VacuumSim.Core.Logging;
using VacuumSim.Core.Model;

namespace VacuumSim.App.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly TestApp _app = new();
    private MainViewModel Main => _app.Main;
    public void Dispose() => _app.Dispose();

    [Fact]
    public void Starts_with_the_default_system_clean_and_not_operable()
    {
        Assert.Empty(_app.Dialogs.Errors);
        Assert.False(Main.IsDirty);
        Assert.True(File.Exists(_app.Store.DefaultSystemPath));
        Assert.False(_app.Item<ValveViewModel>("Door").OpenCommand.CanExecute(null));
        Assert.True(_app.Item<ValveViewModel>("Door").ConfigureCommand.CanExecute(null));
    }

    [Fact]
    public void Editing_marks_dirty_undoing_the_edit_clears_it_and_saving_persists()
    {
        _app.SetNumber("TurboPump", "Pumping speed", "1500");
        Assert.True(Main.IsDirty);
        _app.SetNumber("TurboPump", "Pumping speed", "2200");
        Assert.False(Main.IsDirty);
        _app.SetNumber("TurboPump", "Pumping speed", "1500");
        Main.SaveCommand.Execute(null);
        Assert.False(Main.IsDirty);
        Assert.Equal(1500, _app.Store.Load(_app.Store.DefaultSystemPath).Pumps[0].SpeedLitersPerSecond);
    }

    [Theory]
    [InlineData(SaveChoice.Cancel, false, 2200)]
    [InlineData(SaveChoice.Discard, true, 2200)]
    [InlineData(SaveChoice.Save, true, 1500)]
    public void Leaving_with_unsaved_changes_asks_first(SaveChoice choice, bool mayLeave, double savedSpeed)
    {
        Assert.True(Main.ConfirmDiscard());
        Assert.Equal(0, _app.Dialogs.SaveQuestions);
        _app.SetNumber("TurboPump", "Pumping speed", "1500");
        _app.Dialogs.Choice = choice;
        Assert.Equal(mayLeave, Main.ConfirmDiscard());
        Assert.Equal(1, _app.Dialogs.SaveQuestions);
        Assert.Equal(savedSpeed, _app.Store.Load(_app.Store.DefaultSystemPath).Pumps[0].SpeedLitersPerSecond);
    }

    [Theory]
    [InlineData("")] [InlineData("abc")] [InlineData("0")] [InlineData("-5")] [InlineData("NaN")]
    public void Bad_numbers_are_refused(string text)
    {
        _app.SetNumber("Chamber", "Volume", text);
        Assert.False(Main.IsDirty);
        Assert.Equal(1000, Main.CurrentSystem.Volumes.Single(v => v.Id == "Chamber").VolumeLiters);
    }

    [Fact]
    public void Valve_io_can_be_reconfigured()
    {
        _app.Dialogs.OnEdit = e =>
        {
            var controls = e.Fields.OfType<ChoiceField>().Single(f => f.Label == "Pneumatic controls");
            controls.Selected = controls.Choices[1];
            e.Fields.OfType<CheckField>().Single(f => f.Label == "Opened sensor").Value = false;
            e.Fields.OfType<CheckField>().Single(f => f.Label == "Open at start").Value = true;
        };
        _app.Item<ValveViewModel>("SlitValve").ConfigureCommand.Execute(null);
        var io = ((ConnectionDefinition)Main.CurrentSystem.Find("SlitValve")).Valve!.Io;
        Assert.Equal("SlitValve.Close", io.Close!.Tag);
        Assert.Null(io.OpenedSensor);
        Assert.NotNull(io.ClosedSensor);
        Assert.Equal(ValveState.Open, _app.Item<ValveViewModel>("SlitValve").State);
    }

    [Fact]
    public void An_edit_that_breaks_the_system_is_rolled_back()
    {
        // A hand-made file can already use the tag that enabling a sensor would create.
        var s = DefaultSystem.Create();
        ((ConnectionDefinition)s.Find("AirLockVent")).Valve!.Io.Open.Tag = "ChamberVent.IsOpened";
        _app.Dialogs.OpenPath = Path.Combine(_app.Store.SystemsFolder, "clash.json");
        _app.Store.Save(s, _app.Dialogs.OpenPath);
        Main.OpenCommand.Execute(null);
        _app.Dialogs.OnEdit = e => e.Fields.OfType<CheckField>().Single(f => f.Label == "Opened sensor").Value = true;
        _app.Item<ValveViewModel>("ChamberVent").ConfigureCommand.Execute(null);
        Assert.Contains("ChamberVent.IsOpened", Assert.Single(_app.Dialogs.Errors));
        Assert.False(Main.IsDirty);
    }

    [Fact]
    public void Unreadable_file_keeps_the_current_system()
    {
        _app.Dialogs.OpenPath = Path.Combine(_app.Store.SystemsFolder, "bad.json");
        File.WriteAllText(_app.Dialogs.OpenPath, "{ \"schemaVersion\": 99 }");
        Main.OpenCommand.Execute(null);
        Assert.Contains("schema version 99", Assert.Single(_app.Dialogs.Errors));
        Assert.Equal("Air Lock and Chamber", Main.CurrentSystem.Name);
    }

    [Fact]
    public void Simulation_allows_operating_but_not_configuring()
    {
        Main.StartCommand.Execute(null);
        var door = _app.Item<ValveViewModel>("Door");
        Assert.False(door.ConfigureCommand.CanExecute(null));
        Assert.False(Main.EditSystemCommand.CanExecute(null));
        Assert.False(Main.SaveCommand.CanExecute(null));

        door.OpenCommand.Execute(null);
        Assert.Equal(1, Main.Simulator!.Io.Read("Door.Open"));
        Assert.Equal(ValveState.Opening, door.State);
        _app.Run(1.5);
        Assert.Equal(ValveState.Open, door.State);

        var pump = _app.Item<PumpViewModel>("RoughPump");
        pump.TurnOnCommand.Execute(null);
        _app.Run(1);
        Assert.Equal(PumpState.GettingToSpeed, pump.State);
        _app.Run(3);
        Assert.Equal(PumpState.Ready, pump.State);
        pump.TurnOffCommand.Execute(null);
        _app.Run(0.5);
        Assert.Equal(PumpState.Braking, pump.State);
    }

    [Fact]
    public void Nonsense_pump_feedback_is_shown_as_a_fault()
    {
        Main.StartCommand.Execute(null);
        Main.Simulator!.ForceReadback("TurboPump.Ready", 1);
        Main.Simulator.ForceReadback("TurboPump.Braking", 1);
        var pump = _app.Item<PumpViewModel>("TurboPump");
        Assert.Equal(Tone.Fault, pump.Tone);
        Assert.Equal("Invalid: Ready + Braking", pump.StateText);
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(5)] [InlineData(10)]
    public void Speed_scales_simulated_time(double speed)
    {
        Main.StartCommand.Execute(null);
        Main.Speed = speed;
        _app.Run(4);
        Assert.Equal(4 * speed, Main.Simulator!.Time.TotalSeconds, 1);
        Main.PlayPauseCommand.Execute(null);
        _app.Run(1);
        Assert.Equal(4 * speed, Main.Simulator.Time.TotalSeconds, 1);
    }

    [Fact]
    public void A_run_is_recorded_and_can_be_replayed_compared_and_continued()
    {
        Main.StartCommand.Execute(null);
        Main.Speed = 10;
        _app.Item<PumpViewModel>("RoughPump").TurnOnCommand.Execute(null);
        _app.Item<ValveViewModel>("AirLockRough").OpenCommand.Execute(null);
        _app.Run(2);
        double at20 = Main.Simulator!.Io.Read("AirLock.Pressure");
        string shownAt20 = _app.Item<VolumeViewModel>("AirLock").Reading;
        _app.Run(2);
        Main.StopCommand.Execute(null);
        Assert.True(Main.IsConfiguring);
        Assert.False(Main.IsDirty);

        _app.Dialogs.OpenPath = Directory.GetFiles(_app.Store.LogsFolder).Single();
        Main.OpenLogCommand.Execute(null);
        Assert.Empty(_app.Dialogs.Errors);
        Assert.Equal(40, Main.Duration, 1);
        Assert.False(_app.Item<ValveViewModel>("Door").OpenCommand.CanExecute(null));

        Main.Position = 20;
        Assert.Equal(shownAt20, _app.Item<VolumeViewModel>("AirLock").Reading);
        Assert.Equal(PumpState.Ready, _app.Item<PumpViewModel>("RoughPump").State);

        Assert.Null(_app.Item<VolumeViewModel>("AirLock").SimulatedReading);
        Main.IsComparing = true;
        Assert.Equal(shownAt20, _app.Item<VolumeViewModel>("AirLock").SimulatedReading);

        Main.ContinueLiveCommand.Execute(null);
        Assert.True(Main.IsSimulating);
        Assert.StartsWith("00:00:00", Main.TimeText);
        Assert.Equal(1, Main.Simulator!.Io.Read("AirLock.Pressure") / at20, 2);
        Assert.True(_app.Item<ValveViewModel>("Door").OpenCommand.CanExecute(null));
        _app.Run(1);
        Main.StopCommand.Execute(null);

        // The continued run is a recording of its own, starting at zero.
        var log = IoLog.Load(Directory.GetFiles(_app.Store.LogsFolder).Order().Last());
        Assert.Equal(TimeSpan.Zero, log.Entries[0].Time);
        Assert.Equal(10, log.Duration.TotalSeconds, 1);
    }

    [Fact]
    public void Playback_stops_at_the_end_and_play_starts_over()
    {
        Main.StartCommand.Execute(null);
        _app.Run(2);
        Main.StopCommand.Execute(null);
        _app.Dialogs.OpenPath = Directory.GetFiles(_app.Store.LogsFolder).Single();
        Main.OpenLogCommand.Execute(null);
        Main.PlayPauseCommand.Execute(null);
        _app.Run(3);
        Assert.False(Main.IsRunning);
        Assert.Equal(2, Main.Position, 1);
        Main.PlayPauseCommand.Execute(null);
        Assert.Equal(0, Main.Position, 1);
        Assert.True(Main.IsRunning);
    }
}
