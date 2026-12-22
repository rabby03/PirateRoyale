# Pirate Royale — Unity port conventions

Source of truth: `Reference/pirate_royale_3d.html` (HTML canvas game). If a task
prompt and the HTML disagree, follow the HTML except the listed Fixes and
"Finish the incomplete features", which are behind flags in `BalanceConfig`.

## Engine / target
- Unity 6 LTS (6000.0.83f1), URP, C#, portrait 1080x1920 reference, mouse-playable in editor.
- uGUI + TextMeshPro, New Input System (touch + mouse via `UnityEngine.InputSystem` Pointer/Keyboard).
- No paid/third-party assets. Primitives + procedural meshes only. One prefab per unit.
- Do not rely on emoji rendering in TMP; use short text labels.

## Coordinates
- HTML world 900 (x) by 1400 (z); player at HTML +z. Unity: player near camera at -Z.
- `unity.x = html.x / 100`, `unity.z = -html.z / 100`. Sim works in HTML units; View converts (x/100, -z/100).
- All sim ranges/speeds/radii are HTML units; scale 0.01 only in View.

## Architecture
- `Assets/PirateRoyale/Data` — ScriptableObjects: `CardDefinition`, `DeckPreset`, `AiTier`, `BalanceConfig`. No balance numbers hardcoded in logic; sim reads a plain `BalanceData` built from `BalanceConfig` (tests use `BalanceData.Default`).
- `Assets/PirateRoyale/Core` — plain C# simulation, no MonoBehaviour, fixed tick 1/60, seeded RNG (`SeedRandom`), emits `SimEvent`s (spawn/hit/death/capture/match-end...). Never reference UnityEngine objects from sim logic paths except plain data.
- `Assets/PirateRoyale/Services` — JSON save (`persistentDataPath`), profile/meta rules, generated-tone audio.
- `Assets/PirateRoyale/View` — renders sim state: pooled unit views, projectiles, effects, camera rig, input, arena.
- `Assets/PirateRoyale/UI` — hub + battle HUD (built in code with uGUI/TMP helpers in `UIFactory`).
- `Assets/PirateRoyale/Editor` — `PirateRoyale/Build All` menu: creates data assets, prefabs, materials, scene, build settings. Idempotent. Never hand-write scene/prefab YAML.

## Rules
- Build complete game; no stubs/TODOs/dead buttons.
- After each phase: batchmode compile + EditMode tests, fix failures, update `PROGRESS.md`, git commit if repo available.
- Verify with Unity batchmode; never claim unrun things work.
- Fixes & unfinished features behind flags in `BalanceConfig`/`BalanceData` (see `PROGRESS.md`).
- Perf: pool views/projectiles/effects, rebuild hand UI only on change, avoid per-frame allocations in View sync.
