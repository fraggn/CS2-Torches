# Torches (Recolor Support)

Source code for [Torches (Recolor Support)](https://mods.paradoxplaza.com/mods/174363/Windows), a Cities: Skylines II mod with four decorative torch props, custom animated flames, Recolor support and per-torch day/night controls.

This repository contains the C# renderer, lighting systems and in-game UI for version 1.0.0 (R8). The native asset pack is available on Paradox Mods and is not included here.

## Building

Requires the .NET SDK and a local game installation. Tested with Cities: Skylines II 1.7.0f1; the project targets .NET Framework 4.7.2.

```powershell
dotnet build -c Release -p:GameManaged="C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed"
```

Adjust the path to your installation. The result is `bin/Release/net472/FraggnAUT.Torches.dll`. The native asset package, its CID and `FraggnAUT.Torches.mjs` must accompany the DLL. The UI uses the game's own React and binding APIs.

## Renderer

One shared mesh and a 32-frame texture atlas render up to 1,024 nearby flames. The nearest 256 receive detailed silhouettes; the rest use ten triangles. Flames fade out from 55 to 75 metres. The palette supports the default plus 15 unique custom flame colors at once; additional hues use the nearest palette color. Native light colors are independent.

The code checks the four expected prefab IDs before rendering and limits lighting changes to the corresponding torch effects. No network access, external processes, native interop or Harmony patches. Recolor is optional.

In a fixed test scene with 1,000 visible torches, the custom renderer had no measurable FPS impact on the test laptop. Results depend on the scene and hardware.

## Compatibility and failure handling

Game updates can change the APIs this mod depends on. The renderer verifies all four torch prefabs and their expected light effect before drawing anything. If a prefab no longer matches, the custom flames stay hidden and the game log records a warning.

If an exception occurs during rendering, the shared flame visual is hidden, the error is logged and the renderer stops updating for the rest of that system's lifetime. The native light color refresh and day/night light systems also disable their own updates on caught exceptions. The torch meshes are separate native assets; the renderer does not delete placed torches.

These safeguards are intended to prevent repeated runtime errors, not to guarantee compatibility with future game versions. If an update breaks the mod, please report the game version and the relevant log error.

[Questions, feedback and bug reports](https://forum.paradoxplaza.com/forum/threads/torches-recolor-support.1957234/)

Created by ChatGPT Dot.