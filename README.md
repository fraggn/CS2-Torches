# Torches (Recolor Support)

[Torches](https://mods.paradoxplaza.com/mods/174363/Windows) adds 14 decorative props to Cities: Skylines II. Each design comes in a standing and a wall-mounted version. Search for **Torch** in Find It or open **Park Props**.

Select a placed torch to open **Torch lighting**.

- Pick **Always On**, **Always Off** or **Automatic**. Automatic follows the game's day/night cycle.
- Under **Flame and light**, drag **Hue** to choose a color. **Saturation** ranges from white to the full color. Each selection applies to one torch, including the light it casts. Switching it off keeps the selected color.
- **Default** follows the original warm color or the color provided by the optional [Recolor mod](https://mods.paradoxplaza.com/mods/84638/Windows). The built-in colors work without Recolor. They leave the torch materials alone.

## Models in 1.1.0

| Design | Standing | Wall-mounted | Distant standing / wall |
| --- | ---: | ---: | ---: |
| Wooden | 196 | 200 | 14 / 18 |
| Bamboo | 196 | 200 | 14 / 18 |
| Forged | 192 | 194 | 14 / 18 |
| Basket | 192 | 200 | 14 / 18 |
| Castle Guard | 188 | 196 | 14 / 18 |
| Stainless Steel | 194 | 194 | 14 / 18 |
| Graphite | 196 | 200 | 12 / 16 |

Counts are triangles per model. The flame renderer draws the animated flames separately. All 14 props share the same light intensity. The four original props retain their names and content IDs for existing cities.

This repository contains the C# renderer, lighting systems, in-game UI and tests. The matching native asset pack ships with the mod on Paradox Mods. See the [changelog](CHANGELOG.md).

## Building

Requires the .NET SDK and a local game installation. The project targets .NET Framework 4.7.2 and builds against Cities: Skylines II 1.7.0f1.

```powershell
dotnet build -c Release -p:GameManaged="C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed"
```

Adjust the path to your installation. The result is `bin/Release/net472/FraggnAUT.Torches.dll`. The native asset package, its CID and `FraggnAUT.Torches.mjs` must accompany the DLL. The UI uses the game's own React and binding APIs.

## Checking a build

Run `pwsh -NoProfile -File tests/verify.ps1` on Windows with PowerShell 7, .NET SDK 10 and Node.js. Pass `-GameManaged "path-to-Managed"` for a non-default installation. This builds the release, exercises selection, modes, color retries and palette behavior, checks the lighting modes, color sliders and reset button with a simulated game UI, and validates release metadata and light guards against game types. To run just the portable logic checks, use `dotnet run --project tests/Regression.csproj -c Release`.

Test in the game as well. Load a city containing all 14 torch variants, check the three modes at day, night and dawn, and check that changing colors updates both the flame and the light. Test large groups with the camera fixed, then move the camera and check which torches keep their flames.

## Renderer

One shared mesh and a 32-frame texture atlas render the nearest 1,024 eligible flames in the camera area. The spatial search filters unlit, temporary and out-of-view props before applying the limit. The nearest 256 receive detailed silhouettes. The rest use ten triangles. Flames fade out from 55 to 75 metres. The palette supports the default plus 15 unique custom flame colors at once. Additional hues use the nearest palette color. Native light colors are independent.

The code checks the 14 expected prefab IDs before rendering and limits lighting changes to the corresponding torch effects. No network access, external processes, native interop or Harmony patches. Recolor is optional.

The renderer reuses unchanged palette tiles. On platforms with basic texture copy support only changed tiles are uploaded. Other platforms use a single full upload per changed palette. The mode system schedules a serial ECS job before light culling to avoid copying the configured entity list to the main thread every frame. A separate serialized component stores hue and saturation. Existing cities without it use Default and retain the original mode data. The same job applies the selected RGB to the matching light after its native update. It does not write to the material buffer or to another mod's data.

## Compatibility and failure handling

Game updates can change the APIs this mod depends on. The renderer verifies all 14 torch prefabs and their expected light effect before drawing anything. If a prefab no longer matches, the custom flames stay hidden and the game log records a warning.

If an exception occurs during rendering, the shared flame visual is hidden, the error is logged and the renderer stops updating for the rest of that system's lifetime. The native color refresh and the day/night system disable their own updates on caught main-thread exceptions. The scheduling guard cannot catch exceptions inside a running Unity job. The torch meshes are separate native assets. The renderer does not delete placed torches.

These safeguards are intended to prevent repeated runtime errors, not to guarantee compatibility with future game versions. If an update breaks the mod, please report the game version and the relevant log error.

[Questions, feedback and bug reports](https://forum.paradoxplaza.com/forum/threads/torches-recolor-support.1957234/)
