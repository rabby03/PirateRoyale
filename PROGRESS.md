# Pirate Royale port — progress

Unity: `~/Unity/Hub/Editor/6000.0.83f1/Editor/Unity` (6000.0.83f1)
HTML source copied to `Reference/pirate_royale_3d.html` and read in full (1506 lines): 27 playable cards + 60 codex names = 87.

## Phases
- [x] Phase 1: project setup, folders, asmdefs, data layer, AGENTS.md
- [x] Phase 2: simulation core + EditMode tests (30 tests pass)
- [x] Phase 3: arena scene, camera, unit views, input, placement (PlayMode smoke passes: hub->battle->deploy)
- [x] Phase 4: AI, spells, effects, audio (generated tones, pooled FX/projectiles/waves, shake)
- [x] Phase 5: battle HUD + end-of-match flow (PlayMode: king sink -> modal -> Harbor -> hub)
- [x] Phase 6: hub, deck builder, shop, quests, saving (JSON persistentDataPath)
- [x] Phase 7: pooling, hand-UI rebuild-on-change, portrait/Android settings in Build All, README
  - Android APK build attempted in batchmode but stopped at user request (too slow); settings are in place, APK itself NOT verified.

## Verified (batchmode runs)
- Build All (PirateRoyale/BuildAllNow) exit 0, run repeatedly (idempotent): 25 unit prefabs, scene, SO assets, TMP font (LiberationSans SDF via extracted Essentials package).
- EditMode tests: 30/30 pass. PlayMode smoke test: 1/1 pass.
- AI-vs-AI: 100 seeded matches per mode (Standard + Beacon Siege) finish with outcome, no exceptions (dt=0.2 steps in test for speed).

