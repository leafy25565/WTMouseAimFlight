# WTMouseAimFlight

Fly planes in Kerbal Space Program 1.12 with your mouse, War Thunder style. Move the green circle where you want to go, and the plane banks, pulls and uses rudder to get there while the camera follows.

## Features
- **Point-to-fly controls:** the autopilot handles pitch, roll and yaw
- **Self-tuning:** adjusts to each plane's control power and eases off if it starts to wobble
- **Angle-of-attack and G limits:** help prevent stalls and ripped-off wings
- **Keyboard override:** hold W/A/S/D/Q/E to take over an axis at any time
- **Free look:** hold right mouse to look around while the plane holds course

## Install
1. Download the zip from [Releases](https://github.com/leafy25565/WTMouseAimFlight/releases).
2. Copy `GameData/WTMouseAimFlight` into your KSP `GameData` folder.
3. Remove the old MouseAimFlight mod if you have it.
4. Load a plane and press **P**.

## Controls
| Key | Action |
|---|---|
| P | Mouse aim on/off |
| Mouse | Move the circle |
| Hold right mouse | Look around |
| Hold Tab | Free the cursor |
| W A S D Q E | Take over that axis while held |
| Alt+P | Settings |

## If a plane...
- **wobbles:** lower Snappiness
- **feels lazy:** raise Snappiness or add control surfaces
- **stalls or flips:** lower Max angle of attack
- **breaks up:** lower Max G

## Luna Multiplayer
Only the pilot using mouse aim needs the mod. It steers through KSP's normal flight controls and saves nothing into your craft. It turns off while you are spectating.

If the server sets `AllowNonListedPlugins` to false in `LMPModControl.xml`, its owner needs to add `WTMouseAimFlight/Plugins/WTMouseAimFlight.dll` to `OptionalPlugins`.

## BDArmory
Uses BDArmory Plus's mouse-aim support so turrets can follow your circle. Turn off the BDArmory AI pilot before using mouse aim.

## Building
Compile everything in `Source` as a C# 7 library that references the DLLs in your own `KSP_x64_Data/Managed` folder: `mscorlib`, `System`, `System.Core`, `Assembly-CSharp`, `Assembly-CSharp-firstpass`, `UnityEngine`, and the `UnityEngine` Core, IMGUI, InputLegacy, Physics, Animation and TextRendering modules plus `UnityEngine.UI`. Do not upload those DLLs; they belong to the game.

## Status
Early release. The autopilot has been tested in simulation, but in-game testing is still in progress. Bug reports are welcome in [Issues](https://github.com/leafy25565/WTMouseAimFlight/issues). Please include your `KSP.log`.

Made with AI help. MIT license. Not affiliated with Gaijin Entertainment or War Thunder.
