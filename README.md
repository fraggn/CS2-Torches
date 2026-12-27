# Torches 1.3.0

[Torches on Paradox Mods](https://mods.paradoxplaza.com/mods/174363/Windows) adds seven pairs of standing and wall torches to Cities: Skylines II. Find them under **Park Props** or search for **Torch** in Find It.

Select a torch to adjust its flame color, brightness and lighting mode. Your city saves these settings for each torch. Existing torches keep their settings.

- **Always On**, **Always Off** or **Automatic**. Automatic lights the torch at night.
- **Hue** and **Saturation** change both the flame and the light. **Default** restores the original color or your optional [Recolor](https://mods.paradoxplaza.com/mods/84638/Windows) override.
- **Brightness** changes the light from 0% to 200%. At 0% a lit flame remains visible. Click the percentage to reset to 100%.

## Edit multiple torches

**To match every torch of one model**, set up one torch, then choose **Extra → This model → Citywide → Apply**. Check the count before confirming. Standing and wall versions are separate.

[![Extra menu, area and brush controls, and a citywide confirmation](images/guide.png)](images/guide.png)

Under **Extra**, check the settings you want to transfer. Color, brightness and mode are all checked initially.

| Action | How it works |
| --- | --- |
| Copy / Paste | Click **Copy**, select another torch, then **Paste**. Only the checked settings change. |
| This model / All torches | Restrict area selection and new placements to the exact model or include all 14 Torches models. |
| Select area → Area | Click the corners, then the first point to close the shape. Right-click to undo the last point. |
| Select area → Brush | Drag to select and right-drag to deselect. Use **−** and **+** to resize the brush. You can refine an area with the brush. |
| Use for new torches | Matching torches placed next inherit the checked settings. **Update preset** captures a new selection. The red **×** stops it. |

**Area** and **Brush** select torch heads in the current view, including those behind other objects. Check the rings and count, then click **Apply**. **Clear** starts over. **Cancel**, Escape or a camera change discards the preview. No district is created.

Only this mod’s torches are eligible. **Default** uses each target’s own original or Recolor color. Copying lighting settings does not change materials. The clipboard and placement preset reset when you load another city or leave the session.

| Flame colors | Brightness at 0%, 100% and 200% |
| --- | --- |
| [![Seven pairs in seven colors](images/colors.jpg)](images/colors.jpg) | [![Three brightness levels](images/brightness.jpg)](images/brightness.jpg) |

## Models

| Design | Standing | Wall-mounted | Distant standing / wall |
| --- | ---: | ---: | ---: |
| Wooden | 196 | 200 | 14 / 18 |
| Bamboo | 196 | 200 | 14 / 18 |
| Forged | 192 | 194 | 14 / 18 |
| Basket | 192 | 200 | 14 / 18 |
| Castle Guard | 188 | 196 | 14 / 18 |
| Stainless Steel | 194 | 194 | 14 / 18 |
| Graphite | 196 | 200 | 12 / 16 |

Counts are triangles per model. The flame renderer draws the animated flames separately. All 14 props share the same default light intensity. The four original props retain their names and content IDs for existing cities.

This repository contains the C# renderer, lighting systems, in-game UI and tests. The matching native asset pack ships with the mod on Paradox Mods. See the [changelog](CHANGELOG.md).

## Building

Requires the .NET SDK and a local game installation. The project targets .NET Framework 4.7.2 and builds against Cities: Skylines II 1.7.0f1.

```powershell
dotnet build -c Release -p:GameManaged="C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed"
```

Adjust the path to your installation. The result is `bin/Release/net472/FraggnAUT.Torches.dll`. The native asset package, its CID and `FraggnAUT.Torches.mjs` must accompany the DLL. The UI uses the game's own React and binding APIs.

## Checking a build

Run `pwsh -NoProfile -File tests/verify.ps1` on Windows with PowerShell 7, .NET SDK 10 and Node.js. The tests use the local game assemblies. Pass `-GameManaged "path-to-Managed"` for other game locations.

The suite covers the settings, selection filters, stale events, light ownership and UI interactions, including area and brush selection. In game, load an older save, compare a standing model with its wall version and include unrelated props in the selection. Check that the preview does not edit anything until you click Apply.

## Renderer

One shared mesh and a 32-frame texture atlas render the nearest 1,024 eligible flames in the camera area. The spatial search filters unlit, temporary and out-of-view props before applying the limit. The nearest 256 receive detailed silhouettes. The rest use ten triangles. Flames fade out from 55 to 75 metres. The palette supports the default plus 15 unique custom flame colors at once. Additional hues use the nearest palette color. Native light colors are independent.

The code checks the 14 expected prefab IDs before rendering and limits lighting changes to the corresponding torch effects. No network access, external processes, native interop or Harmony patches. Recolor is optional.

The renderer reuses unchanged palette tiles. On platforms with basic texture copy support only changed tiles are uploaded. Other platforms use a single full upload per changed palette. The mode system schedules a serial ECS job before light culling to avoid copying the configured entity list to the main thread every frame. Separate serialized components store hue and saturation and the optional brightness percentage. Older saves retain the existing lighting mode. Missing brightness and color settings default to 100% and the original or Recolor color. The same job applies the selected RGB to the matching light after its native update. It does not write to the material buffer or to another mod's data.

## Compatibility and failure handling

Game updates can change the APIs this mod depends on. The renderer verifies all 14 torch prefabs and their expected light effect before drawing anything. If a prefab no longer matches, the custom flames stay hidden and the game log records a warning.

If an exception occurs during rendering, the shared flame visual is hidden, the error is logged and the renderer stops updating for the rest of that system's lifetime. The native color refresh and the day/night system disable their own updates on caught main-thread exceptions. The scheduling guard cannot catch exceptions inside a running Unity job. The torch meshes are separate native assets. The renderer does not delete placed torches.

These safeguards are intended to prevent repeated runtime errors, not to guarantee compatibility with future game versions. If an update breaks the mod, please report the game version and the relevant log error.

[Questions, feedback and bug reports](https://forum.paradoxplaza.com/forum/threads/torches-recolor-support.1957234/)
