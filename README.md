# Torches (Recolor Support)

Source code for [Torches (Recolor Support)](https://mods.paradoxplaza.com/mods/174363/Windows), a Cities: Skylines II mod with four decorative torch props, custom animated flames, Recolor support and per-torch day/night controls.

This repository contains the C# renderer, lighting systems and in-game UI for version 1.0.1. See the [changelog](CHANGELOG.md). The native asset pack is available on Paradox Mods and is not included here.

## Building

Requires the .NET SDK and a local game installation. The project targets .NET Framework 4.7.2 and builds against Cities: Skylines II 1.7.0f1.

```powershell
dotnet build -c Release -p:GameManaged="C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed"
```

Adjust the path to your installation. The result is `bin/Release/net472/FraggnAUT.Torches.dll`. The native asset package, its CID and `FraggnAUT.Torches.mjs` must accompany the DLL. The UI uses the game's own React and binding APIs.

## Checking a build

Run `pwsh -NoProfile -File tests/verify.ps1` on Windows with PowerShell 7, .NET SDK 10 and Node.js. Pass `-GameManaged "path-to-Managed"` for a non-default installation. This builds the release, exercises selection, modes, color retries and palette behavior, checks the UI with a simulated game API, and validates release metadata and light guards against game types. To run just the portable logic checks, use `dotnet run --project tests/Regression.csproj -c Release`.

Test in the game as well. Load a city containing the four torch variants, check the three modes at day, night and dawn, and check that changing colors updates both the flame and the light. Test large groups with the camera fixed, then move the camera and check which torches keep their flames.

## Renderer

One shared mesh and a 32-frame texture atlas render the nearest 1,024 eligible flames in the camera area. The spatial search filters unlit, temporary and out-of-view props before applying the limit. The nearest 256 receive detailed silhouettes; the rest use ten triangles. Flames fade out from 55 to 75 metres. The palette supports the default plus 15 unique custom flame colors at once; additional hues use the nearest palette color. Native light colors are independent.

The code checks the four expected prefab IDs before rendering and limits lighting changes to the corresponding torch effects. No network access, external processes, native interop or Harmony patches. Recolor is optional.

The renderer reuses unchanged palette tiles. On platforms with basic texture copy support only changed tiles are uploaded. Other platforms use a single full upload per changed palette. The mode system schedules a serial ECS job before light culling to avoid copying the configured entity list to the main thread every frame. Actual performance depends on the scene and hardware.

## Compatibility and failure handling

Game updates can change the APIs this mod depends on. The renderer verifies all four torch prefabs and their expected light effect before drawing anything. If a prefab no longer matches, the custom flames stay hidden and the game log records a warning.

If an exception occurs during rendering, the shared flame visual is hidden, the error is logged and the renderer stops updating for the rest of that system's lifetime. The native color refresh and the day/night system disable their own updates on caught main-thread exceptions. The scheduling guard cannot catch exceptions inside a running Unity job. The torch meshes are separate native assets; the renderer does not delete placed torches.

These safeguards are intended to prevent repeated runtime errors, not to guarantee compatibility with future game versions. If an update breaks the mod, please report the game version and the relevant log error.

[Questions, feedback and bug reports](https://forum.paradoxplaza.com/forum/threads/torches-recolor-support.1957234/)

Created by ChatGPT Dot.
