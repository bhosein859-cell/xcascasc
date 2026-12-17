# CONTRIBUTING — WAREHOUSE TYCOON

## Workflow

1. Branch from `main`: `feat/<short-name>` or `fix/<short-name>`.
2. Keep PRs focused — one system per PR when possible.
3. Before pushing: open the project in Unity, enter Play mode, confirm no console errors.
4. PR description: what changed · why · how tested (which mission was exercised).

## Code conventions

- C# style: `PascalCase` types/members, `_camelCase` private fields.
- Namespaces: `WarehouseTycoon.<System>` mirroring the folder structure.
- Simulation logic never references `UnityEngine.UI` — raise `GameEvents` instead.
- All player-facing strings go through `Loc.T(fa, en)` / `UIFactory.Wrap()` (Persian shaping).
- No binary assets without a license entry in `Documentation/ASSET_LICENSES.md`.
- No secrets, keystores or `.ulf` files anywhere in the repo (CI uses GitHub Secrets).

## Architecture guardrails

- `Layout.cs` is the single source of truth for the floor plan — update builder *and* lanes together.
- Lots live only in `InventoryManager`; visuals refresh via `RefreshVisual()` after mutations.
- New input devices belong in `PlatformInputManager` only.
- New missions: objectives/actions in `MissionManager`, keeping the feedback contract
  (term EN + term FA + reason + tip) for every decision.

## Testing checklist (per PR touching gameplay)

- [ ] M01 completes: unload → QC → register
- [ ] M02 completes: 3 moves + quiz + evaluation
- [ ] M03 completes: ROP quiz → PO → recovery
- [ ] M04 completes: FEFO pick → FIFO pick → hand-over
- [ ] M05 completes: QC → box → load → final report
- [ ] Save (F5) + reload restores state without duplicates
- [ ] Touch: tap-select, drag-move, pinch zoom (or editor device simulation)

## Commit messages

`feat(missions): M04 FEFO batch validation` · `fix(ui): toast stacking on 16:9` · `docs(build): CI secrets table`
