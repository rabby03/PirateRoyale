using System;
using System.Collections.Generic;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.Services;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Terrain = PirateRoyale.Data.Terrain;

namespace PirateRoyale.View
{
    /// <summary>Owns the MatchSim, fixed-tick stepping, input (tap/drag/keys), view sync, pooled units and match-end flow.</summary>
    public class BattleController : MonoBehaviour
    {
        [Header("Ship templates (edit in scene: ShipTemplates group)")]
        public Transform playerKingTemplate, enemyKingTemplate;
        public Transform playerFlankLTemplate, playerFlankRTemplate, enemyFlankLTemplate, enemyFlankRTemplate;
        public ArenaView Arena;
        public CameraRig CameraRigComp;
        public UnitPrefabLibrary Library;
        public BalanceConfig BalanceConfigAsset;
        public Material playerMat, enemyMat, ringPlayerMat, ringEnemyMat, placementOkMat, placementBadMat;
        public AudioService Audio;

        public MatchSim Sim { get; private set; }
        public ProfileService ProfileSvc { get; set; }
        public bool InBattle { get; private set; }
        public bool Paused { get; private set; }
        public int Speed = 1;
        public int SelectedSlot = -1;
        public bool IsDragging { get; private set; }
        public MatchMode CurrentMode { get; private set; }
        public AiTierId CurrentTier { get; private set; }
        public bool RewardApplied { get; private set; }
        public MatchReward LastReward { get; private set; }

        public Action OnEnterBattle;
        public Action OnExitToHub;
        public Action<MatchReward, MatchSim> OnMatchEnded;
        public Action<string> OnTicker;
        public Action<string> OnToast;

        private readonly Dictionary<int, UnitView> _views = new Dictionary<int, UnitView>();
        private readonly Dictionary<string, Queue<UnitView>> _pool = new Dictionary<string, Queue<UnitView>>();
        private readonly Dictionary<string, GameObject> _prefabs = new Dictionary<string, GameObject>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        private float _acc;
        private float _waveTime;
        private float _endTimer = -1f;
        private BalanceData _bal;

        public BalanceData Balance => _bal ??= (BalanceConfigAsset != null ? BalanceData.FromConfig(BalanceConfigAsset) : BalanceData.Default);

        private void Awake()
        {
            if (Arena != null && Library != null)
            {
                Arena.projectilePrefab = Library.projectilePrefab;
                Arena.wavePrefab = Library.wavePrefab;
                Arena.ringFxPrefab = Library.ringFxPrefab;
            }
            if (Library != null && Library.keys != null)
                for (int i = 0; i < Library.keys.Length && i < Library.prefabs.Length; i++)
                    if (Library.prefabs[i] != null) _prefabs[Library.keys[i]] = Library.prefabs[i];
            if (CameraRigComp == null) CameraRigComp = FindObjectOfType<CameraRig>();
        }

        public void StartMatch(MatchMode mode, AiTierId tier)
        {
            ClearViews();
            CurrentMode = mode; CurrentTier = tier;
            var deck = ProfileSvc != null ? ProfileSvc.Profile.Deck.ToArray() : CardDatabase.DefaultDeck;
            var levels = ProfileSvc != null ? ProfileSvc.Profile.Levels : null;
            uint seed = (uint)(DateTime.UtcNow.Ticks & 0x7fffffff) ^ (uint)UnityEngine.Random.Range(1, int.MaxValue);
            Sim = new MatchSim(Balance, deck, null, seed, mode, tier, levels);
            InBattle = true; Paused = false; Speed = 1; SelectedSlot = -1; IsDragging = false;
            RewardApplied = false; _endTimer = -1f; _acc = 0f;
            if (Arena != null && Library != null)
            {
                Arena.projectilePrefab = Library.projectilePrefab;
                Arena.wavePrefab = Library.wavePrefab;
                Arena.ringFxPrefab = Library.ringFxPrefab;
            }
            Arena?.EnsurePools();
            Arena?.ClearDynamic();
            Arena?.SyncBeacon(null);
            OnEnterBattle?.Invoke();
            SyncViews();
        }

