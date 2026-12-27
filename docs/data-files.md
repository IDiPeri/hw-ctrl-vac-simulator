# Data files

The application keeps its files in `%ProgramData%\VacuumSimulator`, usually `C:\ProgramData\VacuumSimulator`. The folder
is hidden in File Explorer; paste the path into the address bar to open it. All users of the PC share it, and
uninstalling the application leaves it in place.

![Files in the data folder and how they relate](images/data-folder.svg)

| File | Purpose | Safe to delete? |
| --- | --- | --- |
| [`Materials.json`](#materialsjson) | Outgassing rates for materials, shared by every system | Yes. It is created again with the built-in values, and your own materials are lost |
| [`Systems\DefaultSystem.json`](#system-files) | The system opened at startup | Yes. It is created again with the original system |
| [`Systems\*.json`](#system-files) | Other systems you have saved | They are your work and are not created again |
| [`Logs\*.jsonl`](#log-files) | Recordings of simulation runs | Yes. They are never deleted automatically |

Files are read when they are opened, and `Materials.json` only at startup. Restart the application after changing it.

You can save systems anywhere; `Systems` is only the folder offered first.

## Editing by hand

`Materials.json` and system files are ordinary [JSON](https://www.json.org) text, which any text editor can change. Keep
a copy first.

- Names such as `volumeLiters` are case-sensitive.
- Write numbers with a decimal point and no units. `1e-7` is allowed.
- A system file may contain `//` comments and trailing commas, but comments are lost when the application saves it.
  `Materials.json` may not contain either.

## System files

One file describes one system: its parts, how they are connected, their starting conditions and their IO points.

![Schema of a system file](images/system-schema.svg)

Fields without `*` can be left out, and then use the defaults below. Properties that the application does not know are kept when
it saves.

### System

| Field | Meaning | Default |
| --- | --- | --- |
| `schemaVersion` * | Version of this file format. Currently `1`. A file with a higher number needs a newer application | |
| `name`, `description` | Shown in the application | |
| `defaultTemperatureC` | Temperature of every volume that does not set its own | 20 |
| `sources`, `volumes`, `connections`, `pumps` | The parts, in any order | empty |

Every part has an `id`, a `name` and a `layout`. The `id` must be unique in the file. Other parts use it to refer to this one, so
change it everywhere or not at all. The `name` is only shown on screen, and the `id` is shown if there is no name.

### Sources

A place with constant pressure, such as the room or a gas supply.

| Field | Meaning | Default |
| --- | --- | --- |
| `kind` | `atmosphere` or `gas`. Affects only how it is drawn | `gas` |
| `gas` | Label such as `N2`. All gases behave alike | `N2` |
| `pressureTorr` | Constant pressure | 760 |

### Volumes

| Field | Meaning | Default |
| --- | --- | --- |
| `type` * | `vessel` or `manifold`. Both behave alike; a manifold's label is drawn beside it | |
| `volumeLiters` | Volume | 1 |
| `surfaceAreaCm2` | Inside area that releases gas | 600 |
| `temperatureC` | Wall temperature. Leave out for the system default | |
| `initialPressureTorr` | Pressure when a simulation starts | 760 |
| `outgas` * | How fast the walls release gas; see below | |
| `gauge` | Leave out if there is no pressure readback | |

**`outgas`**

| Field | Meaning | Default |
| --- | --- | --- |
| `mode` | `material` looks the rate up; `explicit` uses the one given | `material` |
| `material` | `id` of a material in `Materials.json`. Required for `material` | |
| `condition` | `unbaked` or `baked`: which of the material's rates to use | `unbaked` |
| `rateTorrLitersPerSecondCm2` | Rate per cm² of surface. Required for `explicit` | |

**`gauge`**

| Field | Meaning | Default |
| --- | --- | --- |
| `pressure` * | [IO point](#io-points) of the reading | |
| `rangeMinTorr`, `rangeMaxTorr` | Operating range | 1e-3, 1000 |
| `unpluggedThresholdTorr` | At or below this, the gauge is shown as unplugged. Must be below the range | 1e-11 |

### Connections

| Field | Meaning | Default |
| --- | --- | --- |
| `type` * | `tube`, or `directValve` for a valve with no tube | |
| `from`, `to` * | `id` of the volume or source at each end. Gas flows either way | |
| `diameterCm` | Size of a round opening | |
| `slotWidthCm`, `slotHeightCm` | Size of a rectangular opening. Give both; they replace `diameterCm` | |
| `lengthCm` | Length of a `tube` | 100 |
| `valve` | Required for a `directValve` and for any connection to a source | |

**`valve`**

| Field | Meaning | Default |
| --- | --- | --- |
| `kind` | `valve`, `gate` or `door`. Affects only how it is drawn | `valve` |
| `travelTimeSeconds` | Time to open or close fully | 0.2 |
| `initiallyOpen` | Position when a simulation starts | `false` |
| `io.open` * | Command. On opens the valve; off closes it if there is no `close` | |
| `io.close` | Second command, for valves with a separate closing control | |
| `io.openedSensor`, `io.closedSensor` | Position readbacks. Leave out the ones the valve does not have | |

### Pumps

| Field | Meaning | Default: rough | Default: turbo |
| --- | --- | --- | --- |
| `type` * | `rough` or `turbo` | | |
| `inlet` * | `id` of the volume it pumps | | |
| `exhaust` * | `id` of what it exhausts into. For a `turbo` this must be a volume, not a source | | |
| `speedLitersPerSecond` | Pumping speed | 10 | 300 |
| `spinUpSeconds` | Time to reach full speed | 3 | 180 |
| `spinDownSeconds` | Time to stop | 2 | 120 |
| `initiallyOn` | Running at full speed when a simulation starts | `false` | `false` |
| `ultimatePressureTorr` | Lowest pressure it can reach | 5e-3 | |
| `compressionRatio` | Highest exhaust-to-inlet pressure ratio | | 1e9 |
| `maxForelinePressureTorr` | Exhaust pressure above which it stops compressing | | 10 |
| `io.run` * | Command. 1 runs the pump; 0 stops it | | |
| `io.ready`, `io.gettingToSpeed`, `io.braking` | Readbacks. Leave out the ones the pump does not have | | |

### IO points

An IO point is one signal between the control software and the hardware, written `{ "tag": "Door.Open" }`. The tag must be
unique in the file and may be any text, for example your controller's own name for the signal.

- **Commands** go to the hardware; **readbacks** come from it.
- Pressures are numbers in Torr. Every other point is 0 (off) or 1 (on).

### Layout

Where a part is drawn. It has no effect on the simulation. Parts without a layout are placed automatically.

| Field | Meaning |
| --- | --- |
| `x`, `y` | Centre of the part. `x` increases to the right, `y` downwards |
| `width`, `height` | Fixed size for a volume or source. Without them, a volume is sized from its capacity |
| `aspectRatio` | Width ÷ height of a volume sized from its capacity |

### Rules a system must meet

The application checks a file when it opens it and lists everything that is wrong.

- Every `id` and every IO tag is present and unique.
- Every `from`, `to`, `inlet` and `exhaust` names a part that exists. `inlet` must be a volume.
- A connection or pump does not lead back to the same volume.
- Each connection has a diameter or both slot sizes. Connections to a source have a valve.
- Volumes, openings and pumping speeds are above zero. Pressures, areas, lengths and times are not negative.
- Every material is in the material list.

### Smallest useful example

One vessel pumped by one rough pump:

<!-- example:system -->
```json
{
  "schemaVersion": 1,
  "name": "Test vessel",
  "sources": [ { "id": "Room", "kind": "atmosphere" } ],
  "volumes": [
    {
      "type": "vessel",
      "id": "Vessel",
      "volumeLiters": 20,
      "surfaceAreaCm2": 5000,
      "outgas": { "material": "ss304l" },
      "gauge": { "pressure": { "tag": "Vessel.Pressure" } }
    }
  ],
  "pumps": [
    {
      "type": "rough",
      "id": "Pump",
      "inlet": "Vessel",
      "exhaust": "Room",
      "io": { "run": { "tag": "Pump.Run" }, "ready": { "tag": "Pump.Ready" } }
    }
  ]
}
```

## Materials.json

A list of materials. Vessels refer to them by `id`, so a change here affects every system that uses the material.

| Field | Meaning |
| --- | --- |
| `id` | What system files use. Capital letters do not matter |
| `name` | Shown when choosing a material |
| `unbakedRate` | Outgassing of a clean, unbaked surface, Torr·L/s/cm² |
| `bakedRate` | Outgassing after a bakeout, Torr·L/s/cm² |

To correct a built-in material, change its numbers. To add one, add an entry with a new `id`:

<!-- example:materials -->
```json
[
  {
    "id": "ss304l",
    "name": "304L Stainless Steel (measured)",
    "unbakedRate": 8e-10,
    "bakedRate": 2e-12
  },
  {
    "id": "peek",
    "name": "PEEK",
    "unbakedRate": 4e-8,
    "bakedRate": 1e-9
  }
]
```

Built-in materials missing from the file remain available with their original values. A rate that is left out counts as zero, meaning no
outgassing.

If you send a system file to someone, send any materials you added too.

## Log files

Each simulation run writes one log, named after the local date and time it started, such as
`20261227-162031-053.jsonl` (year, month, day - hour, minute, second - milliseconds). A log records every change of every
IO point at full precision, so playback reproduces the run exactly.

![Schema of a log file](images/log-schema.svg)

| Line | Field | Meaning |
| --- | --- | --- |
| Header | `format`, `logVersion` | Identify the file as a log and give its format version |
| | `startedUtc` | When the run started, in UTC |
| | `system` | Complete copy of the [system](#system-files) that ran |
| Entry | `t` | Simulated seconds since the start. At 10x speed, one real second is ten seconds here |
| | `tag` | IO point that changed |
| | `v` | New value: Torr for a pressure, 0 or 1 for everything else |

- A point keeps its value until its next entry.
- The last line has no `tag`. It only marks when the recording ended.
- If the PC lost power during a run, the log still opens up to where it stopped.
- Materials are not copied into the log. Playback does not need them, but comparing with a simulation uses the rates now
  in `Materials.json`.
- Logs grow with simulated time. The default system writes up to about 6 MB per simulated hour.

Each line is a complete JSON object, so scripts can read a log one line at a time. This PowerShell command lists the chamber
pressures:

```powershell
Get-Content .\20261227-162031-053.jsonl | Select-Object -Skip 1 | ConvertFrom-Json | Where-Object tag -eq 'Chamber.Pressure' | Select-Object t, v
```

Editing a log is not supported.
