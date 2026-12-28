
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
    public class BattleController : MonoBehaviour
    {
        [Header("Ship Templates")]
        public Transform playerKingTemplate;
        public Transform enemyKingTemplate;
        [Header("Sideboat / Gunboat Templates (beside each king)")]
        [Tooltip("Drag the blue gunboat prefab/FBX here (e.g. Assets/Models/BlueGunboat.prefab). Used for player sideboats when BalanceConfig.useSideboatsAsFlanks is on. Leave empty to use the built-in 'sideboat' prefab.")]
        public GameObject playerSideboatTemplate;
        [Tooltip("Drag the red gunboat prefab/FBX here (e.g. Assets/Models/RedGunboat.prefab). Used for enemy sideboats when BalanceConfig.useSideboatsAsFlanks is on. Leave empty to use the built-in 'sideboat' prefab.")]
        public GameObject enemySideboatTemplate;
        [Tooltip("Auto-scale gunboats so their hull length is sideboatLengthRatioToKing of the king ship's hull length (measured from renderer bounds). Handles FBX/prefabs authored at any size. Turn off to use the template's own scale times sideboatScale.")]
        public bool sideboatAutoFitToKing = true;
        [Range(0.1f, 1.5f)]
        [Tooltip("Gunboat hull length as a fraction of the king hull length (0.55 = just over half the king).")]
        public float sideboatLengthRatioToKing = 0.55f;
        [Tooltip("Manual multiplier applied on top of the auto-fit (or on the template scale when auto-fit is off).")]
        public float sideboatScale = 1f;
        private float _playerSideboatFit = -1f, _enemySideboatFit = -1f;

        [Header("Scene References")]
        public ArenaView Arena;
        public CameraRig CameraRigComp;
        public UnitPrefabLibrary Library;
        public BalanceConfig BalanceConfigAsset;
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
        /// <summary>SideDecor environment picked in the hub menu (0 = Env 1).
        /// Unlocked: applies to both Standard and Beacon Siege.</summary>
        public int SelectedEnvironmentIndex;
        public bool RewardApplied { get; private set; }
        public MatchReward LastReward { get; private set; }

        public Action OnEnterBattle;
        public Action OnExitToHub;
        public Action<MatchReward, MatchSim> OnMatchEnded;
        public Action<string> OnTicker;
        public Action<string> OnToast;

        private readonly Dictionary<int, UnitView> _views =
            new Dictionary<int, UnitView>();

        private readonly Dictionary<string, Queue<UnitView>> _pool =
            new Dictionary<string, Queue<UnitView>>();

        private readonly Dictionary<string, GameObject> _prefabs =
            new Dictionary<string, GameObject>();

        private readonly HashSet<string> _missingPrefabs =
            new HashSet<string>();

        private readonly HashSet<int> _seen =
            new HashSet<int>();

        private float _acc;
        private float _waveTime;
        private float _endTimer = -1f;
        private BalanceData _bal;

        // ---- water interaction state ----
        private WaterSurfaceController _water;
        private float _tidalFxTimer;
        private readonly Dictionary<long, float> _hullCollisions =
            new Dictionary<long, float>();

        private WaterSurfaceController Water
        {
            get
            {
                if (_water == null)
                    _water = FindFirstObjectByType<WaterSurfaceController>();
                return _water;
            }
        }

        /// <summary>True if an HTML position is open water (outside the
        /// centre-island sand ellipse, whose shader radii are 2.0 x 1.05
        /// Unity units = 200 x 105 HTML).</summary>
        private static bool IsOpenWater(float hx, float hz)
        {
            float ex = hx / 200f, ez = hz / 105f;
            return ex * ex + ez * ez > 1f;
        }

        /// <summary>Splash/ripple on the water surface at an HTML position.
        /// No-op on the island sand.</summary>
        private void WaterSplash(float hx, float hz, float radius, float strength)
        {
            var w = Water;
            if (w == null || !IsOpenWater(hx, hz)) return;
            Vector3 p = ArenaView.ToUnity(hx, hz);
            p.y = 0f;
            w.EmitSplash(p, radius, strength);
        }

        private bool VictimOnWater(SimEvent ev)
        {
            return _views.TryGetValue(ev.EntityId, out var v) && v.OnWaterNow;
        }

        public BalanceData Balance =>
            _bal ??= BalanceConfigAsset != null
                ? BalanceData.FromConfig(BalanceConfigAsset)
                : BalanceData.Default;

        private void Awake()
        {
            LoadLibraryPrefabs();

            if (CameraRigComp == null)
                CameraRigComp = FindObjectOfType<CameraRig>();

            ConfigureArena();
        }

        private void LoadLibraryPrefabs()
        {
            _prefabs.Clear();

            if (Library == null ||
                Library.keys == null ||
                Library.prefabs == null)
                return;

            int count = Mathf.Min(
                Library.keys.Length,
                Library.prefabs.Length
            );

            for (int i = 0; i < count; i++)
            {
                if (string.IsNullOrEmpty(Library.keys[i]))
                    continue;

                if (Library.prefabs[i] != null)
                    _prefabs[Library.keys[i]] = Library.prefabs[i];
            }
        }

        private void ConfigureArena()
        {
            if (Arena == null || Library == null)
                return;

            Arena.projectilePrefab = Library.projectilePrefab;
            Arena.wavePrefab = Library.wavePrefab;
            Arena.ringFxPrefab = Library.ringFxPrefab;
        }

        public void StartMatch(MatchMode mode, AiTierId tier)
        {
            ClearViews();

            CurrentMode = mode;
            CurrentTier = tier;

            var deck = ProfileSvc != null
                ? ProfileSvc.Profile.Deck.ToArray()
                : CardDatabase.DefaultDeck;

            var levels = ProfileSvc != null
                ? ProfileSvc.Profile.Levels
                : null;

            uint seed =
                (uint)(DateTime.UtcNow.Ticks & 0x7fffffff) ^
                (uint)UnityEngine.Random.Range(1, int.MaxValue);

            Sim = new MatchSim(
                ApplyIslandCollideSelection(),
                deck,
                null,
                seed,
                mode,
                tier,
                levels
            );

            InBattle = true;
            Paused = false;
            Speed = 1;
            SelectedSlot = -1;
            IsDragging = false;

            RewardApplied = false;
            LastReward = default;
            _playerSideboatFit = -1f; // recompute gunboat auto-fit from current templates/ratios
            _enemySideboatFit = -1f;

            _endTimer = -1f;
            _acc = 0f;
            _waveTime = 0f;

            ConfigureArena();

            // Environment is player-selected in the hub, not locked to mode.
            Arena?.SetEnvironment(SelectedEnvironmentIndex);
            Arena?.EnsurePools();
            Arena?.ClearDynamic();
            Arena?.SyncBeacon(null);

            OnEnterBattle?.Invoke();

            SyncViews();
        }

        public void ExitToHub()
        {
            InBattle = false;
            Sim = null;
            SelectedSlot = -1;
            IsDragging = false;

            ClearViews();

            ConfigureArena();

            Arena?.EnsurePools();
            Arena?.ClearDynamic();

            OnExitToHub?.Invoke();
        }

        private void ClearViews()
        {
            foreach (var kv in _views)
                ReturnToPool(kv.Value);

            _views.Clear();
        }

        private Transform GetShipTemplate(Entity e)
        {
            // Only the king hull uses the king template — flank ships and
            // deployed ship cards use their own library prefabs, and sideboats
            // use the gunboat slots above (drag Blue/Red gunboat prefabs here).
            // Returning null makes GetView fall back to the unit prefab library.
            if (e.CardId == "sideboat")
            {
                GameObject gunboat = e.Side == Side.Player
                    ? playerSideboatTemplate
                    : enemySideboatTemplate;
                return gunboat != null ? gunboat.transform : null;
            }
            if (e.Role == UnitRole.King)
            {
                return e.Side == Side.Player
                    ? playerKingTemplate
                    : enemyKingTemplate;
            }
            return null;
        }

        /// <summary>Longest horizontal hull extent (Unity units) over all renderers.</summary>
        private static float HullLengthOf(Transform t)
        {
            if (t == null) return 0f;
            var renderers = t.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return 0f;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return Mathf.Max(b.size.x, b.size.z);
        }

        /// <summary>Scale (relative to the gunboat template's own scale) that makes the
        /// gunboat hull sideboatLengthRatioToKing times the king hull length, times
        /// the manual sideboatScale. Cached per battle; recomputed on battle start.</summary>
        private float GetSideboatFit(Side side)
        {
            float cached = side == Side.Player ? _playerSideboatFit : _enemySideboatFit;
            if (cached >= 0f) return cached;
            float fit = sideboatScale;
            if (sideboatAutoFitToKing)
            {
                Transform gunboat = (side == Side.Player ? playerSideboatTemplate : enemySideboatTemplate)?.transform;
                Transform king = side == Side.Player ? playerKingTemplate : enemyKingTemplate;
                float gunLen = HullLengthOf(gunboat);
                float kingLen = HullLengthOf(king);
                if (gunLen > 0.001f && kingLen > 0.001f)
                    fit = (kingLen * sideboatLengthRatioToKing / gunLen) * sideboatScale;
            }
            if (side == Side.Player) _playerSideboatFit = fit; else _enemySideboatFit = fit;
            return fit;
        }

        private UnitView GetView(
            string poolKey,
            string prefabKey,
            Transform controllerTemplate = null)
        {
            if (_pool.TryGetValue(poolKey, out var queue))
            {
                while (queue.Count > 0)
                {
                    UnitView pooled = queue.Dequeue();

                    if (pooled != null)
                    {
                        pooled.gameObject.SetActive(true);
                        return pooled;
                    }
                }
            }

            Transform parent = Arena != null
                ? Arena.transform
                : transform;

            GameObject go = null;

            if (controllerTemplate != null)
            {
                go = Instantiate(
                    controllerTemplate.gameObject,
                    parent
                );

                go.name = controllerTemplate.name + "_Instance";

                if (prefabKey == "sideboat")
                {
                    float fit = controllerTemplate == playerSideboatTemplate?.transform
                        ? GetSideboatFit(Side.Player)
                        : controllerTemplate == enemySideboatTemplate?.transform
                            ? GetSideboatFit(Side.Enemy)
                            : sideboatScale;
                    go.transform.localScale = controllerTemplate.localScale * fit;
                }
            }
            else if (_prefabs.TryGetValue(prefabKey, out GameObject prefab))
            {
                if (prefab != null)
                    go = Instantiate(prefab, parent);
            }
            else if (_missingPrefabs.Add(prefabKey))
            {
                Debug.LogWarning($"[PirateRoyale] Missing unit prefab for '{prefabKey}' in UnitPrefabLibrary. Run its PirateRoyale/Build ... Card menu item or Build All.");
            }

            if (go == null)
                return null;

            UnitView view = go.GetComponent<UnitView>();

            if (view == null)
                view = go.AddComponent<UnitView>();

            return view;
        }

        private void ReturnToPool(UnitView view)
        {
            if (view == null)
                return;

            view.gameObject.SetActive(false);

            string key = view.PrefabKey;

            if (string.IsNullOrEmpty(key))
            {
                Destroy(view.gameObject);
                return;
            }

            if (!_pool.TryGetValue(key, out var queue))
            {
                queue = new Queue<UnitView>();
                _pool[key] = queue;
            }

            queue.Enqueue(view);

            view.transform.SetParent(
                Arena != null ? Arena.transform : transform,
                false
            );
        }

        private UnitView EnsureView(Entity e)
        {
            if (_views.TryGetValue(e.Id, out var existing))
                return existing;

            bool isShip = e.IsShip || e.Role == UnitRole.Ship;

            string sideSuffix =
                e.Side == Side.Player ? "_P" : "_E";

            string poolKey = e.CardId + sideSuffix;

            Transform shipTemplate = isShip
                ? GetShipTemplate(e)
                : null;

            string prefabKey = e.CardId;

            CardData def = isShip
                ? null
                : CardDatabase.Get(e.CardId);

            UnitView view = GetView(
                poolKey,
                prefabKey,
                shipTemplate
            );

            if (view == null)
                return null;

            view.Bind(e, def, poolKey);

            _views[e.Id] = view;

            return view;
        }

        private void SyncViews()
        {
            if (Sim == null)
                return;

            _seen.Clear();

            foreach (var e in Sim.Entities)
            {
                _seen.Add(e.Id);

                UnitView view = EnsureView(e);

                if (view != null)
                {
                    view.Sync(
                        e,
                        _waveTime,
                        CameraRigComp != null
                            ? CameraRigComp.Cam
                            : null
                    );
                }
            }

            var remove = new List<int>();

            foreach (var kv in _views)
            {
                if (!_seen.Contains(kv.Key))
                    remove.Add(kv.Key);
            }

            foreach (int id in remove)
            {
                ReturnToPool(_views[id]);
                _views.Remove(id);
            }

            Arena?.SyncProjectiles(Sim, Balance);
            Arena?.SyncWaves(Sim);
            Arena?.SyncBeacon(Sim.BeaconOwner);

            SyncWaterCollisions();
            SyncTidalWaveWater();
        }

        private static float HullRadiusHtml(Entity e)
        {
            return e.Role == UnitRole.King ? 85f :
                   e.IsShip ? 65f :
                   e.Role == UnitRole.Ship ? 50f : 38f;
        }

        /// <summary>
        /// View-side hull contact: when two floating bodies sail into each
        /// other they splash at the contact point and both buoyancy bodies
        /// take a heave/pitch/roll impulse (the struck hull rocks away, the
        /// bow rides up over the other). Sim positions are untouched; this
        /// is purely the visible water/hull response. Per-pair cooldown so
        /// grinding hulls do not machine-gun splashes.
        /// </summary>
        private void SyncWaterCollisions()
        {
            var w = Water;
            if (w == null || Sim == null) return;

            float now = Time.time;
            if (_hullCollisions.Count > 512) _hullCollisions.Clear();

            var ents = Sim.Entities;
            for (int i = 0; i < ents.Count; i++)
            {
                var a = ents[i];
                if (!a.Alive || a.TerrainType != Data.Terrain.Water) continue;
                if (!_views.TryGetValue(a.Id, out var va) || !va.OnWaterNow) continue;

                for (int j = i + 1; j < ents.Count; j++)
                {
                    var b = ents[j];
                    if (!b.Alive || b.TerrainType != Data.Terrain.Water) continue;
                    if (!_views.TryGetValue(b.Id, out var vb) || !vb.OnWaterNow) continue;

                    float dx = b.X - a.X, dz = b.Z - a.Z;
                    float rr = HullRadiusHtml(a) + HullRadiusHtml(b);
                    float d2 = dx * dx + dz * dz;
                    if (d2 >= rr * rr || d2 < 0.01f) continue;

                    long key = ((long)Math.Min(a.Id, b.Id) << 32) | (uint)Math.Max(a.Id, b.Id);
                    if (_hullCollisions.TryGetValue(key, out float t) && now - t < 0.6f)
                        continue;
                    _hullCollisions[key] = now;

                    float dist = Mathf.Sqrt(d2);
                    Vector3 dir = new Vector3(dx / dist, 0f, -dz / dist); // Unity XZ

                    Vector3 relVel = vb.WaterVelocity - va.WaterVelocity;
                    float closing = Mathf.Max(0.05f, -Vector3.Dot(relVel, dir));
                    float k = Mathf.Clamp(closing * 1.6f, 0.25f, 1.6f);

                    Vector3 mid = (va.transform.position + vb.transform.position) * 0.5f;
                    mid.y = 0f;
                    w.EmitSplash(mid, 0.45f + 0.3f * k, 1f + k);

                    ApplyHullImpulse(va, dir, k);
                    ApplyHullImpulse(vb, -dir, k);
                }
            }
        }

        private static void ApplyHullImpulse(UnitView view, Vector3 towardOther, float k)
        {
            Transform t = view.transform;
            float side = Vector3.Dot(towardOther, t.right);   // + other on starboard
            float ahead = Vector3.Dot(towardOther, t.forward); // + other ahead
            // Rock away from the blow, bow rides up, hull lifts a touch.
            view.ApplyWaterImpulse(0.22f * k, ahead * 16f * k, -side * 20f * k);
        }

        /// <summary>Tidal-wave spell front continuously churns the surface
        /// it travels over.</summary>
        private void SyncTidalWaveWater()
        {
            var w = Water;
            if (w == null || Sim == null || Sim.Waves.Count == 0) return;

            _tidalFxTimer -= Time.deltaTime;
            if (_tidalFxTimer > 0f) return;
            _tidalFxTimer = 0.16f;

            for (int i = 0; i < Sim.Waves.Count; i++)
            {
                float z = -Sim.Waves[i].Z * 0.01f; // HTML z -> Unity z
                for (int s = -2; s <= 2; s++)
                {
                    w.EmitWake(new Vector3(s * 1.6f, 0f, z), 0.5f, 1.15f);
                }
            }
        }

        private void HandleEvents()
        {
            foreach (var ev in Sim.Events)
            {
                switch (ev.Type)
                {
                    case SimEventType.Deploy:
                        Audio?.Deploy();
                        // Anything entering the water splashes in.
                        WaterSplash(ev.X, ev.Z, 0.55f, 1.3f);

                        if (ev.Side == Side.Player)
                            ProfileSvc?.AddDeployQuestProgress();
                        break;

                    case SimEventType.SpellCast:
                        if (ev.CardId == "tidal_wave")
                            Audio?.Splash();
                        else if (ev.CardId == "iron_anchor")
                            Audio?.Anchor();
                        else
                            Audio?.Cannon();

                        if (ev.Heavy)
                            CameraRigComp?.AddShake(0.35f);

                        Arena?.SpawnRingFx(
                            ev.X,
                            ev.Z,
                            Color.white,
                            90f,
                            0.5f
                        );

                        // Spells that hit the surface throw real water up.
                        if (ev.CardId == "tidal_wave")
                            WaterSplash(ev.X, ev.Z, 1.1f, 2f);
                        else if (ev.CardId == "iron_anchor")
                            WaterSplash(ev.X, ev.Z, 0.5f, 1.5f);

                        // Broadside Battery spell: the casting side's King turns its side
                        // cannons onto the aim point and fires from the barrels.
                        if (ev.CardId == "broadside_battery")
                            RotateKingToward(ev.Side, ev.X, ev.Z, fireFx: true, broadside: true);
                        break;

                    case SimEventType.Shot:
                    {
                        bool isShipLike =
                            _views.TryGetValue(
                                ev.EntityId,
                                out var attackerView
                            );

                        bool isTower =
                            ev.AttackerCardId == "king_ship" ||
                            ev.AttackerCardId == "sideboat" ||
                            ev.AttackerCardId == "flank_ship";

                        float mx = ev.X;
                        float mz = ev.Z;

                        Vector3 muzzlePos = Vector3.zero;
                        bool hasMuzzle = false;

                        if (isShipLike && attackerView != null)
                        {
                            attackerView.FaceToward(
                                ArenaView.ToUnity(ev.Tx, ev.Tz)
                            );

                            hasMuzzle =
                                attackerView.TryGetMuzzleWorld(
                                    out muzzlePos
                                );
                        }

                        if (hasMuzzle)
                            ArenaView.ToHtml(muzzlePos, out mx, out mz);

                        Arena?.SpawnRingFx(
                            mx,
                            mz,
                            ev.Side == Side.Player
                                ? new Color(0.4f, 0.8f, 1f)
                                : new Color(1f, 0.55f, 0.45f),
                            34f,
                            0.28f
                        );

                        if (isShipLike && ev.AttackerCardId != "bomber_parrots" && ev.AttackerCardId != "dragon_turtle")
                        {
                            Arena?.SpawnMuzzlePuff(
                                hasMuzzle
                                    ? muzzlePos
                                    : ArenaView.ToUnity(ev.X, ev.Z) +
                                      Vector3.up * 0.45f
                            );
                        }

                        if (ev.AttackerCardId == "dragon_turtle")
                        {
                            var targetWorld = ArenaView.ToUnity(ev.Tx, ev.Tz);
                            Arena?.SpawnFireBreath(attackerView, targetWorld, ev.Tx, ev.Tz);
                            Audio?.FireBreath();
                        }

                        // Bomber Parrots: a visible iron bomb drops from the
                        // bird and bursts into smoke where it hits the target.
                        if (ev.AttackerCardId == "bomber_parrots")
                        {
                            var bombFrom = ArenaView.ToUnity(ev.X, ev.Z) + Vector3.up * 0.85f;
                            var bombTo = ArenaView.ToUnity(ev.Tx, ev.Tz);
                            bombTo.y = 0.3f;
                            Arena?.SpawnFallingBomb(bombFrom, bombTo);
                            Audio?.Cannon();
                        }

                        if (isTower)
                        {
                            var to = ArenaView.ToUnity(ev.Tx, ev.Tz);
                            to.y = 0.35f;

                            var from = hasMuzzle
                                ? muzzlePos
                                : ArenaView.ToUnity(ev.X, ev.Z) +
                                  Vector3.up * 0.45f;

                            // Visible iron cannonball (the old hair-thin
                            // tracer dart was nearly invisible at distance).
                            Arena?.SpawnCannonball(from, to);

                            Audio?.Cannon();
                        }
                        else if (ev.ProjKindInt == 3)
                            Audio?.Cannon();
                        else if (ev.ProjKindInt == 1 || ev.ProjKindInt == 4)
                            Audio?.Musket(); // bullet crack / crossbow thwip
                        else if (ev.ProjKindInt == 6 && ev.AttackerCardId != "dragon_turtle")
                            Audio?.FireBreath();

                        break;
                    }

                    case SimEventType.Explosion:
                    {
                        // Sea mine detonation: flash + sparks + smoke + splash.
                        var blastPos = ArenaView.ToUnity(ev.X, ev.Z);
                        Arena?.SpawnExplosionBlast(blastPos, ev.Amount / 100f);
                        Audio?.Cannon();
                        if (CameraRigComp != null)
                        {
                            float d = Vector3.Distance(blastPos, CameraRigComp.transform.position);
                            CameraRigComp.AddShake(d < 6f ? 0.22f : 0.08f);
                        }
                        break;
                    }

                    case SimEventType.ProjectileHit:
                        if (ev.CardId == "water_jelly")
                        {
                            var jellyPos = ArenaView.ToUnity(ev.X, ev.Z);
                            jellyPos.y = 0.72f;
                            Arena?.SpawnJellyBurst(jellyPos);
                        }
                        else if (ev.CardId == "firebreath")
                        {
                            var firePos = ArenaView.ToUnity(ev.X, ev.Z);
                            firePos.y = 0.42f;
                            Arena?.SpawnFireBreathImpact(firePos, Mathf.Max(0.4f, ev.Amount * 0.01f));
                        }
                        Arena?.SpawnRingFx(
                            ev.X,
                            ev.Z,
                            ColorFromKey(ev.CardId),
                            Mathf.Max(30f, ev.Amount),
                            0.35f
                        );

                        // Projectiles striking water (or a hull floating on
                        // it) splash; hits on island sand do not.
                        if (ev.WaterImpact)
                        {
                            Arena?.SpawnCombatSplash(
                                ArenaView.ToUnity(ev.X, ev.Z),
                                ev.Heavy ? 0.72f : 0.46f);
                        }
                        WaterSplash(ev.X, ev.Z,
                            Mathf.Clamp(ev.Amount * 0.004f, 0.3f, 0.9f),
                            ev.Heavy ? 1.8f : 1.1f);

                        if (ev.Heavy)
                            CameraRigComp?.AddShake(0.25f);

                        if (ev.CardId == "cannon" ||
                            ev.CardId == "keg" ||
                            ev.CardId == "kraken")
                            Audio?.Cannon();

                        break;

                    case SimEventType.Hit:
                        // A heavy blow landing on a floating hull throws spray.
                        if (VictimOnWater(ev))
                        {
                            // Melee/ranged troop hits used to stop at the
                            // shader ripple above.  Give the displaced water a
                            // real ballistic burst too: ArenaView owns the
                            // pooled droplets and gravity simulation, while
                            // this event remains purely presentation-side.
                            Arena?.SpawnCombatSplash(
                                ArenaView.ToUnity(ev.X, ev.Z),
                                ev.Heavy ? 0.72f : 0.46f);
                            WaterSplash(ev.X, ev.Z, 0.45f, ev.Heavy ? 1.5f : 0.9f);
                        }

                        if (ev.Heavy)
                        {
                            Arena?.SpawnRingFx(
                                ev.X,
                                ev.Z,
                                new Color(0.98f, 0.57f, 0.14f),
                                80f,
                                0.4f
                            );

                            CameraRigComp?.AddShake(0.3f);
                        }
                        break;

                    case SimEventType.Death:
                        Arena?.SpawnRingFx(
                            ev.X,
                            ev.Z,
                            new Color(0.9f, 0.9f, 0.9f),
                            45f,
                            0.4f
                        );
                        if (VictimOnWater(ev))
                            WaterSplash(ev.X, ev.Z, 0.6f, 1.4f);
                        break;

                    case SimEventType.ShipSunk:
                        CameraRigComp?.AddShake(0.9f);
                        Audio?.Splash();
                        WaterSplash(ev.X, ev.Z, 1.5f, 3.2f);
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

        private static Color ColorFromKey(string key) => key switch
        {
            "orb" => new Color(0.91f, 0.47f, 0.98f),
            "cannon" => new Color(0.99f, 0.57f, 0.14f),
            "keg" => new Color(0.98f, 0.72f, 0.24f),
            "anchor" => new Color(0.58f, 0.64f, 0.72f),
            "kraken" => new Color(0.75f, 0.52f, 0.99f),
            "firebreath" => new Color(1.0f, 0.48f, 0.08f),
            _ => new Color(0.99f, 0.88f, 0.28f)
        };

        private void BeginEndSequence()
        {
            if (RewardApplied || Sim == null || ProfileSvc == null)
                return;

            RewardApplied = true;

            bool won = Sim.Outcome == MatchOutcome.Victory;

            LastReward = ProfileSvc.ApplyMatchResult(
                won,
                Sim.PlayerCrowns,
                CurrentMode == MatchMode.BeaconSiege,
                Sim.ShipsSunk,
                null
            );

            if (won)
                Audio?.Fanfare();
            else
                Audio?.Defeat();

            _endTimer = 1.4f;
        }

        private void Update()
        {
            Arena?.UpdateArena(Time.deltaTime);

            if (!InBattle || Sim == null)
                return;

            _waveTime += Time.deltaTime;

            HandleKeyboard();

            // Live island-collider tweaks: inspector slider edits in the
            // editor apply to the running match immediately.
            Arena?.ApplyIslandColliderSliders(Sim.Bal);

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

                    if (Sim.Over)
                        break;
                }

                if (steps >= 10)
                    _acc = 0f;
            }
            else if (Sim.Over)
            {
                if (Sim.Events.Count > 0)
                    HandleEvents();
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

            if (kb == null)
                return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                SelectedSlot = -1;
                IsDragging = false;
                Arena?.HidePlacement();
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                bool pressed =
                    i == 0 ? kb.digit1Key.wasPressedThisFrame :
                    i == 1 ? kb.digit2Key.wasPressedThisFrame :
                    i == 2 ? kb.digit3Key.wasPressedThisFrame :
                    kb.digit4Key.wasPressedThisFrame;

                if (pressed)
                    SelectSlot(i);
            }
        }

        public void SelectSlot(int slot)
        {
            if (Sim == null ||
                slot < 0 ||
                slot >= Sim.Hand.Count)
                return;

            var def = CardDatabase.Get(Sim.Hand[slot]);

            if (Sim.PlayerElixir < def.Cost)
            {
                OnToast?.Invoke("Not enough Elixir!");
                return;
            }

            SelectedSlot = SelectedSlot == slot ? -1 : slot;

            if (SelectedSlot < 0)
                Arena?.HidePlacement();
        }

        public void BeginDrag(int slot)
        {
            if (Sim == null ||
                slot < 0 ||
                slot >= Sim.Hand.Count)
                return;

            var def = CardDatabase.Get(Sim.Hand[slot]);

            if (Sim.PlayerElixir < def.Cost)
            {
                OnToast?.Invoke("Not enough Elixir!");
                return;
            }

            SelectedSlot = slot;
            IsDragging = true;
        }

        public void EndDragFromCard()
        {
            IsDragging = false;

            if (Sim == null || SelectedSlot < 0 || Sim.Over)
                return;

            if (EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject())
                return;

            if (Pointer.current != null &&
                TryScreenToHtml(
                    Pointer.current.position.ReadValue(),
                    out float x,
                    out float z))
            {
                TryDeploySelected(x, z);
            }
        }

        public bool TryScreenToHtml(
            Vector2 screenPos,
            out float x,
            out float z)
        {
            x = 0f;
            z = 0f;

            var cam = CameraRigComp != null
                ? CameraRigComp.Cam
                : Camera.main;

            if (cam == null)
                return false;

            var ray = cam.ScreenPointToRay(screenPos);

            if (Mathf.Abs(ray.direction.y) < 0.0001f)
                return false;

            float t = -ray.origin.y / ray.direction.y;

            if (t < 0f)
                return false;

            var p = ray.origin + ray.direction * t;

            ArenaView.ToHtml(p, out x, out z);

            x = Mathf.Clamp(x, -450f, 450f);
            z = Mathf.Clamp(z, -700f, 700f);

            return true;
        }

        /// <summary>Resolves the effective island collision ellipse for this
        /// match: BalanceConfig values by default, overridden by the scene
        /// object assigned to ArenaView.islandCollideArea when set (its
        /// world scale = ellipse diameter in metres, its position = centre).
        /// Also feeds ArenaView's editor gizmo. Returns the balance to use.</summary>
        private BalanceData ApplyIslandCollideSelection()
        {
            var bal = Balance;

            // Start from the config values each match (undoes any previous
            // scene override on the cached balance instance).
            if (BalanceConfigAsset != null)
            {
                bal.IslandCollideCx = BalanceConfigAsset.islandCollideCx;
                bal.IslandCollideCz = BalanceConfigAsset.islandCollideCz;
                bal.IslandCollideRx = BalanceConfigAsset.islandCollideRx;
                bal.IslandCollideRz = BalanceConfigAsset.islandCollideRz;
            }

            // Inspector sliders win (live-adjustable in the editor); the
            // legacy scene-object override only applies when they are off.
            if (Arena != null && Arena.useIslandColliderSliders)
            {
                Arena.ApplyIslandColliderSliders(bal);
            }
            else if (Arena != null && Arena.islandCollideArea != null)
            {
                var t = Arena.islandCollideArea;
                bal.IslandCollideRx = Mathf.Abs(t.lossyScale.x) * 50f;
                bal.IslandCollideRz = Mathf.Abs(t.lossyScale.z) * 50f;
                bal.IslandCollideCx = t.position.x * 100f;
                bal.IslandCollideCz = -t.position.z * 100f;
            }

            Arena?.SetIslandCollideForGizmo(bal);
            return bal;
        }

        /// <summary>Marks the player's locked (non-accessible) deployment
        /// pockets — enemy-side lanes whose flank ship/gunboat is still
        /// alive — with the 2-second transparent-red blink.</summary>
        private void ShowLockedPocketBlink(float attemptX, float attemptZ)
        {
            if (Arena == null || Sim == null)
                return;

            var bal = Sim.Bal;

            // Attempt was on the middle island (where no non-island troop may
            // be placed): blink the island itself.
            float ivx = (attemptX - bal.IslandCollideCx) / bal.IslandCollideRx;
            float ivz = (attemptZ - bal.IslandCollideCz) / bal.IslandCollideRz;
            if (ivx * ivx + ivz * ivz <= 1f)
            {
                Arena.ShowLockedAreaBlink(new System.Collections.Generic.List<Vector4>
                {
                    new Vector4(bal.IslandCollideCx, bal.IslandCollideCz,
                        bal.IslandCollideRx * 2f, bal.IslandCollideRz * 2f)
                });
                return;
            }
            bool leftLocked = !Sim.FlankDestroyed(Side.Enemy, true);
            bool rightLocked = !Sim.FlankDestroyed(Side.Enemy, false);
            if (!leftLocked && !rightLocked)
                leftLocked = rightLocked = true; // attempt fell outside even the unlocked extent

            float zFar = -bal.KingZ, zNear = bal.PlayerDeployMinZ;
            float cz = (zFar + zNear) * 0.5f;
            float dz = Mathf.Abs(zNear - zFar);

            var rects = new System.Collections.Generic.List<Vector4>();
            if (leftLocked) rects.Add(new Vector4(-225f, cz, 450f, dz));
            if (rightLocked) rects.Add(new Vector4(225f, cz, 450f, dz));

            Arena.ShowLockedAreaBlink(rects);
        }

        /// <summary>Turn the given side's King toward an HTML aim point.
        /// broadside=true turns the hull SIDE-ON to the aim (side cannons
        /// bearing, choosing the nearer side); fireFx adds a muzzle puff
        /// at EACH side cannon offset (matching the sim shell spawns).</summary>
        private void RotateKingToward(Side side, float hx, float hz, bool fireFx = false, bool broadside = false)
        {
            if (Sim == null) return;
            Entity king = null;
            foreach (var e in Sim.Entities)
                if (e.IsShip && e.Role == UnitRole.King && e.Side == side && e.Hp > 0f) { king = e; break; }
            if (king == null) return;
            if (!_views.TryGetValue(king.Id, out var kingView) || kingView == null) return;
            var aim = ArenaView.ToUnity(hx, hz);
            var kingPos = ArenaView.ToUnity(king.X, king.Z);
            if (broadside)
            {
                Vector3 toAim = aim - kingPos; toAim.y = 0f;
                if (toAim.sqrMagnitude > 0.0001f)
                {
                    float aimYaw = Mathf.Atan2(toAim.x, toAim.z) * Mathf.Rad2Deg;
                    float curYaw = kingView.transform.eulerAngles.y;
                    float cw = Mathf.DeltaAngle(curYaw, aimYaw + 90f);
                    float ccw = Mathf.DeltaAngle(curYaw, aimYaw - 90f);
                    kingView.FaceTowardYaw(Mathf.Abs(cw) <= Mathf.Abs(ccw) ? aimYaw + 90f : aimYaw - 90f);
                }
            }
            else
            {
                kingView.FaceToward(aim);
            }
            if (fireFx)
            {
                Vector3 dir = aim - kingPos; dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f) dir = kingView.transform.forward;
                dir.Normalize();
                var perp = new Vector3(-dir.z, 0f, dir.x);
                for (int k = -1; k <= 1; k++)
                    Arena?.SpawnMuzzlePuff(kingPos + perp * (0.55f * k) + Vector3.up * 0.45f);
            }
        }

        public bool TryDeploySelected(float x, float z)
        {
            if (Sim == null || SelectedSlot < 0)
                return false;

            bool ok = Sim.TryPlayHandSlot(
                SelectedSlot,
                x,
                z,
                out var fail
            );

            if (!ok)
            {
                if (fail == DeployFail.NotEnoughElixir)
                {
                    OnToast?.Invoke("Not enough Elixir!");
                }
                else if (fail == DeployFail.InvalidTerrain)
                {
                    var def = CardDatabase.Get(Sim.Hand[SelectedSlot]);

                    if (def.Terrain == Terrain.Island)
                    {
                        OnToast?.Invoke("Place on the Central Island!");
                    }
                    else
                    {
                        // Toast guidance plus blinking transparent-red mark
                        // over the non-accessible area (locked pocket, or the
                        // middle island when the attempt was on it).
                        OnToast?.Invoke("Deploy on valid zone!");
                        ShowLockedPocketBlink(x, z);
                    }
                }

                return false;
            }

            HandleEvents();
            SyncViews();

            SelectedSlot = -1;
            IsDragging = false;

            Arena?.HidePlacement();

            return true;
        }

        private void UpdatePlacementAndTap()
        {
            if (Sim == null || Sim.Over)
            {
                Arena?.HidePlacement();
                return;
            }

            var ptr = Pointer.current;

            if (ptr == null)
                return;

            bool overUi =
                EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject();

            if (!IsDragging &&
                SelectedSlot >= 0 &&
                ptr.press.wasPressedThisFrame &&
                !overUi)
            {
                if (TryScreenToHtml(
                    ptr.position.ReadValue(),
                    out float x,
                    out float z))
                {
                    TryDeploySelected(x, z);
                    return;
                }
            }

            if (SelectedSlot >= 0 &&
                Sim.Hand.Count > SelectedSlot)
            {
                if (TryScreenToHtml(
                    ptr.position.ReadValue(),
                    out float x,
                    out float z))
                {
                    var def = CardDatabase.Get(Sim.Hand[SelectedSlot]);

                    bool valid = Sim.IsValidPosition(
                        def,
                        x,
                        z,
                        Side.Player
                    );

                    float radius =
                        def.Terrain == Terrain.Spell
                            ? def.Radius
                            : 46f;

                    Arena?.ShowPlacement(
                        x,
                        z,
                        radius,
                        valid
                    );

                    // Broadside aim preview: the King's side cannons track the
                    // pointer aim point while the card is being aimed.
                    if (def.Id == "broadside_battery")
                        RotateKingToward(Side.Player, x, z, broadside: true);
                }
            }
            else
            {
                Arena?.HidePlacement();
            }
        }

        public void TogglePause()
        {
            Paused = !Paused;
        }

        public void ToggleSpeed()
        {
            Speed = Speed == 1 ? 2 : 1;
        }

        public void ToggleCamera()
        {
            CameraRigComp?.Toggle();
        }

        public string TerrainHintFor(int slot)
        {
            if (Sim == null ||
                slot < 0 ||
                slot >= Sim.Hand.Count)
                return "";

            var def = CardDatabase.Get(Sim.Hand[slot]);

            return def.Terrain == Terrain.Island
                ? "Tap/Drag on Central Island"
                : def.Terrain == Terrain.Spell
                    ? "Tap/Drag Anywhere"
                    : "Tap/Drag in Water Lanes";
        }
    }
}
