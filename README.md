# Mayday Airways Host Panel

A host-only F6 menu for Mayday Airways on Windows x64. Pick failures on the aircraft blueprint, repair live faults, give yourself items, and revive crew members.

**[Download the Windows release](https://github.com/0Armin/Mayday-Airways-Host-Panel/releases/latest)**

Built against the Mono version of Mayday Airways, build 27195830. Other versions are unverified.

> **Disclaimer**
>
> **Fair play only. Never use this mod in public lobbies, public matches or matchmaking.** In private sessions, agree on the rules with everyone before enabling any features. Never use the mod to gain an unfair advantage, harass other players, disrupt their games or submit assisted scores to leaderboards.
>
> Host Panel is an unofficial fan project, independent of the Mayday Airways developers and publisher. Use it at your own risk and follow the game and platform rules. No warranty or guarantee of account safety is provided.
>
> Back up the shared save first. **Changes to funds, repairs and cabin cleanup can persist after uninstalling.** The game keeps running while the panel is open.

## Install

1. Close the game and download the asset ending in **win-x64.zip** from Releases.
2. Extract it into the folder containing MaydayAirways.exe. The folder should now contain winhttp.dll, doorstop_config.ini and HostPanel/MaydayPanel.dll. If you already have a loader, back it up first. This configuration starts Host Panel directly and does not chain BepInEx.
3. Launch the game, host a session, close other menus and press **F6**.

Only the host installs the panel. No additional runtime is needed for the basic menu.

### Optional invincibility

The basic install includes auto-revive, which can still drop inventory. Full invincibility uses a locally generated copy of your own game assembly. It only supports the exact build above.

With the game closed, use PowerShell 7 and the .NET 6 SDK. From the game folder, run the following command.

~~~powershell
pwsh -File .\HostPanel\shield.ps1
~~~

The script verifies the original assembly and writes a separate copy to HostPanel/shield. It leaves the original intact. Restart and check that Crew shows **Invincible**. Remove the shield folder to return to auto-revive.

## Screenshots

[![Aircraft tab showing 11 live issues with numbered repair locations on the plane](screenshots/aircraft.webp)](screenshots/aircraft.webp)

| Events | Items |
| --- | --- |
| [![Filter failures by aircraft system and trigger events](screenshots/events.webp)](screenshots/events.webp) | [![Browse the item catalog by icon or search by name](screenshots/items.webp)](screenshots/items.webp) |
| **Controls** | **Crew** |
| [![Refuel, restore power, extinguish fires and clean the cabin](screenshots/controls.webp)](screenshots/controls.webp) | [![Manage shared funds, host powers and crew revival](screenshots/crew.webp)](screenshots/crew.webp) |

## Controls

| Tab | What you can do |
| --- | --- |
| Aircraft | Select numbered faults to locate them. Fix individual issues or confirm Fix all available twice. Locate-only issues require manual intervention. |
| Events | Click a system or the aircraft, search by name, or pick a random failure. The game director can refuse unavailable events or trigger a related match. |
| Items | Search the icon grid by name, ID, or category. Click once to give yourself one item. Check the floor if your inventory is full. |
| Controls | Refuel, cool engines, restore electrical systems, put out fires, restock the galley and clean up. Clean cabin also removes loose trash and empties bins. |
| Crew | Add a positive amount to the shared balance, enable protection or flight, return to spawn, and revive dead crew without a defibrillator. |

Use the footer to adjust size and opacity. In flight, use WASD, Space to climb, left Ctrl to descend and Shift to boost. **F7** restores gravity immediately. **F10** returns you to the revive point. Cape powers keeps your player model and adds **L** for eye beams that can damage the aircraft.

## Troubleshooting and removal

Press F6 at the title screen to check for a host-only notice. If nothing happens, check the file layout and search Player.log for HostPanel under %USERPROFILE%\AppData\LocalLow\Lyngo Games\Mayday Airways.

To uninstall, close the game, remove only the files added by the release and the optional shield folder, then restore any previous loader files. Uninstalling does not undo save changes.

## Build from source

Use PowerShell 7 and the .NET SDK (tested with 6.0.428). Run this in the repository with your own installation path.

~~~powershell
.\build.ps1 -GameDir "D:\Games\Mayday Airways"
~~~

The output goes to out/. Use the x64 winhttp.dll from [UnityDoorstop 4.6.0](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.6.0) beside doorstop_config.ini. Game files and the generated protection assembly are excluded from this repository.

This is an unofficial mod. The Windows release includes unmodified UnityDoorstop 4.6.0 under LGPL-2.1. Its license is included in the ZIP and its [matching source](https://github.com/NeighTools/UnityDoorstop/tree/1c3ece1f1e6c20f4aa74d5402baabf8a0098d282) is available separately.
