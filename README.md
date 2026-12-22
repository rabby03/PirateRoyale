# Pirate Royale — Unity port

Unity 6 LTS (6000.0.83f1) port of `Reference/pirate_royale_3d.html`, URP, portrait
mobile (1080x1920 reference), mouse + touch via the New Input System.

## Run it (fresh project)

1. Open this folder in Unity Hub with Unity 6000.0.83f1 (any 6000.0.x should work).
2. Wait for package resolution (URP, TextMeshPro/ugui, Input System, Test Framework).
3. Run the menu **PirateRoyale > Build All**. This (idempotently) creates:
   - ScriptableObjects in `Assets/PirateRoyale/Data` (27 `CardDefinition`s, 4 `DeckPreset`s, 3 `AiTier`s, `BalanceConfig`, `UnitPrefabLibrary`),
   - materials, one prefab per unit (23 cards + king/flank ships) and FX prefabs under `Assets/PirateRoyale/Prefabs`,
   - the scene `Assets/PirateRoyale/Scenes/Main.unity` (camera rig, arena, canvas, GameManager),
   - portrait + Android player settings (bundle id `com.pirateroyale.game`, IL2CPP/ARM64, API 24+).
   Assets/scenes are never hand-edited YAML — re-run **Build All** after changing code/tables.
4. Press Play: Hub (Battle/Deck/Shop/Events/Clan) -> Sail to Battle -> deploy cards -> results -> Rematch/Harbor.

Controls: tap a hand card then tap the arena, or drag the card onto the arena
(green/red placement ring). Keys 1-4 select, Esc cancels. Top-right HUD buttons:
camera tilt/top, 1x/2x, pause, mute, exit (retreat, no penalty).

## Verify (batchmode)

```
<Unity> -batchmode -projectPath . -runTests -testPlatform EditMode  -testResults results-edit.xml
<Unity> -batchmode -projectPath . -runTests -testPlatform PlayMode  -testResults results-play.xml
```

EditMode: simulation rules (elixir, zones, card cycle, damage/splash/status,
beacon, win conditions, spells), meta/profile rules, all-27-cards deployable,
and 200 seeded AI-vs-AI matches (100 per mode). PlayMode: scene loads, hub
builds, battle starts, deploy works, king-sink -> end modal -> Harbor -> hub.

## Build the Android APK

1. Run **PirateRoyale > Build All** once (sets portrait, bundle id, IL2CPP/ARM64).
2. Install the Android Build Support module for your editor (Hub > Installs >
   Modify) including SDK/NDK/tools.
3. File > Build Settings > Android > Switch Platform, make sure
   `Assets/PirateRoyale/Scenes/Main.unity` is checked, then **Build** (APK) or
   **Build And Run** with a device connected.
4. For a signed release build, set your keystore under Player Settings > Publishing Settings.

Batchmode equivalent:
`<Unity> -batchmode -projectPath . -platform Android -buildPlayer PirateRoyale.apk`

## Layout

- `Assets/PirateRoyale/Core` — plain C# sim (fixed 1/60 tick, seeded RNG, events). HTML units; View converts `x/100, -z/100`.
- `Assets/PirateRoyale/Data` — ScriptableObjects. All balance numbers live in `BalanceConfig` (+ `BalanceData.Default` mirror). Fix/feature flags are in `BalanceConfig`.
- `Assets/PirateRoyale/Services` — JSON profile save (`persistentDataPath`), generated-tone audio.
- `Assets/PirateRoyale/View` — pooled unit/projectile/effect views, camera rig, input, arena dressing.
- `Assets/PirateRoyale/UI` — hub + battle HUD (uGUI/TextMeshPro, built in code).
- `Assets/PirateRoyale/Editor` — `Build All` builder (menu `PirateRoyale/Build All`).

See `AGENTS.md` for conventions and `PROGRESS.md` for phase status and flag list.

## Replacing the ship models (the 3 ships per side)

The middle (king) and flank ships can use your own FBX models — no code changes needed:

1. Export from Blender and drop the files into `Assets/Models/Resources/` with these exact names:
   - `PlayerPirateShip.fbx` / `EnemyPirateShip.fbx` — king (middle) ships
   - `PlayerFlankShip.fbx` / `EnemyFlankShip.fbx` — flank ships (optional; primitives until provided)
2. Press Play — the runtime loads them from Resources automatically (fitted by bounds).
   Running **PirateRoyale > Build All** bakes them into the ship prefabs instead.
3. Manual prefab swap: open `Assets/PirateRoyale/Prefabs/Units/king_ship_P` (or `_E`, `flank_ship_P/_E`),
   delete the `ShipModel` child under `Model`, and drag your model in under `Model`.
   Keep node names containing `Muzzle` / `Bow Chaser` / `Sail` on the gun/sails so muzzle
   tracers and sail tinting keep working. Health bar, ring, shadow and label live outside `Model`
   and are unaffected.