        public void ExitToHub()
        {
            InBattle = false; Sim = null; SelectedSlot = -1; IsDragging = false;
            ClearViews();
            if (Arena != null && Library != null)
            {
                Arena.projectilePrefab = Library.projectilePrefab;
                Arena.wavePrefab = Library.wavePrefab;
                Arena.ringFxPrefab = Library.ringFxPrefab;
            }
            Arena?.EnsurePools();
            Arena?.ClearDynamic();
            OnExitToHub?.Invoke();
        }

        private void ClearViews()
        {
            foreach (var kv in _views) ReturnToPool(kv.Value);
            _views.Clear();
        }

        private UnitView GetView(string poolKey, string prefabKey)
        {
            if (_pool.TryGetValue(poolKey, out var q) && q.Count > 0) return q.Dequeue();
            if (!_prefabs.TryGetValue(prefabKey, out var prefab)) { Debug.LogWarning($"Missing prefab for {prefabKey}"); return null; }
            var go = Instantiate(prefab, Arena != null ? Arena.transform : transform);
            var v = go.GetComponent<UnitView>() ?? go.AddComponent<UnitView>();
            return v;
        }

        private void ReturnToPool(UnitView v)
        {
            if (v == null) return;
            v.gameObject.SetActive(false);
            string key = v.PrefabKey;
            if (string.IsNullOrEmpty(key)) { Destroy(v.gameObject); return; }
            if (!_pool.TryGetValue(key, out var q)) { q = new Queue<UnitView>(); _pool[key] = q; }
            q.Enqueue(v);
            v.transform.SetParent(Arena != null ? Arena.transform : transform);
        }

        private UnitView EnsureView(Entity e)
        {
            if (_views.TryGetValue(e.Id, out var v)) return v;
            string prefabKey = e.CardId;
            string poolKey = e.CardId;
            if (e.IsShip || e.Role == UnitRole.Ship)
            {
                string suffix = e.Side == Side.Player ? "_P" : "_E";
                poolKey = e.CardId + suffix; // never reuse a view across sides (side-coloured models/health)
                if (_prefabs.ContainsKey(e.CardId + suffix)) prefabKey = e.CardId + suffix;
            }
            v = GetView(poolKey, prefabKey);
            if (v == null) return null;
            var def = (e.CardId == "king_ship" || e.CardId == "flank_ship") ? null : CardDatabase.Get(e.CardId);
            Transform shipTemplate = null;
            if (e.IsShip)
            {
                bool left = e.X < 0f;
                if (e.Role == UnitRole.King) shipTemplate = e.Side == Side.Player ? playerKingTemplate : enemyKingTemplate;
                else if (e.Side == Side.Player) shipTemplate = left ? playerFlankLTemplate : playerFlankRTemplate;
                else shipTemplate = left ? enemyFlankLTemplate : enemyFlankRTemplate;
            }
            v.Bind(e, def, playerMat, enemyMat, ringPlayerMat, ringEnemyMat, poolKey, shipTemplate);
            _views[e.Id] = v;
            return v;
        }

