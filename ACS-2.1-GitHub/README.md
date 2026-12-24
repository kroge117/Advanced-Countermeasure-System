# Advanced Countermeasure System (ACS)

ACS is a standalone BepInEx 5 plugin for Nuclear Option 0.35. It carries forward the working chaff system, countermeasure inventory and HUD integration from StandaloneChaff, and adds a compact missile-only warning panel.

## Compatibility and installation

- Nuclear Option 0.35; other game versions are unverified.
- BepInEx 5 x64.
- Remove an older `StandaloneChaff.dll` before installing ACS to avoid duplicate countermeasure patches.
- Copy `release/AdvancedCountermeasureSystem.dll` to `Nuclear Option/BepInEx/plugins/`.
- Multiplayer, CNO-EVIL and other aircraft mods have not been tested.

## Features

- Chaff remains selectable and dispenses one unit per normal interval, with a visible physical chaff model and particle effects. Its cloud lifetime, radar-guided missile seduction and 1.25-second reassignment disruption remain in place.
- The missile-only RWR tracks multiple independently assigned missile objects, avoids duplicate entries, shows the active count and available seeker types, and clears threats when their assignment ends or their object becomes inactive.
- Flare and chaff inventory management are integrated: each has a 120-round maximum. Ammo tracking, rearming and HUD/TAC BOARD updates use those capacities.
- Chaff selection retains its internal selection, displays `CHAFF`, uses the RADAR ECM icon and shows the live chaff count.
- The ACS RWR panel displays only live missile objects assigned to the player's aircraft. It shows the active threat count and seeker type when available; ordinary radar pings and tracking are not included.

## RWR detection and native API limits

The earliest reliable signal used by ACS is `Aircraft.LockedByMissile`. Nuclear Option calls this when a missile's target assignment has changed to the aircraft. ACS then verifies that the object is a live `Missile` and its current `targetID` matches the local aircraft's `persistentID`. A radar return or an aircraft radar's tracking state cannot pass this check, so those events do not create warnings.

The game API exposed here does not provide a reliable earlier launch event. The panel therefore reports an assigned missile threat, not launch detection. It records each missile by its Unity instance ID, avoiding duplicate rows when the native `MissileWarning` event later reports that same object. The panel refreshes as target assignments arrive and removes a missile when its object is destroyed/disabled or its target ID no longer identifies the player. Missile seeker labels use the native seeker type when available; unknown values are shown as the available type string or `MISSILE`.

Native `MissileWarning` remains enabled. ACS does not replace native audio, map indicators or warning behavior. The optional `PlayAssignmentWarningSound` setting attempts to replay an `AudioClip` exposed under the native warning component at the configured volume. If the installed game build exposes no suitable clip under that component, ACS logs that it could not play the optional early cue; the panel still works. Disable this setting to avoid an additional cue alongside native RWR audio.

Settings are in `BepInEx/config/advancedcountermeasuresystem.nuclearoption.cfg`:

- `[RWR] ShowMissileWarningPanel` toggles the panel.
- `[RWR] PlayAssignmentWarningSound` toggles the optional early cue.
- `[RWR] AssignmentWarningVolume` sets its volume from 0 to 1.

## Project layout

```text
src/AdvancedCountermeasureSystem/
  Modules/Chaff/       Chaff dispensing, visuals, seduction and disruption
  Modules/Flares/      Flare inventory capacity
  Modules/Hud/         Countermeasure selection and HUD presentation
  Modules/Rwr/         Missile assignment tracking and warning panel
  Shared/              Native reflection and seeker classification helpers
```

## Build

Open `AdvancedCountermeasureSystem.sln` in Visual Studio, or run:

```powershell
dotnet build .\AdvancedCountermeasureSystem.sln -c Release -p:GameDir="C:\Path\To\Nuclear Option"
```

`GameDir` must contain `NuclearOption_Data/Managed` and `BepInEx/core`. Local runtime assemblies are referenced but are not included in the project.

## Redistributable contents

The repository includes ACS source, the ACS release DLL, and its license/attribution notices. It does not bundle Nuclear Option, Unity, BepInEx, Harmony, or other local game/runtime assemblies. Those dependencies must come from the user's game and BepInEx installation. The chaff model and effects are created at runtime, so no separate Boscali Summer asset bundle is required.

## Testing and attribution

ACS 2.1 is compile-verified against Nuclear Option 0.35 assemblies. Its new RWR layout, assignment timing and optional sound lookup need in-game verification. Multiplayer and aircraft-mod compatibility are unverified; no compatibility claim is made.

Chaff code and visuals derived from Boscali Summer by GrabowMar are provided under the MIT License. See [`LICENSE`](LICENSE) and [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
