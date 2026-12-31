# Game Mode

A small Windows app that switches my PC into "Game Mode" before playing a game, and back into "Desktop Mode" when I'm done.

This started as a script and predates Microsoft's "Game Mode" option in Windows. I'm not changing the name.

## What it does

| | Game Mode | Desktop Mode |
|---|---|---|
| Programs | Closes and launches the ones you list | Closes and launches the ones you list |
| Game launcher | Opens | - |
| Windows Game Mode option | Turned on if it's off | - |
| Power plan | High performance | Balanced |
| Nvidia digital vibrance | About 60% | 50% (Nvidia's default) |
| Volume | 100% | 0% |
| HDR | On | Off |
| Sound | Plays after a short delay, to verify speakers/headphones are working | - |

The game launcher lists the shortcuts found in the Steam, Games, and Call of Duty Start Menu folders. Pick one and click OK to start it.

The main window also has a small button to toggle HDR by itself, and one to open the settings.

## Settings

Settings are in `GameMode.ini`, next to `GameMode.exe`. It's created with my defaults if it doesn't exist, so change the program lists to suit your PC. Changes apply the next time you click a mode button.

| Section | What goes in it |
|---|---|
| `[GameMode]`, `[DesktopMode]` | Turn each step on (`1`) or off (`0`). `PlaySound` is the delay in seconds, or `0` for no sound. |
| `[GameModeLaunchAlso]`, `[DesktopModeLaunchAlso]` | Programs to launch, one full path per line. Any that don't exist are skipped. |
| `[GameModeKillAlso]`, `[DesktopModeKillAlso]` | Programs to close, one process name or path per line. |
| `[VibranceSettings]` | Digital vibrance for each mode, from `0` (50%) to `63` (100%). |
| `[GameSelectorFolders]` | Start Menu folders the game launcher looks in. |
| `[GameSelectorExclusions]` | Shortcut names to leave out of the game launcher. |

Lines starting with `;` are ignored.

Programs are force closed, so save your work before switching modes.

## Requirements

- 64-bit Windows with .NET Framework 4.7.2 or later
- An Nvidia graphics card for digital vibrance (skipped without one)
- An HDR display for HDR

## Building

Keep `GameMode.cs`, `gamemode.wav`, and `GameMode-Build.bat` in the same folder and run `GameMode-Build.bat`. It uses the C# compiler built into Windows, so there's nothing to install.