        private void SyncViews()
        {
            if (Sim == null) return;
            _seen.Clear();
            foreach (var e in Sim.Entities)
            {
                _seen.Add(e.Id);
                var v = EnsureView(e);
                if (v != null) v.Sync(e, _waveTime, CameraRigComp != null ? CameraRigComp.Cam : null);
            }
            // despawn removed (dead non-ship) units
            var remove = new List<int>();
            foreach (var kv in _views) if (!_seen.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (var id in remove) { ReturnToPool(_views[id]); _views.Remove(id); }
            Arena?.SyncProjectiles(Sim, Balance);
            Arena?.SyncWaves(Sim);
            Arena?.SyncBeacon(Sim.BeaconOwner);
        }

        private void HandleEvents()
        {
            foreach (var ev in Sim.Events)
            {
                switch (ev.Type)
                {
                    case SimEventType.Deploy:
                        Audio?.Deploy();
                        if (ev.Side == Side.Player) ProfileSvc?.AddDeployQuestProgress();
                        break;
                    case SimEventType.SpellCast:
                        if (ev.CardId == "tidal_wave") Audio?.Splash();
                        else if (ev.CardId == "sea_kraken") { Audio?.Kraken(); CameraRigComp?.AddShake(0.5f); }
                        else if (ev.CardId == "iron_anchor") Audio?.Anchor();
                        else Audio?.Cannon();
                        if (ev.Heavy) CameraRigComp?.AddShake(0.35f);
                        Arena?.SpawnRingFx(ev.X, ev.Z, ev.CardId == "sea_kraken" ? new Color(0.75f, 0.52f, 0.99f) : Color.white, 90f, 0.5f);
                        break;
                    case SimEventType.Shot:
                        {
                            // muzzle flash at the heavy gun (FBX muzzle node when present); tower ships also fire a visible tracer from it
                            bool isTower = ev.AttackerCardId == "king_ship" || ev.AttackerCardId == "flank_ship";
                            bool isShipLike = isTower || ev.AttackerCardId == "pirate_ship" || ev.AttackerCardId == "powder_barge" || ev.AttackerCardId == "armored_galleon";
                            float mx = ev.X, mz = ev.Z;
                            Vector3 muzzlePos = Vector3.zero; bool hasMuzzle = false;
                            if (isShipLike && _views.TryGetValue(ev.EntityId, out var av))
                            {
                                av.FaceToward(ArenaView.ToUnity(ev.Tx, ev.Tz));
                                hasMuzzle = av.TryGetMuzzleWorld(out muzzlePos);
                            }
                            if (hasMuzzle) ArenaView.ToHtml(muzzlePos, out mx, out mz);
                            Arena?.SpawnRingFx(mx, mz, ev.Side == Side.Player ? new Color(0.4f, 0.8f, 1f) : new Color(1f, 0.55f, 0.45f), 34f, 0.28f);
                            if (isShipLike) Arena?.SpawnMuzzlePuff(hasMuzzle ? muzzlePos : ArenaView.ToUnity(ev.X, ev.Z) + Vector3.up * 0.45f);
                            if (isTower)
                            {
                                var to = ArenaView.ToUnity(ev.Tx, ev.Tz); to.y = 0.35f;
                                var from = hasMuzzle ? muzzlePos : ArenaView.ToUnity(ev.X, ev.Z) + Vector3.up * 0.45f;
                                Arena?.SpawnTracerWorld(from, to, new Color(0.99f, 0.72f, 0.25f));
                                Audio?.Cannon();
                            }
                            else if (ev.ProjKindInt == 3) Audio?.Cannon();
                            else if (ev.ProjKindInt == 1) Audio?.Musket();
                        }
                        break;
                    case SimEventType.ProjectileHit:
                        Arena?.SpawnRingFx(ev.X, ev.Z, ColorFromKey(ev.CardId), Mathf.Max(30f, ev.Amount), 0.35f);
                        if (ev.Heavy) CameraRigComp?.AddShake(0.25f);
                        if (ev.CardId == "cannon" || ev.CardId == "keg" || ev.CardId == "kraken") Audio?.Cannon();
                        break;
                    case SimEventType.Hit:
                        if (ev.Heavy) { Arena?.SpawnRingFx(ev.X, ev.Z, new Color(0.98f, 0.57f, 0.14f), 80f, 0.4f); CameraRigComp?.AddShake(0.3f); }
                        break;
                    case SimEventType.Death:
                        Arena?.SpawnRingFx(ev.X, ev.Z, new Color(0.9f, 0.9f, 0.9f), 45f, 0.4f);
                        break;
                    case SimEventType.ShipSunk:
                        CameraRigComp?.AddShake(0.9f);
                        Audio?.Splash();
                        break;
                    case SimEventType.Capture:
                        OnToast?.Invoke(ev.Text);
                        break;
                    case SimEventType.Ticker:
                        OnTicker?.Invoke(ev.Text);
                        break;
                    case SimEventType.Overtime:
                        OnToast?.Invoke("Double Elixir Overtime!");
                        Audio?.Fanfare();
                        break;
                    case SimEventType.SuddenDeath:
                        OnToast?.Invoke("Sudden Death!");
                        break;
                    case SimEventType.MatchEnd:
                        BeginEndSequence();
                        break;
                }
            }
            Sim.Events.Clear();
        }

        private static Color ColorFromKey(string k) => k switch
        {
            "orb" => new Color(0.91f, 0.47f, 0.98f),
            "cannon" => new Color(0.99f, 0.57f, 0.14f),
            "keg" => new Color(0.98f, 0.72f, 0.24f),
            "anchor" => new Color(0.58f, 0.64f, 0.72f),
            "kraken" => new Color(0.75f, 0.52f, 0.99f),
            _ => new Color(0.99f, 0.88f, 0.28f)
        };

        private void BeginEndSequence()
        {
            if (RewardApplied || Sim == null || ProfileSvc == null) return;
            RewardApplied = true;
            bool won = Sim.Outcome == MatchOutcome.Victory;
            LastReward = ProfileSvc.ApplyMatchResult(won, Sim.PlayerCrowns, CurrentMode == MatchMode.BeaconSiege, Sim.ShipsSunk, null);
            if (won) Audio?.Fanfare(); else Audio?.Defeat();
            _endTimer = 1.4f;
        }

        private void Update()
        {
            Arena?.UpdateArena(Time.deltaTime);
            if (!InBattle || Sim == null) return;
            _waveTime += Time.deltaTime;

            HandleKeyboard();

            if (!Paused && !Sim.Over)
            {
                _acc += Time.deltaTime * Speed;
                int steps = 0;
                while (_acc >= MatchSim.TickDt && steps < 10)
                {
                    Sim.Step(MatchSim.TickDt);
                    HandleEvents();
                    _acc -= MatchSim.TickDt;
                    steps++;
                    if (Sim.Over) break;
                }
                if (steps >= 10) _acc = 0f;
            }
            else if (Sim.Over)
            {
                // drain any final events once
                if (Sim.Events.Count > 0) HandleEvents();
            }

            if (_endTimer > 0f)
            {
                _endTimer -= Time.deltaTime;
                if (_endTimer <= 0f)
                {
                    _endTimer = -1f;
                    OnMatchEnded?.Invoke(LastReward, Sim);
                }
            }

            SyncViews();
            UpdatePlacementAndTap();
        }

        private void HandleKeyboard()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) { SelectedSlot = -1; IsDragging = false; Arena?.HidePlacement(); return; }
            for (int i = 0; i < 4; i++)
            {
                bool pressed = i == 0 ? kb.digit1Key.wasPressedThisFrame : i == 1 ? kb.digit2Key.wasPressedThisFrame : i == 2 ? kb.digit3Key.wasPressedThisFrame : kb.digit4Key.wasPressedThisFrame;
                if (pressed) SelectSlot(i);
            }
        }

