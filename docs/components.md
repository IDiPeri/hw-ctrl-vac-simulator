# Components

What the simulator can currently model, how each item behaves, and what you see on screen.

- [Vessels and manifolds](#vessels-and-manifolds)
- [Outgassing and materials](#outgassing-and-materials)
- [Pressure gauges](#pressure-gauges)
- [Gas sources and the room](#gas-sources-and-the-room)
- [Tubes and direct valves](#tubes-and-direct-valves)
- [Valves](#valves)
- [Rough pumps](#rough-pumps)
- [Turbo pumps](#turbo-pumps)
- [Pump states](#pump-states)
- [Colours](#colours)
- [What is not modelled](#what-is-not-modelled)

Pressures are in Torr, volumes in litres, lengths in centimetres, areas in cm² and pumping speeds in L/s.

## Vessels and manifolds

Both hold gas at one uniform pressure. They behave identically; a manifold is only drawn differently. Each has:

- a **volume** and an **initial pressure**
- a **surface area** and an outgassing rate, which together give the gas load from its walls
- a **temperature**, or the system's default. It affects flow through connected tubes and valves, but not yet outgassing
- optionally, a **pressure gauge**

A vessel's colour runs from grey at atmosphere to deep blue at high vacuum, following its gauge. One without a working
gauge keeps a neutral colour.

## Outgassing and materials

Walls release gas at a constant rate: rate per cm² × surface area. Set the rate directly, or choose a material and
whether it is baked. The built-in materials, in Torr·L/s/cm²:

| Material | Unbaked | Baked |
| --- | --- | --- |
| 304 Stainless Steel | 2e-9 | 3e-12 |
| 304L Stainless Steel | 2e-9 | 2e-12 |
| 316L Stainless Steel | 1.5e-9 | 1e-12 |
| 316LN Stainless Steel | 1.5e-9 | 5e-13 |
| 6061 Aluminum | 4e-9 | 1e-11 |
| OFHC Copper | 3e-9 | 2e-12 |
| Titanium Grade 2 | 2e-9 | 1e-12 |
| Borosilicate Glass | 5e-9 | 1e-11 |
| Alumina Ceramic | 3e-9 | 1e-11 |
| Mild Steel (nickel plated) | 1e-8 | 5e-10 |
| PTFE | 2e-8 | 1e-9 |
| Viton (FKM) | 1e-7 | 2e-9 |

These are representative values for clean surfaces, not measurements of your equipment. Real rates vary by a factor of
ten or more. "Unbaked" means after about 10 hours under vacuum. If you have a measured rate, enter it, or change the
material in [`Materials.json`](data-files.md#materialsjson).

The lowest pressure a chamber reaches is roughly its gas load ÷ pumping speed. In the default system that is
2e-9 × 70 000 cm² ÷ 2200 L/s ≈ 6e-8 Torr.

## Pressure gauges

A gauge has an operating range and an unplugged threshold.

| Reading | Shown as |
| --- | --- |
| Within the range | The pressure |
| At or below the range minimum | `<` the minimum, in amber |
| At or above the range maximum | `>` the maximum, in amber |
| At or below the unplugged threshold | **Unplugged**, in red |
| Not a number | **Invalid reading**, in red |

A simulated gauge stops at the ends of its range, as a real one does. The actual pressure may be beyond it.

## Gas sources and the room

A source has a constant pressure, whatever flows in or out. Use one for the room and one for each gas supply. Every
connection to a source must have a valve. The default N2 supplies are at 780 Torr, slightly above atmosphere.

## Tubes and direct valves

- A **tube** joins two volumes, or a volume and a source. It has a length and may have one valve.
- A **direct valve** joins them with no tube between, such as a slit valve or a door. It behaves as an opening with no
  length.

The opening is round, with a diameter, or a rectangular slot, with a width and height. Flow is calculated for the whole
range from atmosphere to high vacuum, including the limit on how fast gas can rush into a vacuum. A closed valve
passes nothing.

## Valves

A valve is drawn as a general valve, a gate or a door. The bar in the middle lies along the pipe when it is open and
across the pipe when it is closed. All three kinds behave the same.

**Controls.** With one pneumatic control, on opens the valve and off closes it. With two, one opens it and the other
closes it, and it stays where it is when both are off.

**Sensors.** A valve can have an opened sensor, a closed sensor, both or neither.

| State | Meaning |
| --- | --- |
| **Open**, **Closed** | The sensor confirms it. Without a sensor for that position, the last request is assumed to have worked |
| **Opening**, **Closing** | Requested, but not yet confirmed by the sensor |
| **Unknown position** | Two controls, both off, and no sensor is on |
| **Invalid: opened + closed** | Both sensors are on at once |
| **Invalid: open + close requested** | Both controls are on at once |

A valve that shows *Opening* or *Closing* for longer than its travel time is stuck or has a failed sensor.

## Rough pumps

A rough pump removes gas at a constant speed down to its **ultimate pressure**. It can exhaust to the room. When it is
off, it is sealed, so no gas flows back through it.

## Turbo pumps

A turbo pump reaches high vacuum but must exhaust into a volume that another pump keeps at low pressure, its foreline.

- **Spinning up:** it cannot reach full speed until its inlet falls to about 0.1 Torr, so it shows *Getting to speed*
  while the chamber is being rough pumped.
- **Pumping speed:** full speed applies below about 1e-3 Torr at the inlet, and falls off above that.
- **Foreline:** above the **maximum foreline pressure** it stops compressing, and gas flows back into the chamber.
- **Compression ratio:** the highest ratio of exhaust to inlet pressure it can hold.
- **Stopped:** it is only a restriction. Gas flows through it either way, which is how the chamber is rough pumped.

## Pump states

A pump is requested on or off by one control, and may report up to three feedback signals: ready, getting to speed and
braking.

| State | Meaning |
| --- | --- |
| **Off** | Not requested, and no feedback signal is on |
| **Getting to speed** | Spinning up |
| **Ready** | At its intended speed |
| **Braking** | Turned off and slowing down |
| **On** | Requested on; this pump has no ready signal |
| **On, not ready** | Requested on, but no feedback signal is on |
| **Stop requested, still ready** | Turned off, but still reports ready |
| **Invalid: Ready + Braking** | Signals that cannot be true together. The text names the ones that are on |

## Colours

| Colour | Meaning |
| --- | --- |
| Green | Open, ready, or a normal reading |
| Blue | Changing: opening, closing, getting to speed or braking |
| Grey | Closed or off |
| Amber | Needs attention: gauge off scale, position unknown, or feedback that does not match the request |
| Red | Contradictory signals, or an unplugged gauge |

## What is not modelled

- Different gases. All gas is treated as air or N2, so water vapour and helium behaviour are missing.
- Outgassing that falls with time, or changes with temperature, venting, humidity or bakeout. The last part of a pumpdown is therefore
  faster than in reality.
- Titanium sublimation, cryogenic, ion and other pump types.
- Leaks, relief valves and interlocks.
- Pump damage. A real turbo pump vented at full speed may trip or be destroyed; here it only slows down.
