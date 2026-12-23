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

## Editing the side mountains and trees

The mountains/trees/bushes/rocks lining both sides of the arena live in the
scene under **`Arena/SideDecor`** (`MountainL0…`, `TreeL0…`, `Bush…`, `Rock…` —
one root object per item, trunk/canopy or peak/snow-cap as children). Select
any of them in the Hierarchy/Scene view and move, rotate, scale or delete it,
or drag your own FBX/prefab under it to replace the primitive shapes.
Materials are `rock`/`rock_dark`/`snow`/`leaf`/`leaf_dark`/`trunk` in
`Assets/PirateRoyale/Materials`.

They were originally generated at runtime by `ArenaView.DecorateSides()`; menu
**PirateRoyale > Build Editable Side Decor** baked the same seeded layout into
the scene and set `ArenaView.generateSideDecor = false`. Re-running that menu
regenerates the group and replaces your edits to it — turn `generateSideDecor`
back on (and delete `SideDecor`) to return to the procedural version. The
centre-island palms/rocks (`PalmLeft/Right`, `IslandRock*`) were always plain
scene objects and edit the same way.

## Replacing the ship models (visual, in the scene)

The generated scene (`Assets/PirateRoyale/Scenes/Main.unity`) contains a **`ShipTemplates`**
group with all six ships at their real spawn positions: `PlayerKing`, `PlayerFlankL/R`,
`EnemyKing`, `EnemyFlankL/R`. They are inactive (greyed) so they don't render during Play —
battle views clone their contents at spawn.

### Sideboats beside the king (gunboats)

By default (`BalanceConfig.useSideboatsAsFlanks = on`) each king ship in the
middle gets two small gunboats lashed beside its hull (port + starboard,
`sideboatOffsetX`/`sideboatForwardOffset` in HTML units) instead of two more
full-size flank ships in the lanes. Their stats are the `*Sideboat*` fields in
`BalanceConfig`; turn the toggle off to restore the legacy full flank ships at
`flankX`/`flankZ`.

Gunboat models are attached on the **BattleController** in the scene, exactly
like the king templates: select the BattleController and drag
`Assets/Models/BlueGunboat.prefab` into **Player Sideboat Template** and
`Assets/Models/RedGunboat.prefab` into **Enemy Sideboat Template** (the FBX
prefabs work directly; a muzzle node named e.g. `blue_muzzle` is picked up for
cannon fire). Menu **PirateRoyale > Build Sideboat Option** builds the fallback
primitive `sideboat` prefab, registers it in the prefab library, enables the
toggle, and auto-assigns those two gunboat prefabs if present. Leave a slot
empty to fall back to the built-in `sideboat` prefab. Gunboat size is handled on
the BattleController: **`Sideboat Auto Fit To King`** (on by default) measures
the king and gunboat hull lengths from their renderers and scales each gunboat
so its hull is **`Sideboat Length Ratio To King`** (default 0.55) of the king's
length — whatever size the FBX was authored at. Adjust that slider for
bigger/smaller gunboats, or turn auto-fit off and use **`Sideboat Scale`** as a
plain multiplier on the template's own scale (scaling the prefab root in Prefab
Mode also works; auto-fit measures the result). Changes apply from the next
battle. Only the centre ship uses
the king template — sideboats use the gunboat slots, flank/deployed ships use
their own prefabs.

To use your own model for a ship:
1. In the Hierarchy select the template (e.g. `ShipTemplates/PlayerKing`).
2. Drag your FBX/model under it as a child (delete the built-in parts you don't want),
   then position/rotate/scale it visually in the Scene view.
3. Press Play — that ship spawns with your model. Health bar, ring, shadow and
   gun effects (muzzle search by node names containing `Muzzle`/`Bow Chaser`/`Cannon`/`Gun`)
   are provided by the runtime view and keep working.

Re-running **PirateRoyale > Build All** regenerates the templates from the built-in
ship prefabs, so re-apply custom models afterwards.