        public void SelectSlot(int slot)
        {
            if (Sim == null) return;
            if (slot < 0 || slot >= Sim.Hand.Count) return;
            var def = CardDatabase.Get(Sim.Hand[slot]);
            if (Sim.PlayerElixir < def.Cost) { OnToast?.Invoke("Not enough Elixir!"); return; }
            SelectedSlot = SelectedSlot == slot ? -1 : slot;
            if (SelectedSlot < 0) Arena?.HidePlacement();
        }

        public void BeginDrag(int slot)
        {
            if (Sim == null || slot < 0 || slot >= Sim.Hand.Count) return;
            var def = CardDatabase.Get(Sim.Hand[slot]);
            if (Sim.PlayerElixir < def.Cost) { OnToast?.Invoke("Not enough Elixir!"); return; }
            SelectedSlot = slot;
            IsDragging = true;
        }

        public void EndDragFromCard()
        {
            IsDragging = false;
            if (Sim == null || SelectedSlot < 0 || Sim.Over) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return; // released over UI: tap-select mode
            if (Pointer.current != null && TryScreenToHtml(Pointer.current.position.ReadValue(), out float x, out float z))
                TryDeploySelected(x, z);
        }

        public bool TryScreenToHtml(Vector2 screenPos, out float x, out float z)
        {
            x = 0f; z = 0f;
            var cam = CameraRigComp != null ? CameraRigComp.Cam : Camera.main;
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(screenPos);
            if (Mathf.Abs(ray.direction.y) < 0.0001f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0f) return false;
            var p = ray.origin + ray.direction * t;
            ArenaView.ToHtml(p, out x, out z);
            x = Mathf.Clamp(x, -450f, 450f);
            z = Mathf.Clamp(z, -700f, 700f);
            return true;
        }

