using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VacuumSim.App.Services;
using VacuumSim.App.ViewModels.Editors;
using VacuumSim.Core.Io;
using VacuumSim.Core.Logging;
using VacuumSim.Core.Model;
using VacuumSim.Core.Persistence;
using VacuumSim.Core.Simulation;

namespace VacuumSim.App.ViewModels;

public enum AppMode { Configure, Simulate, Playback }

/// <summary>
/// Owns the open system and moves between configuring it, simulating it and playing back a log.
/// The view calls <see cref="Tick"/> with elapsed wall-clock time; nothing here depends on a timer.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, ICanvasHost, IDisposable
{
    private const string SystemFilter = "System definition (*.json)|*.json";
    private const string LogFilter = "IO log (*.jsonl)|*.jsonl|All files|*.*";

    private readonly SystemStore _store;
    private readonly IDialogService _dialogs;
    private SystemDefinition _system;
    private string _savedJson = "";
    private string? _path;
    private VacuumSimulator? _simulator;
    private IoLogRecorder? _recorder;
    private IoLogPlayer? _player;
    private LogComparison? _comparison;
    /// <summary>Simulator time at which this session began; not zero after continuing from a recording.</summary>
    private TimeSpan _sessionStart;

    public MainViewModel(SystemStore store, IDialogService dialogs)
    {
        (_store, _dialogs) = (store, dialogs);
        _system = DefaultSystem.Create();
        _canvas = new(_system, new IoBus(IoMap.PointsOf(_system)), this);
        try
        {
            store.Initialize();
            _system = store.Load(store.DefaultSystemPath);
            _path = store.DefaultSystemPath;
        }
        catch (Exception e) when (IsFileError(e))
        {
            // Keep the unreadable file: without a path, saving asks where to put the built-in system.
            dialogs.ShowError("Default system not loaded", $"{e.Message}\n\nThe built-in default system is shown instead.");
        }
        MarkSaved();
        ShowConfiguration();
    }

    [ObservableProperty] private CanvasViewModel _canvas;
    [ObservableProperty] private bool _isMenuOpen;
    [ObservableProperty] private double _speed = 1;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _timeText = "";
    [ObservableProperty] private double _zoom = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfiguring), nameof(IsSimulating), nameof(IsPlayback), nameof(ModeText), nameof(CanOperate), nameof(CanConfigure))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(SaveCommand), nameof(SaveAsCommand), nameof(EditSystemCommand), nameof(StartCommand),
        nameof(StopCommand), nameof(PlayPauseCommand), nameof(OpenLogCommand), nameof(ContinueLiveCommand))]
    private AppMode _mode;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PlayPauseText))] private bool _isRunning;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Title))] private bool _isDirty;
    [ObservableProperty] private bool _isComparing;

    public IReadOnlyList<double> Speeds { get; } = [1, 2, 5, 10];
    public bool IsConfiguring => Mode == AppMode.Configure;
    public bool IsSimulating => Mode == AppMode.Simulate;
    public bool IsPlayback => Mode == AppMode.Playback;
    public bool CanOperate => IsSimulating;
    public bool CanConfigure => IsConfiguring;
    public string ModeText => Mode switch { AppMode.Simulate => "SIMULATION", AppMode.Playback => "PLAYBACK", _ => "CONFIGURE" };
    public string PlayPauseText => IsRunning ? "Pause" : "Play";
    public string Title => $"{(_player?.Log.System ?? _simulator?.Definition ?? _system).Name}{(IsDirty ? " *" : "")}";
    public SystemDefinition CurrentSystem => _system;
    public VacuumSimulator? Simulator => _simulator;

    // ------------------------------------------------------------ files

    [RelayCommand(CanExecute = nameof(IsConfiguring))]
    private void Open()
    {
        IsMenuOpen = false;
        if (!ConfirmDiscard()) return;
        if (_dialogs.PickFileToOpen("Open system", SystemFilter, _store.SystemsFolder) is not { } path) return;
        try { _system = _store.Load(path); }
        catch (Exception e) when (IsFileError(e)) { _dialogs.ShowError("The system could not be opened", e.Message); return; }
        _path = path;
        MarkSaved();
        ShowConfiguration();
    }

    [RelayCommand(CanExecute = nameof(IsConfiguring))]
    private void Save() { IsMenuOpen = false; TrySave(_path); }

    [RelayCommand(CanExecute = nameof(IsConfiguring))]
    private void SaveAs() { IsMenuOpen = false; TrySave(null); }

    private bool TrySave(string? path)
    {
        path ??= _dialogs.PickFileToSave("Save system", SystemFilter, _store.SystemsFolder, string.Join("_", _system.Name.Split(Path.GetInvalidFileNameChars())));
        if (path is null) return false;
        try { _store.Save(_system, path); }
        catch (Exception e) when (IsFileError(e)) { _dialogs.ShowError("The system could not be saved", e.Message); return false; }
        _path = path;
        MarkSaved();
        Status = $"Saved to {path}";
        return true;
    }

    /// <summary>Offers to save unsaved changes. Returns false if the user wants to stay.</summary>
    public bool ConfirmDiscard() => !IsDirty || _dialogs.AskToSave(_system.Name) switch
    {
        SaveChoice.Save => TrySave(_path),
        SaveChoice.Discard => true,
        _ => false,
    };

    private void MarkSaved() { _savedJson = SystemDefinitionSerializer.Serialize(_system); UpdateDirty(); }
    private void UpdateDirty() { IsDirty = SystemDefinitionSerializer.Serialize(_system) != _savedJson; OnPropertyChanged(nameof(Title)); }

    private static bool IsFileError(Exception e) =>
        e is IOException or UnauthorizedAccessException or SystemDefinitionException or InvalidDataException or NotSupportedException or System.Security.SecurityException;

    // ------------------------------------------------------------ configuration

    [RelayCommand(CanExecute = nameof(IsConfiguring))]
    private void EditSystem() { IsMenuOpen = false; Edit(new SystemEditor(_system)); }

    public void Configure(ComponentDefinition component) => Edit(EditorFactory.For(component, _store.Materials));

    private void Edit(EditorViewModel editor)
    {
        var before = SystemDefinitionSerializer.Serialize(_system);
        if (!_dialogs.Edit(editor)) return;
        var errors = SystemValidator.Validate(_system, _store.Materials);
        if (errors.Count > 0)
        {
            _system = SystemDefinitionSerializer.Deserialize(before);
            _dialogs.ShowError("The change was not applied", string.Join("\n", errors));
        }
        UpdateDirty();
        ShowConfiguration();
    }

    /// <summary>Shows the system at its starting point.</summary>
    private void ShowConfiguration()
    {
        Mode = AppMode.Configure;
        // A simulator that never advances puts the initial conditions on the bus the same way a run would.
        Show(_system, new VacuumSimulator(_system, _store.Materials).Io);
        TimeText = "";
        Status = "Right-click a component to configure it. Press Start to operate the system.";
    }

    private void Show(SystemDefinition system, IIoBus bus)
    {
        Canvas.Dispose();
        Canvas = new(system, bus, this);
        OnPropertyChanged(nameof(Title));
    }

    partial void OnModeChanged(AppMode value) => Canvas.OnModeChanged();

    // ------------------------------------------------------------ simulation

    [RelayCommand(CanExecute = nameof(IsConfiguring))]
    private void Start() => StartSimulation(new VacuumSimulator(SystemDefinitionSerializer.Clone(_system), _store.Materials));

    private void StartSimulation(VacuumSimulator simulator)
    {
        IsMenuOpen = false;
        _simulator = simulator;
        _sessionStart = simulator.Time;
        Status = "Right-click valves and pumps to operate them.";
        var start = simulator.Time;
        try
        {
            Directory.CreateDirectory(_store.LogsFolder);
            var file = Path.Combine(_store.LogsFolder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}.jsonl");
            _recorder = new(new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read)), simulator.Io, simulator.Definition, () => simulator.Time - start);
            Status += $" Recording to {file}";
        }
        catch (Exception e) when (IsFileError(e)) { _dialogs.ShowError("This run will not be recorded", e.Message); }
        Mode = AppMode.Simulate;
        Show(simulator.Definition, simulator.Io);
        IsRunning = true;
        UpdateTime();
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        EndSession();
        ShowConfiguration();
    }
    private bool CanStop => !IsConfiguring;

    private void EndSession()
    {
        IsRunning = false;
        IsComparing = false;
        CloseRecorder();
        (_simulator, _player) = (null, null);
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(Duration));
    }

    private void CloseRecorder()
    {
        var recorder = _recorder;
        _recorder = null;
        try { recorder?.Dispose(); }
        catch (IOException e) { _dialogs.ShowError("The recording is incomplete", e.Message); }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void PlayPause()
    {
        if (!IsRunning && _player is { AtEnd: true }) Position = 0;
        IsRunning = !IsRunning;
    }

    /// <summary>Moves the active session on by an amount of real time.</summary>
    public void Tick(TimeSpan elapsed)
    {
        if (!IsRunning) return;
        // After a stall, such as the PC sleeping, carry on rather than race to catch up.
        var time = (elapsed > TimeSpan.FromSeconds(0.5) ? TimeSpan.FromSeconds(0.5) : elapsed) * Speed;
        if (_simulator is not null)
        {
            try { _simulator.Advance(time); _recorder?.Flush(); }
            catch (IOException e)
            {
                IsRunning = false;
                CloseRecorder();
                _dialogs.ShowError("Recording stopped", e.Message);
            }
        }
        else if (_player is not null)
        {
            _player.Advance(time);
            _comparison?.AdvanceTo(_player.Position);
            if (_comparison is not null) Canvas.ShowSimulated(_comparison.Simulator.Io);
            if (_player.AtEnd) IsRunning = false;
            OnPropertyChanged(nameof(Position));
        }
        UpdateTime();
    }

    private void UpdateTime()
    {
        static string F(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds / 100}";
        TimeText = _simulator is not null ? F(_simulator.Time - _sessionStart) : _player is not null ? $"{F(_player.Position)} / {F(_player.Log.Duration)}" : "";
    }

    // ------------------------------------------------------------ playback

    [RelayCommand(CanExecute = nameof(IsConfiguring))]
    private void OpenLog()
    {
        IsMenuOpen = false;
        if (_dialogs.PickFileToOpen("Open IO log", LogFilter, _store.LogsFolder) is not { } path) return;
        IoLogPlayer player;
        try
        {
            var log = IoLog.Load(path);
            var errors = SystemValidator.Validate(log.System, _store.Materials);
            if (errors.Count > 0) throw new InvalidDataException("The system in the log has problems:\n\n• " + string.Join("\n• ", errors));
            player = new(log);
        }
        catch (Exception e) when (IsFileError(e)) { _dialogs.ShowError("The log could not be opened", e.Message); return; }
        _player = player;
        Mode = AppMode.Playback;
        Show(player.Log.System, player.Bus);
        OnPropertyChanged(nameof(Duration));
        OnPropertyChanged(nameof(Position));
        Status = $"Playing {Path.GetFileName(path)}, recorded {player.Log.StartedUtc.ToLocalTime():g}";
        UpdateTime();
    }

    public double Duration => _player?.Log.Duration.TotalSeconds ?? 0;

    /// <summary>Playback position in seconds; setting it seeks.</summary>
    public double Position
    {
        get => _player?.Position.TotalSeconds ?? 0;
        set
        {
            if (_player is null || Math.Abs(value - Position) < 1e-6) return;
            _player.Seek(TimeSpan.FromSeconds(value));
            if (IsComparing) StartComparison(); // the prediction always starts from the point chosen
            OnPropertyChanged();
            UpdateTime();
        }
    }

    partial void OnIsComparingChanged(bool value)
    {
        if (value && _player is not null) { StartComparison(); return; }
        _comparison = null;
        Canvas.ShowSimulated(null);
    }

    private void StartComparison()
    {
        _comparison = new(_player!.Log, _player.Position, _store.Materials);
        Canvas.ShowSimulated(_comparison.Simulator.Io);
    }

    /// <summary>Leaves the recording and lets the user operate a simulation from this moment on.</summary>
    [RelayCommand(CanExecute = nameof(IsPlayback))]
    private void ContinueLive()
    {
        var simulator = LogComparison.CreateSimulatorAt(_player!.Log, _player.Position, _store.Materials);
        EndSession();
        StartSimulation(simulator);
    }

    [RelayCommand] private void ToggleMenu() => IsMenuOpen = !IsMenuOpen;
    [RelayCommand] private void ZoomBy(double factor) => Zoom = Math.Clamp(Zoom * factor, 0.3, 3);
    [RelayCommand] private void ResetZoom() => Zoom = 1;

    public void Dispose()
    {
        EndSession();
        Canvas.Dispose();
    }
}
