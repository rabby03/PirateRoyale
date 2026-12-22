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