        public bool TryDeploySelected(float x, float z)
        {
            if (Sim == null || SelectedSlot < 0) return false;
            bool ok = Sim.TryPlayHandSlot(SelectedSlot, x, z, out var fail);
            if (!ok)
            {
                if (fail == DeployFail.NotEnoughElixir) OnToast?.Invoke("Not enough Elixir!");
                else if (fail == DeployFail.InvalidTerrain)
                {
                    var def = CardDatabase.Get(Sim.Hand[SelectedSlot]);
                    OnToast?.Invoke(def.Terrain == Terrain.Island ? "Place on the Central Island!" : "Invalid deployment zone!");
                }
                return false;
            }
            // sync events from this deploy immediately (audio/quest/fx)
            HandleEvents();
            SyncViews();
            SelectedSlot = -1; IsDragging = false;
            Arena?.HidePlacement();
            return true;
        }

        private void UpdatePlacementAndTap()
        {
            if (Sim == null || Sim.Over) { Arena?.HidePlacement(); return; }
            var ptr = Pointer.current;
            if (ptr == null) return;

            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            // Tap-to-place: press on arena while a card is selected (not dragging from card)
            if (!IsDragging && SelectedSlot >= 0 && ptr.press.wasPressedThisFrame && !overUi)
            {
                if (TryScreenToHtml(ptr.position.ReadValue(), out float x, out float z))
                {
                    TryDeploySelected(x, z);
                    return;
                }
            }

            if (SelectedSlot >= 0 && Sim.Hand.Count > SelectedSlot)
            {
                if (TryScreenToHtml(ptr.position.ReadValue(), out float x, out float z))
                {
                    var def = CardDatabase.Get(Sim.Hand[SelectedSlot]);
                    bool valid = Sim.IsValidPosition(def, x, z, Side.Player);
                    float radius = def.Terrain == Terrain.Spell ? def.Radius : 46f;
                    Arena?.ShowPlacement(x, z, radius, valid, placementOkMat, placementBadMat);
                }
            }
            else Arena?.HidePlacement();
        }

        public void TogglePause() => Paused = !Paused;
        public void ToggleSpeed() => Speed = Speed == 1 ? 2 : 1;
        public void ToggleCamera() => CameraRigComp?.Toggle();
        public string TerrainHintFor(int slot)
        {
            if (Sim == null || slot < 0 || slot >= Sim.Hand.Count) return "";
            var def = CardDatabase.Get(Sim.Hand[slot]);
            return def.Terrain == Terrain.Island ? "Tap/Drag on Central Island" : def.Terrain == Terrain.Spell ? "Tap/Drag Anywhere" : "Tap/Drag in Water Lanes";
        }
    }
}
