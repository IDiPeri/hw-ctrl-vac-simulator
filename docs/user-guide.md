# User guide

The application draws a vacuum system from the side and lets you operate it as if it were connected to real hardware.
Vessels are drawn in proportion to their size; pipes light up when their valve is open or their pump is running.

![The main window in configuration mode](images/configure.png)

The label beside the system name shows the current mode.

| Mode | What you can do | How to enter it |
| --- | --- | --- |
| **Configure** | Change components, starting conditions and settings; open and save systems | At startup, or **Stop** |
| **Simulation** | Open and close valves, turn pumps on and off, watch pressures | **Start** |
| **Playback** | Watch a recorded run and move to any moment in it | Menu > **Play back IO log** |

## Configure a system

Right-click any component and choose **Configure**. [Components](components.md) explains the settings. They include the
starting conditions: a vessel's initial pressure, whether a valve starts open and whether a pump starts running.

Menu > **System settings** changes the system's name, description and default temperature.

A `*` after the system name means there are unsaved changes. The application asks about them before it exits or opens
another system. Undoing a change by hand removes the `*`.

You cannot add, remove or move components in the application yet. To do that, edit the system's file; see
[Data files](data-files.md).

## Run a simulation

1. Press **Start**.
2. Right-click a valve and choose **Open** or **Close**, or a pump and choose **Turn on** or **Turn off**.
3. Choose **1x**, **2x**, **5x** or **10x** to change how fast time passes. **Pause** holds it.
4. Press **Stop** to return to configuration. The system goes back to its starting conditions.

Hover over a component to see its IO points and their present values. Everything on screen comes from these IO points,
as it would with real hardware.

Every run is recorded automatically. The status bar shows the file.

### Pump down the chamber

These steps use the default system, starting at atmosphere.

1. Turn on the **Rough Pump**.
2. Open the **Foreline Valve**. The rough pump now draws on the chamber through the stopped turbo pump.
3. Turn on the **Turbo Pump**. It shows *Getting to speed* until the pressure is low enough for it to spin up.

The chamber passes 1e-7 Torr after about 6 simulated minutes, well under a minute at 10x.

### Load through the air lock

Start with the chamber under vacuum and the air lock at atmosphere, with its door closed.

1. Close the **Foreline Valve**. The turbo pump can run without it for the short time this takes.
2. Open **Air Lock Roughing** and wait until the air lock reads below about 0.05 Torr.
3. Close **Air Lock Roughing**, then open the **Foreline Valve** again.
4. Open the **VAT Slit Valve**. The chamber pressure rises briefly and recovers.
5. To unload, close the **VAT Slit Valve**, open **Air Lock Vent** until the air lock reaches 760 Torr, close it, and
   open the **Door**.

> **Do not skip step 1.** The air lock and the turbo pump share one rough pump. With the foreline valve open, gas from
> the air lock backs up through the turbo pump and the chamber rises to about 2 Torr.

There are no interlocks. The simulator lets you make mistakes, such as opening the slit valve to a vented air lock,
and shows what follows.

### Vent the chamber

1. Close the **VAT Slit Valve**.
2. Turn off the **Turbo Pump**, close the **Foreline Valve**, and wait until the pump shows *Off*.
3. Open **Chamber Vent** until the chamber reaches 760 Torr, then close it.

## Play back a recording

Return to configuration, then choose Menu > **Play back IO log** and pick a file.

![Playback with the simulation comparison on](images/playback.png)

- **Play** runs the recording at the chosen speed. Drag the slider to move to any moment.
- **Compare with simulation** simulates forward from the present moment, using the recorded commands. Each gauge then
  shows the recorded pressure with the predicted one below it, marked *sim*. Moving the slider restarts the prediction
  from the new position.
- **Continue live from here** leaves the recording and starts a simulation in the same state, which you control. It is
  recorded as a new run.

A recording holds the system it was made with, so it plays correctly even if you have since changed or deleted that
system. Your own open system comes back when you press **Stop**.

When you compare or continue, pressures without a gauge and pump speeds are estimated from the preceding minutes of the
recording, because the log does not contain them.

## Keyboard and mouse

| Key | Action |
| --- | --- |
| F5 | Start the simulation |
| Shift+F5 | Stop |
| Ctrl+O | Open a system |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save as |
| Ctrl+L | Play back an IO log |
| Ctrl+mouse wheel | Zoom |

## If something goes wrong

| Problem | Cause and remedy |
| --- | --- |
| Menu items or right-click entries are grey | They belong to another mode. Configure in configuration mode; operate during a simulation |
| "Default system not loaded" at startup | `DefaultSystem.json` or `Materials.json` cannot be read. The message gives the reason. The built-in system is shown and your file is left alone. Correct the file, or move it away and restart to get a new one |
| A system will not open | The message lists every problem found in the file. See [Data files](data-files.md#rules-a-system-must-meet) |
| A system cannot be saved | On a shared PC, Windows may stop you changing a file that another user created. Use **Save as** with a new name |
| "This run will not be recorded" | The log could not be created, for example because the disk is full. The simulation still runs |
