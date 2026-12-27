# Changelog

## 1.0.1

- Select the nearest 1,024 lit torches in the camera area. Off-screen, switched-off and temporary objects no longer use up the flame budget.
- Retry skipped native light color requests on the next scan. Keep the latest color when several changes happen in quick succession.
- Reuse existing flame colors and update individual texture tiles on supported GPUs. Keep the default flame, 15 custom slots and nearest-color fallback.
- Schedule per-torch intensity changes between the game's effect transform and light culling. Preserve native light ownership and flag checks.
- Keep the 1.0.0 asset pack, content IDs, save component and assembly identity. Product, file, UI and log versions identify 1.0.1.
- Add regression tests and remove local build paths from release metadata.

## 1.0.0

- Initial release with four HD torches, custom flames, optional Recolor and three lighting modes.