## Decisions
- Sim in HTML units; View converts x/100, -html.z/100. MatchSim.Step(dt) core + Tick() fixed 1/60.
- `CardData`/`BalanceData`/`AiTierData` plain tables in Core are the single source; Editor Build All writes SO assets from them; runtime BattleController converts BalanceConfig -> BalanceData.
- Input via UnityEngine.InputSystem Pointer/Keyboard directly (activeInputHandler=2/Both set by builder).
- Hub/HUD hierarchy built in code (UIFactory) from empty roots in the generated scene.
- Unit labels are short text (2-3 chars) on 3D TMP, no emoji.
- Retreat saves profile (quest deploy progress kept); no rewards/penalties on retreat.
- Water uses a lightweight procedural URP surface shader for layered motion, Fresnel tint, sun glints, and foam; the existing water-band gameplay effects remain unchanged.
- Water surface upgraded: runtime tiled grid enables continuous vertex displacement, with layered wave normals, angle-based sky/horizon reflection tint, foam streaks, and mobile-safe sun glints.
- Water system modularized into `WaterConfig`, `WaterSurfaceController`, `WaterFloat`, `WaterHullExclusion`, and `UnderwaterCaustics`; exposes wind, wave, foam, optical absorption/refraction, reflection, caustics, and underwater controls.
- Screenshot polish pass: expanded the open-water backdrop, removed broad horizontal stripe dressing, corrected live foam/wind parameter bindings, and added automatic wakes for ship/king unit views.
- Removed the remaining water-band/caustic spot sources from the default surface presentation; caustics remain available as an explicit underwater effect toggle.
- Sideboats beside the king: `BalanceConfig.useSideboatsAsFlanks` (default on, `BalanceData.UseSideboatsAsFlanks`) replaces the two full flank ships per side with small gunboats at king ±`sideboatOffsetX` (180 widened from 140 for a clearer gap, nudged `sideboatForwardOffset` 15 toward the arena), with separate `*Sideboat*` stats (1100 HP / 80·75 dmg / 200 rng); off restores legacy flank ships at flankX/flankZ. Role stays `Flank` (crowns unchanged), CardId `sideboat`. BattleController gained `playerSideboatTemplate`/`enemySideboatTemplate` GameObject slots (drag Blue/Red gunboat prefabs, like the king templates); `GetShipTemplate` now returns the king template only for kings (previously ALL ships cloned the king model), gunboat slots for sideboats, and the library prefab otherwise. Menu `PirateRoyale/Build Sideboat Option` (PrefabFactory) builds the fallback primitive sideboat prefab, registers it in UnitPrefabLibrary, enables the toggle, and assigns Assets/Models/Blue/RedGunboat prefabs to the slots in Main.unity. Sideboats ride ShipFloatClass.Skiff and their shots get cannon sound/FX. Verified in a clean copy: builder exit 0 (scene diff = two template assignments), EditMode 42/42 (2 new sideboat tests: beside-king layout/stats, legacy flank restore).
- Gunboat auto-fit scaling: BattleController `sideboatAutoFitToKing` (default on) measures king + gunboat hull lengths from renderer bounds and scales each spawned sideboat to `sideboatLengthRatioToKing` (0.55) of the king hull length × manual `sideboatScale`, fixing FBX/prefabs authored huge relative to the king. Cached per battle, recomputed on battle start. Verified in clean copy: builder sets scene fields, EditMode 42/42.
- Tall sinking splash: previously a sinking ship only got a flat ripple ring, so the splash was barely visible. `ArenaView.SpawnShipSplash(size)` now erupts a translucent crown column (peak ≈1.05·size+0.25 m, king ≈1.9 m) plus 10–72 pooled gravity droplets (upward 2.4–5.3·√size m/s ⇒ up to ~1.5–2 m for a king, stretched along velocity, die at surface) sized by hull class. `UnitView.BeginSinking` fires the main burst + a strong EmitSplash ripple (1.0·size radius, 3.4·size strength), with smaller stern (t=0.3) and bow (t=0.6) churn bursts as the hull rolls under; BattleController ShipSunk ripple bumped to 1.5/3.2. Splashes also count in ActiveEffectsCount and clear in ClearDynamic. Verified in clean copy: EditMode 42/42, PlayMode smoke 1/1 (sinks king, exercises splash path); height tuning may still want one visual check in Game view.
- Editable side decor: side mountains/trees/bushes/rocks were runtime-generated primitives (`ArenaView.DecorateSides`, seed 20261222) with no scene objects to edit. Menu `PirateRoyale/Build Editable Side Decor` bakes the same layout into Main.unity under `Arena/SideDecor` (7 mountains, 16 trees, bushes, rocks; one root per item) using rock/rock_dark/snow/leaf_dark materials, and sets new `ArenaView.generateSideDecor=false` (field defaults on elsewhere). Verified in clean copy: builder exit 0, EditMode 42/42, PlayMode 1/1.
- Gunboat muzzle puff: `UnitView.FindMuzzle` matched only king-style `muzzle_blue`/`muzzle_red`, so gunboat nodes `blue_muzzle`/`red_muzzle` were missed and puffs/tracers spawned at hull centre. Lookup now also matches `blue_muzzle`/`red_muzzle` and any `muzzle` node, so SpawnMuzzlePuff fires at the gunboat muzzle. Verified in clean copy: EditMode 42/42, PlayMode smoke 1/1.
- Removed isolated high-power water specular hotspots identified in the 2026-12-22 18:41:28 screenshot; expanded water bounds now cover the portrait camera horizon.
- Water pass from the 2026-12-22 18:52:04 screenshot: vertex swell rebalanced (no dominant sine -> no diagonal banding) with fine ripples moved into the fragment shader (analytic gradient, distance-faded); fresnel pow 4->2.5 plus distance horizon term so sky reflection engages at the steep portrait angle; broad low-power sun sheen + sparse sparkle restored (the old pow72 hotspot stays out); domain-warped depth variation, shallow tint + animated noise-broken foam ring at the centre island, shore shallow tint; crest highlights. Ships grounded with two-layer translucent hull-shadow discs in UnitView; wakes now emit at the stern only while moving (alternating side offset -> V trail), stationary hulls get slow weak lap foam; WaterFloat wakes throttled/XZ-only. Deploy lines softened at runtime in ArenaView (thinner, alpha 0.18 material, no shadow/collider) and IslandFoam disc pulses with shadows off. New tuning knobs (glint/ripple/sparkle) in WaterConfig + WaterSurfaceController fallbacks (no WaterConfig asset assigned in scene, runtime uses fallbacks). Verified in a clean copy (editor had the project open): EditMode 32/32, PlayMode smoke 1/1, no shader/C# errors; needs a 1x-scale visual re-check in the editor Game view.
- Floating mode: ship-like units (and other water-terrain units) now sample WaterSurfaceController.GetSurfaceHeight at bow/stern/port/starboard in UnitView.Sync, ride the average height (smoothed), and pitch/roll with wave slope (clamped ±6°, damped 0.65) instead of the old sine bob. The earlier standalone WaterFloat component was never attached to anything (0 refs in scene/prefabs/code) and would fight UnitView's per-frame transform writes, so buoyancy was integrated into UnitView instead; WaterFloat remains available for scene dressing. URP has no built-in buoyancy component (HDRP-only). Verified again in clean copy: EditMode 32/32, PlayMode 1/1.
- Dynamic ship-water physics (supersedes the kinematic floating above): `ShipFloatBody` (View/ShipWaterPhysics.cs, pure C#, EditMode-tested) integrates a 3-DOF rigid hull — 6 spring-damper sample points at bow/stern/quarters give heave/pitch/roll forces with per-class inertia (King slow/heavy, sloop light), sub-stepped at 240 Hz, fed by surface height + vertical water velocity. Hydrodynamic terms add surf behaviour: descending a wave face pitches the bow down and drops the hull proportional to slope*speed (SurfFactor), planing trim/lift grows with speed, acceleration squats the stern/braking dives the bow, turning heels the hull. UnitView.Sync drives it for ships AND all water-terrain units (XZ still sim-owned; Y/pitch/roll are the body's). Two-way interaction: wakes are now expanding ripple rings — WaterSurfaceController.GetSurfaceHeight adds analytic wake-wave height (mirrored in PirateWater.shader vertex displacement), so one hull's wake rocks another; ships emit stern wakes + bow V-waves scaled by speed/surf, plunge splashes when the bow drops fast, shore/island lap foam, and every moving water unit trails a wake. Anything hitting water splashes: deploy, spell impacts (tidal/kraken/anchor/keg), projectile hits on water, heavy hits/deaths of floating units, ship sinking, and hull-hull collisions (BattleController proximity check -> splash at contact + heave/pitch/roll impulse into both bodies, 0.6s per-pair cooldown); the tidal-wave front churns wakes along its travel. WaterFloat (scene dressing) now uses the same body. Tuning: WaterConfig ship-physics section (buoyancyResponseScale, surfStrength, wakeWaveHeight/PropagationSpeed/Lifetime) + controller fallbacks (no profile asset in scene); per-class params in ShipFloatParams.ForClass. Health bar/label counter-rotated level. Verified in clean copy: EditMode 40/40 (8 new ShipWaterPhysicsTests), PlayMode smoke 1/1, no shader/C# errors; 1x visual check in Game view still pending (hull ride height = surface - Draft + FreeboardOffset per class, may need per-prefab tweaks).

## Fixes (flags in BalanceConfig, all default on, all tested)
- [x] Fix1 Tidal Wave full arena (`FixTidalWaveFullArena`) — wave travels past mid-arena; off restores 1.0s life.
- [x] Fix2 Codex count computed from data (27+60=87) (`FixCodexCountComputed` selects 75 legacy label when off).
- [x] Fix3 Keg/Anchor 0.4s fall (`FixSpellFallDelay`) — no damage during fall; off = instant HTML hit.

## Finish-incomplete (flags, defaults on, tested)
- [x] Beacon Siege +0.15 elixir, 60s hold win (`BeaconSiegeEnabled`)
- [x] Beacon bonus to AI too (`BeaconBonusAppliesToAi`)
- [x] dualShot 2x60% (`DualShotEnabled`)
- [x] shellArmor -20% (`ShellArmorEnabled`)
- [x] Kraken pull 45 to spell centre (`KrakenPullEnabled`)
- [x] Powder Barge/Parrot explode on first attack (`ExplodeOnFirstAttackEnabled`)
- [x] Quests reset 24h (`QuestsReset24h`)

## Not verified / follow-ups
- Android APK build (interrupted while running; re-run `Build All` then File>Build Settings>Android>Build).
- Visual look/camera framing on a real portrait device or editor Game view at 1080x1920 (needs hand playtest).
- TMP label size on unit prefabs (auto-sized; confirm readability in Game view).
