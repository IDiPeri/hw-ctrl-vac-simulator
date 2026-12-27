# Vacuum Simulator

Simulates a vacuum system of vessels, manifolds, tubes, valves, pumps and gas sources, and connects it to control
software through the same IO points real hardware would have. A dark WPF application shows and operates it; the
simulation is a separate library with no UI, so it can stand in for hardware in unit tests.

| Project | Purpose |
| --- | --- |
| `src/VacuumSim.Core` | Definitions, JSON files, IO bus, simulator, IO logs. .NET 8, no dependencies |
| `src/VacuumSim.App` | WPF application (MVVM, CommunityToolkit.Mvvm) |
| `src/VacuumSim.Installer` | WiX 5 installer (MSI) |
| `tests/*` | Tests for both |

```powershell
dotnet run --project src/VacuumSim.App
dotnet test
```

User documentation: [user guide](docs/user-guide.md), [components](docs/components.md) and [data files](docs/data-files.md).

## Building the installer

```powershell
dotnet build src/VacuumSim.Installer -c Release
```

This publishes the application and writes `src/VacuumSim.Installer/bin/x64/Release/VacuumSimulator.msi`. The MSI is 64-bit,
installs for all users and includes the .NET runtime. Raise `Version` in `Directory.Build.props` for each release so that
it upgrades the installed one. Uninstalling leaves `%ProgramData%\VacuumSimulator` in place. A Debug build of the solution
skips the installer. To open the project in Visual Studio, install the HeatWave extension.

## Using the application

- **Configure** (at start): right-click any component to change it. Use the menu at the top left to open and save systems.
- **Simulate** (Start, F5): right-click valves and pumps to operate them, at 1x, 2x, 5x or 10x. Configuration is locked.
  Hover over a component to see its IO values.
- **Playback** (menu > Play back IO log): seek anywhere in a recording. *Compare with simulation* simulates from that
  moment using the recorded commands and shows predicted beside recorded pressures. *Continue live from here* hands
  control to you.

To pump down the default chamber: turn on the rough pump, open the foreline valve, turn on the turbo pump. It passes
1e-7 Torr in about 6 simulated minutes. Close the foreline valve while roughing the air lock with the shared rough pump;
otherwise the burst of gas backs up through the turbo pump and the chamber rises to about 2 Torr.

Files are in `%ProgramData%\VacuumSimulator`: `Systems\*.json`, `Materials.json` (the shared material list; entries here
override the built-in ones) and `Logs\*.jsonl` (one per simulation run).

## Using the simulator in unit tests

```csharp
var sim = new VacuumSimulator(DefaultSystem.Create());        // or SystemStore.Load(path)
IIoBus io = sim.Io;                                           // give this to the code under test

io.WriteBit("RoughPump.Run", true);
io.WriteBit("AirLockRough.Open", true);
bool ok = sim.RunUntil(() => io.Read("AirLock.Pressure") < 0.05, TimeSpan.FromMinutes(2));

sim.ForceReadback("Chamber.Pressure", 0);                     // unplug a gauge
sim.ForceReadback("SlitValve.IsOpened", 1);                   // stick a sensor
```

Time moves only when `Advance` or `RunUntil` is called, so tests are fast and repeatable.

To show or record real hardware, write an adapter that keeps an `IIoBus` in step with it. `IoLogRecorder` records any
`IIoBus`.

## System files

`schemaVersion` is required. Each volume, connection and pump has a `type`. Properties the application does not know are
kept when it saves. The complete example is `Systems\DefaultSystem.json`.

- **Change the format:** raise `SystemDefinition.CurrentSchemaVersion` and add an `ISchemaMigration`.
- **Add a pump type:** derive from `PumpDefinition`, add its `JsonDerivedType` line, and register an `IPumpModel` with
  `PumpModelFactory`.
- **Add bakeout, humidity or temperature effects:** implement `IOutgassingModel`, which receives the volume, pressure,
  temperature and time step.

## The model

- One total pressure per volume, treated as N2/air. No separate gas species, so no water or helium behaviour.
- Tubes and apertures cover molecular through viscous and choked flow. Closed valves are left out of the calculation.
- Pressures are solved implicitly every 20 ms; readbacks refresh every 100 ms.
- Outgassing is constant for a material and condition. Built-in rates are representative values for clean surfaces
  (unbaked: after about 10 hours of pumping) and vary widely in practice. Because the rate does not decay, the last part
  of a pumpdown is faster than on real hardware. A volume's temperature affects conductance but not yet outgassing.
- A turbo pump needs low inlet and foreline pressures to reach speed and compress. Stopped, it is only a restriction.
