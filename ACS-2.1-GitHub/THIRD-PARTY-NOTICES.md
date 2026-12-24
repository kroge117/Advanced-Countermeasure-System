# Third-party notices

## Boscali Summer

Advanced Countermeasure System (ACS) reuses and adapts chaff-specific source from Boscali Summer by GrabowMar:

- Chaff dispenser and radar seduction logic from `src/Features/Cockpit/Runtime/ChaffDispenser.cs`.
- Chaff particle configuration and fibre mesh from `src/Core/Effects/Fx/ChaffVisuals.cs`.
- Chaff-specific countermeasure selection and HUD integration adapted from `src/Features/Cockpit/Patches/CockpitControlsPatches.cs`.

The original MIT license and copyright notice are retained in `LICENSE`. Boscali Summer assets and runtime infrastructure are not included or required; ACS creates its chaff visuals at runtime.

## Runtime and build dependencies

ACS is built against Nuclear Option 0.35 game assemblies and BepInEx 5/Harmony assemblies. These binaries are not included or redistributed. Unity runtime assemblies are supplied by the user's game installation.
