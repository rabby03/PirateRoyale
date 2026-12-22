# Pirate Royale port — progress

Unity: `~/Unity/Hub/Editor/6000.0.83f1/Editor/Unity` (6000.0.83f1)
HTML source copied to `Reference/pirate_royale_3d.html` and read in full (1506 lines): 27 playable cards + 60 codex names = 87.

## Phases
- [x] Phase 1: project setup, folders, asmdefs, data layer, AGENTS.md
- [ ] Phase 2: simulation core + EditMode tests
- [ ] Phase 3: arena scene, camera, unit views, input, placement
- [ ] Phase 4: AI, spells, effects, audio
- [ ] Phase 5: battle HUD + end-of-match flow
- [ ] Phase 6: hub, deck builder, shop, quests, saving
- [ ] Phase 7: polish, pooling perf, Android settings, README

## Decisions
- Sim in HTML units; View converts x/100, -html.z/100.
- `CardData`/`BalanceData`/`AiTierData` plain structs in Core are the single source for balance tables; Editor `Build All` writes the ScriptableObject assets from them (sim never reads SOs at runtime per-tick).
- Input via `UnityEngine.InputSystem` Pointer/Keyboard directly (no .inputactions asset needed).
- Hub/HUD hierarchy built in code (UIFactory) from empty roots in the generated scene; scene/prefabs/materials only via Editor builder.

## Fixes (flags in BalanceConfig)
- [ ] Fix1 Tidal Wave full arena (`FixTidalWaveFullArena`, default on)
- [ ] Fix2 Codex count computed from data (27+60=87)
- [ ] Fix3 Keg/Anchor 0.4s fall (`FixSpellFallDelay`, default on)

## Finish-incomplete (flags, defaults on)
- [ ] Beacon Siege +0.15 elixir, 60s hold win (`BeaconSiegeEnabled`)
- [ ] Beacon bonus to AI too (`BeaconBonusAppliesToAi`)
- [ ] dualShot 2x60% (`DualShotEnabled`)
- [ ] shellArmor -20% (`ShellArmorEnabled`)
- [ ] Kraken pull 45 (`KrakenPullEnabled`)
- [ ] Powder Barge/Parrot explode on first attack (`ExplodeOnFirstAttackEnabled`)
- [ ] Quests reset 24h (`QuestsReset24h`)
