# Changelog

## 1.3.0

- Copy settings between torches or use a selected torch as a preset for new placements.
- Apply color, brightness and lighting mode together or separately. Draw an area, brush individual torches or update one exact model across the city after confirmation.
- Keep existing per-torch save data and the 14 original prefab identities.

## 1.2.0

- Adjust each torch's light from 0% to 200% independently of its flame color and lighting mode.
- At 0% the flame stays visible on a lit torch, but casts no light. Click the percentage to reset to 100%.
- Preserve existing torches at their original brightness and store each new setting in the city save.

## 1.1.0

- Adjust the flame and light color of each torch with built-in Hue and Saturation sliders. No Recolor installation is needed. Choose Default to use the original color or an optional Recolor override.
- Keep the color setting separate from the existing lighting mode. Turning a torch off and on preserves its color.
- Fix lights staying on or keeping their old color after placement when the game retains a preview flag on the light. The mod checks whether the torch itself is still a preview.
- Add ten torches to complete seven pairs of standing and wall-mounted props. Keep the iron basket on its wooden shaft and add two contemporary styles, Stainless Steel and Graphite.
- Update the four original models in place. Keep their prefab names, content IDs, flame anchors and saved lighting modes.
- Use 188-200 triangles per main model and 12-18 per distant model, excluding the separately rendered flames.
- Use the same light intensity of 0.05 for every design and mounting style. This reduces glare when a torch is close to a wall.
- Resolve all 14 prefabs and their native light from the matching asset package. Preserve the assembly identity and serialized mode component.

## 1.0.1

- Select the nearest 1,024 lit torches in the camera area. Off-screen, switched-off and temporary objects no longer use up the flame budget.
- Retry skipped native light color requests on the next scan. Keep the latest color when several changes happen in quick succession.
- Reuse existing flame colors and update individual texture tiles on supported GPUs. Keep the default flame, 15 custom slots and nearest-color fallback.
- Schedule per-torch intensity changes between the game's effect transform and light culling. Preserve native light ownership and flag checks.
- Keep the 1.0.0 asset pack, content IDs, save component and assembly identity. Product, file, UI and log versions identify 1.0.1.
- Add regression tests and remove local build paths from release metadata.

## 1.0.0

- Initial release with four HD torches, custom flames, optional Recolor and three lighting modes.
