using System;
using System.Collections.Generic;
using PirateRoyale.Data;

namespace PirateRoyale.Core
{
    /// <summary>Deterministic seeded RNG (xorshift64*), no allocations.</summary>
    public class SeedRandom
    {
        private ulong _s;
        public SeedRandom(uint seed) { _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
        public ulong NextUInt64()
        {
            ulong x = _s; x ^= x >> 12; x ^= x << 25; x ^= x >> 27; _s = x;
            return x * 0x2545F4914F6CDD1DUL;
        }
        public double NextDouble() => (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
        public int NextInt(int maxExclusive) => maxExclusive <= 0 ? 0 : (int)(NextUInt64() % (ulong)maxExclusive);
        public float Range(float min, float max) => (float)(min + (max - min) * NextDouble());
    }

    public enum SimEventType { Spawn, Hit, Death, Deploy, SpellCast, ProjectileHit, ShipSunk, Capture, MatchEnd, Overtime, SuddenDeath, Ticker, Shot, Explosion }
    public enum MatchOutcome { None, Victory, Defeat }
    public enum DeployFail { None, MatchOver, InvalidTerrain, NotEnoughElixir, UnknownCard, BadSlot }

    public struct SimEvent
    {
        public SimEventType Type;
        public Side Side;
        public int EntityId;
        public string CardId;
        public float X, Z, Amount;
        public string Text;
        public bool Heavy; // screen-shake worthy
        /// <summary>Projectile impact overlapped a living water unit.</summary>
        public bool WaterImpact;
        public string AttackerCardId;
        public float Tx, Tz;
        public int ProjKindInt; // (int)ProjKind of the attacker, 0 = melee/instant
    }

    public class Entity
    {
        public int Id;
        public string CardId;
        public Side Side;
        public UnitRole Role;
        public Terrain TerrainType;
        public bool IsShip;          // arena tower ships only (HTML isShip)
        public float X, Z;
        public float Hp, MaxHp, Dmg, Range, Speed, AtkCd, Cd;
        public ProjKind Proj;
        public float Splash, Slow, Burn;   // Slow/Burn = status amounts carried by this unit's hits
        public bool DualShot, ShellArmor;
        public bool TargetsKingGunboats;
        /// <summary>Sea mine: stationary, detonates on enemy proximity
        /// (FuseT counts down from MineFuseDelay; -1 = armed/idle).</summary>
        public bool Mine;
        public float MuzzleOffset;
        public float FuseT = -1f;
        public bool Exploded;
        public float HealAura, LifeT, SlowT, BurnT, StunT;
        public string DeathSpawn;
        public bool Awarded;
        public bool HasAttacked;
        /// <summary>Whether this unit was inside the island hard ellipse at
        /// spawn/last tick. The push-out only ejects units that ENTER from
        /// outside; units spawned on the island may fight there.</summary>
        public bool InsideIsland;
        /// <summary>Persisted island pass side (+1/-1, 0 = unset): chosen on
        /// first entering the steering ellipse and kept until well clear,
        /// so the tangent direction never flip-flops tick to tick (that
        /// oscillation made obstructed ships flicker).</summary>
        public sbyte IslandSide;
        /// <summary>Dolphin Rider is airborne while clearing a mine or allied troop.</summary>
        public float JumpT, JumpDuration, JumpCooldown;
        public int JumpObstacleId;
        public bool IsJumping => JumpT > 0f;
        public bool Alive => Hp > 0f;
    }

    public enum SpellProjKind { Unit, Keg, Anchor, KrakenTentacle }
    public class Projectile
    {
        public Side Side;
        public SpellProjKind SpellKind;
        public ProjKind Kind;
        public float X, Z, Tx, Tz, Y, Spd, Dmg, Radius, Stun, Burn, Slow, Pull, FallT;
        public float Cx, Cz; // spell centre (kraken pull target)
        public string ColorKey;
    }

    public class WaveSpell
    {
        public Side Side;
        public float Z, Dir, Dmg, Kb, Slow, Life, Speed;
        public readonly HashSet<int> HitIds = new HashSet<int>();
    }

    /// <summary>
    /// Plain C# match simulation ported from the HTML stepMatch/deploy logic.
    /// Coordinates are HTML units (x 900, z 1400, player +z). Tick is fixed 1/60 via Tick().
    /// Events accumulate in <see cref="Events"/> and are cleared at the start of the next Step;
    /// consumers should drain (process + Clear) after each step.
    /// </summary>
    public class MatchSim
    {
        public const float TickDt = 1f / 60f;
        public readonly BalanceData Bal;
        public readonly MatchMode Mode;
        public readonly AiTierData Ai;
        public readonly SeedRandom Rng;

        public float TimeRemaining;
        public bool Over, Overtime, SuddenDeath;
        public MatchOutcome Outcome;
        public string EndReason;
        public float PlayerElixir, EnemyElixir;
        public float BeaconProg;               // -100..100, player positive
        public Side? BeaconOwner;              // null = neutral
        public float BeaconHoldPlayer, BeaconHoldEnemy;
        public readonly List<Entity> Entities = new List<Entity>();
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        public readonly List<WaveSpell> Waves = new List<WaveSpell>();
        public readonly List<string> Hand = new List<string>();
        public readonly List<string> Queue = new List<string>();
        public readonly List<string> EnemyDeck = new List<string>();
        public readonly List<SimEvent> Events = new List<SimEvent>();
        public readonly List<string> Ticker = new List<string>();
        public float EnemyAiCd;
        public int DeployedCount, ElixirSpent;
        public float DmgDealt;
        public int ShipsSunk;                  // enemy arena ships sunk by player
        public float Elapsed;

        private readonly Dictionary<string, int> _playerLevels;
        private int _nextId = 1;

        public MatchSim(BalanceData bal, string[] playerDeck, string[] enemyDeck, uint seed,
            MatchMode mode, AiTierId aiTier, IReadOnlyDictionary<string, int> playerLevels = null)
        {
            Bal = bal ?? BalanceData.Default;
            Mode = mode;
            Ai = AiTierData.Of(aiTier, Bal);
            Rng = new SeedRandom(seed);
            _playerLevels = playerLevels != null ? new Dictionary<string, int>(playerLevels) : new Dictionary<string, int>();
            TimeRemaining = Bal.MatchDuration;
            PlayerElixir = Bal.StartElixir;
            EnemyElixir = Bal.StartElixir;
            EnemyAiCd = Ai.FirstDelay;
            Elapsed = 0f;

            var deck = (playerDeck != null && playerDeck.Length >= 4) ? playerDeck : CardDatabase.DefaultDeck;
            for (int i = 0; i < deck.Length && i < 4; i++) Hand.Add(deck[i]);
            for (int i = 4; i < deck.Length; i++) Queue.Add(deck[i]);

            if (enemyDeck != null && enemyDeck.Length == 8) EnemyDeck.AddRange(enemyDeck);
            else
            {
                var ids = new List<string>();
                foreach (var c in CardDatabase.All) ids.Add(c.Id);
                for (int i = ids.Count - 1; i > 0; i--) { int j = Rng.NextInt(i + 1); (ids[i], ids[j]) = (ids[j], ids[i]); }
                for (int i = 0; i < 8; i++) EnemyDeck.Add(ids[i]);
            }

            AddArenaShips();
            AddTicker("Battle started! Drag or tap a card to deploy.");
        }

        private void AddArenaShips()
        {
            var b = Bal;
            AddShip(Side.Player, UnitRole.King, 0f, b.KingZ, b.PlayerKingHp, b.PlayerKingDmg, b.PlayerKingRange, b.PlayerKingCd);
            AddShip(Side.Enemy, UnitRole.King, 0f, -b.KingZ, b.EnemyKingHp, b.EnemyKingDmg, b.EnemyKingRange, b.EnemyKingCd);
            if (b.UseSideboatsAsFlanks)
            {
                // Small gunboats lashed beside each king hull (port + starboard),
                // instead of two more full-size ships in the lanes. Role stays
                // Flank so crowns/win logic are unchanged; CardId selects the
                // sideboat view/template (BattleController gunboat slots).
                float pz = b.KingZ - b.SideboatForwardOffset;   // toward arena centre
                float ez = -b.KingZ + b.SideboatForwardOffset;
                AddShip(Side.Player, UnitRole.Flank, -b.SideboatOffsetX, pz, b.PlayerSideboatHp, b.PlayerSideboatDmg, b.PlayerSideboatRange, b.PlayerSideboatCd, "sideboat");
                AddShip(Side.Player, UnitRole.Flank, b.SideboatOffsetX, pz, b.PlayerSideboatHp, b.PlayerSideboatDmg, b.PlayerSideboatRange, b.PlayerSideboatCd, "sideboat");
                AddShip(Side.Enemy, UnitRole.Flank, -b.SideboatOffsetX, ez, b.EnemySideboatHp, b.EnemySideboatDmg, b.EnemySideboatRange, b.EnemySideboatCd, "sideboat");
                AddShip(Side.Enemy, UnitRole.Flank, b.SideboatOffsetX, ez, b.EnemySideboatHp, b.EnemySideboatDmg, b.EnemySideboatRange, b.EnemySideboatCd, "sideboat");
            }
            else
            {
                AddShip(Side.Player, UnitRole.Flank, -b.FlankX, b.FlankZ, b.PlayerFlankHp, b.PlayerFlankDmg, b.PlayerFlankRange, b.PlayerFlankCd);
                AddShip(Side.Player, UnitRole.Flank, b.FlankX, b.FlankZ, b.PlayerFlankHp, b.PlayerFlankDmg, b.PlayerFlankRange, b.PlayerFlankCd);
                AddShip(Side.Enemy, UnitRole.Flank, -b.FlankX, -b.FlankZ, b.EnemyFlankHp, b.EnemyFlankDmg, b.EnemyFlankRange, b.EnemyFlankCd);
                AddShip(Side.Enemy, UnitRole.Flank, b.FlankX, -b.FlankZ, b.EnemyFlankHp, b.EnemyFlankDmg, b.EnemyFlankRange, b.EnemyFlankCd);
            }
        }

        private void AddShip(Side side, UnitRole role, float x, float z, float hp, float dmg, float range, float cd, string cardId = null)
        {
            Entities.Add(new Entity
            {
                Id = _nextId++, CardId = cardId ?? (role == UnitRole.King ? "king_ship" : "flank_ship"), Side = side, Role = role,
                TerrainType = Terrain.Water, IsShip = true, X = x, Z = z, Hp = hp, MaxHp = hp, Dmg = dmg,
                Range = range, Speed = 0f, AtkCd = cd, Cd = 0f, LifeT = 9999f
            });
        }

        public string NextCardId => Queue.Count > 0 ? Queue[0] : (Hand.Count > 0 ? Hand[0] : null);
        public int Crowns(Side side)
        {
            int n = 0;
            foreach (var e in Entities) if (e.IsShip && e.Side == side && e.Hp <= 0f) n++;
            return n;
        }
        public int PlayerCrowns => Crowns(Side.Enemy);
        public int EnemyCrowns => Crowns(Side.Player);

        private void AddTicker(string msg)
        {
            Ticker.Insert(0, msg);
            if (Ticker.Count > 2) Ticker.RemoveRange(2, Ticker.Count - 2);
            Events.Add(new SimEvent { Type = SimEventType.Ticker, Text = msg });
        }

        private void Emit(SimEventType t, Side side, int id = 0, string card = null, float x = 0f, float z = 0f, float amount = 0f, string text = null, bool heavy = false)
        {
            Events.Add(new SimEvent { Type = t, Side = side, EntityId = id, CardId = card, X = x, Z = z, Amount = amount, Text = text, Heavy = heavy });
        }

        // ---------------- deployment ----------------
        /// <summary>Has <paramref name="owner"/>'s flank ship/gunboat on the
        /// given world lane (left = x&lt;0, right = x&gt;0) been destroyed?
        /// Dead ships stay in <see cref="Entities"/> with Hp&lt;=0.</summary>
        public bool FlankDestroyed(Side owner, bool leftLane)
        {
            foreach (var e in Entities)
            {
                if (e.Role != UnitRole.Flank || e.Side != owner || e.Hp > 0f) continue;
                if (leftLane ? e.X < 0f : e.X > 0f) return true;
            }
            return false;
        }

        /// <summary>Clash-Royale-style deploy pocket: beyond the middle line
        /// a side may deploy on a lane whose enemy flank ship/gunboat has
        /// been destroyed (that lane only, up to the enemy king line). With
        /// both enemy flanks destroyed both lanes are open (whole area).</summary>
        private bool DeployUnlocked(float x, float z, Side side)
        {
            Side foe = side == Side.Player ? Side.Enemy : Side.Player;
            if (side == Side.Player)
            {
                if (z < -Bal.KingZ) return false;
                return (x <= 0f && FlankDestroyed(foe, true)) ||
                       (x >= 0f && FlankDestroyed(foe, false));
            }
            if (z > Bal.KingZ) return false;
            return (x <= 0f && FlankDestroyed(foe, true)) ||
                   (x >= 0f && FlankDestroyed(foe, false));
        }

        public bool IsValidPosition(CardData def, float x, float z, Side side)
        {
            if (def == null) return false;
            if (def.Terrain == Terrain.Spell) return true;
            if (side == Side.Player && z < Bal.PlayerDeployMinZ && !DeployUnlocked(x, z, side)) return false;
            if (side == Side.Enemy && z > Bal.EnemyDeployMaxZ && !DeployUnlocked(x, z, side)) return false;

            if (def.Terrain == Terrain.Island)
            {
                float v = (x / Bal.IslandDeployRx) * (x / Bal.IslandDeployRx) + (z / Bal.IslandDeployRz) * (z / Bal.IslandDeployRz);
                if (Math.Sqrt(v) > Bal.IslandDeployRadius) return false;
            }

            // Every unit this card would spawn (centre + group offsets,
            // clamped as in SpawnUnits). Non-island troops may not spawn
            // inside the body-expanded island collide ellipse — the whole
            // hull/body must stay clear of the island mesh, not just the
            // deployment centre (group members included).
            int count = Math.Max(1, def.Count);
            float candR = PlacementRadius(def);
            for (int i = 0; i < count; i++)
            {
                float ox = count > 1 ? (i - (count - 1) / 2f) * Bal.GroupOffsetX : 0f;
                float oz = count > 1 ? (i % 2 == 0 ? -Bal.GroupOffsetAltZ : Bal.GroupOffsetAltZ) : 0f;
                float cx = Clamp(x + ox, -Bal.DeployBoundX, Bal.DeployBoundX);
                float cz = Clamp(z + oz, -Bal.DeployBoundZ, Bal.DeployBoundZ);
                if (def.Terrain != Terrain.Island && InsideIslandEllipse(cx, cz, candR))
                    return false;
                foreach (var e in Entities)
                {
                    if (e.Hp <= 0f) continue;
                    float rr = candR + EntityPlaceRadius(e);
                    float dx = e.X - cx, dz = e.Z - cz;
                    if (dx * dx + dz * dz < rr * rr) return false;
                }
            }
            return true;
        }

        public bool TryDeploy(Side side, string cardId, float x, float z, int handSlot, out DeployFail fail)
        {
            fail = DeployFail.None;
            if (Over) { fail = DeployFail.MatchOver; return false; }
            if (!CardDatabase.Has(cardId)) { fail = DeployFail.UnknownCard; return false; }
            var def = CardDatabase.Get(cardId);
            if (!IsValidPosition(def, x, z, side)) { fail = DeployFail.InvalidTerrain; return false; }

            int lv = side == Side.Player ? (_playerLevels.TryGetValue(cardId, out var l) ? l : 1) : 1;
            float scale = CardDatabase.LevelScale(lv, Bal);

            if (side == Side.Player)
            {
                if (handSlot >= Hand.Count) { fail = DeployFail.BadSlot; return false; }
                if (PlayerElixir < def.Cost) { fail = DeployFail.NotEnoughElixir; return false; }
                PlayerElixir -= def.Cost;
                DeployedCount++; ElixirSpent += def.Cost;
                if (handSlot >= 0)
                {
                    Queue.Add(Hand[handSlot]);
                    Hand[handSlot] = Queue[0];
                    Queue.RemoveAt(0);
                }
            }
            else
            {
                if (EnemyElixir < def.Cost) { fail = DeployFail.NotEnoughElixir; return false; }
                EnemyElixir -= def.Cost;
            }

            Emit(SimEventType.Deploy, side, 0, cardId, x, z, def.Cost);

            if (def.Terrain == Terrain.Spell)
            {
                CastSpell(def, x, z, side, scale);
            }
            else
            {
                SpawnUnits(def, x, z, side, lv);
            }
            if (side == Side.Player) AddTicker($"You deployed {def.Name}");
            return true;
        }

        public bool TryPlayHandSlot(int slot, float x, float z, out DeployFail fail)
        {
            if (slot < 0 || slot >= Hand.Count) { fail = DeployFail.BadSlot; return false; }
            return TryDeploy(Side.Player, Hand[slot], x, z, slot, out fail);
        }

        private void SpawnUnits(CardData def, float x, float z, Side side, int lv)
        {
            float scale = CardDatabase.LevelScale(lv, Bal);
            int count = Math.Max(1, def.Count);
            for (int i = 0; i < count; i++)
            {
                float ox = count > 1 ? (i - (count - 1) / 2f) * Bal.GroupOffsetX : 0f;
                float oz = count > 1 ? (i % 2 == 0 ? -Bal.GroupOffsetAltZ : Bal.GroupOffsetAltZ) : 0f;
                var e = new Entity
                {
                    Id = _nextId++, CardId = def.Id, Side = side, Role = def.Role, TerrainType = def.Terrain,
                    IsShip = false,
                    X = Clamp(x + ox, -Bal.DeployBoundX, Bal.DeployBoundX),
                    Z = Clamp(z + oz, -Bal.DeployBoundZ, Bal.DeployBoundZ),
                    Hp = (float)Math.Round(def.Hp * scale), MaxHp = (float)Math.Round(def.Hp * scale),
                    Dmg = (float)Math.Round(def.Dmg * scale), Range = def.Range, Speed = def.Speed,
                    AtkCd = def.AtkCd, Cd = Bal.FirstAttackDelay, Proj = def.Proj, Splash = def.Splash,
                    Slow = def.Slow, Burn = def.Burn, DualShot = def.DualShot, ShellArmor = def.ShellArmor, TargetsKingGunboats = def.TargetsKingGunboats, Mine = def.Mine, MuzzleOffset = def.MuzzleOffset, HealAura = def.HealAura,
                    LifeT = def.LifeT > 0f ? def.LifeT : 9999f, DeathSpawn = def.DeathSpawn
                };

                // Spawned-on-island units are exempt from the island push-out.
                {
                    float exx = (e.X - Bal.IslandCollideCx) / Bal.IslandCollideRx;
                    float ezz = (e.Z - Bal.IslandCollideCz) / Bal.IslandCollideRz;
                    e.InsideIsland = exx * exx + ezz * ezz < 1f;
                }
                Entities.Add(e);
                Emit(SimEventType.Spawn, side, e.Id, def.Id, e.X, e.Z);
            }
        }

        private void CastSpell(CardData def, float x, float z, Side side, float scale)
        {
            float dmg = (float)Math.Round(def.Dmg * scale);
            Emit(SimEventType.SpellCast, side, 0, def.Id, x, z, dmg, null, def.Id == "iron_anchor");
            if (def.Id == "tidal_wave")
            {
                Waves.Add(new WaveSpell
                {
                    Side = side, Z = side == Side.Player ? Bal.KingZ - 120f : -(Bal.KingZ - 120f), Dir = side == Side.Player ? -1f : 1f,
                    Dmg = dmg, Kb = def.Kb > 0f ? def.Kb : 65f, Slow = def.Slow > 0f ? def.Slow : 0.45f,
                    Speed = Bal.TidalSpeed, Life = Bal.FixTidalWaveFullArena ? Bal.TidalLifeFullArena : Bal.TidalLifeOriginal
                });
            }
            else if (def.Id == "broadside_battery")
            {
                // Broadside Battery spell: ONLY the casting side's King
                // fires — three shells (left side cannon, bow/centre,
                // right side cannon; offsets perpendicular to the aim
                // line) converge on the tapped aim point, splitting the
                // total damage. Gunboats/towers do not participate.
                Entity king = null;
                foreach (var e in Entities)
                    if (e.IsShip && e.Role == UnitRole.King && e.Side == side && e.Hp > 0f) { king = e; break; }
                if (king == null)
                {
                    Projectiles.Add(new Projectile
                    {
                        Side = side, SpellKind = SpellProjKind.Unit, Kind = ProjKind.Cannon,
                        X = x, Z = z, Tx = x, Tz = z, Y = 210f, Spd = Bal.ProjectileSpeed * 1.35f,
                        Dmg = dmg, Radius = def.Radius, ColorKey = "cannon"
                    });
                }
                else
                {
                    float dx = x - king.X, dz = z - king.Z;
                    float len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (len < 0.001f) { dx = 0f; dz = side == Side.Player ? -1f : 1f; len = 1f; }
                    float px = -dz / len, pz = dx / len; // perpendicular (side-cannon offsets)
                    for (int k = -1; k <= 1; k++)
                    {
                        Projectiles.Add(new Projectile
                        {
                            Side = side, SpellKind = SpellProjKind.Unit, Kind = ProjKind.Cannon,
                            X = king.X + px * 55f * k, Z = king.Z + pz * 55f * k,
                            Tx = x, Tz = z, Y = 210f, Spd = Bal.ProjectileSpeed * 1.35f,
                            Dmg = (float)Math.Round(dmg / 3f), Radius = def.Radius, ColorKey = "fireball"
                        });
                    }
                }
            }
            else
            {
                // Iron Anchor (the only falling-object spell left).
                Projectiles.Add(new Projectile
                {
                    Side = side, SpellKind = SpellProjKind.Anchor,
                    Kind = ProjKind.Cannon, X = x, Z = z, Tx = x, Tz = z, Y = 210f, Spd = 540f, Dmg = dmg,
                    Radius = def.Radius > 0f ? def.Radius : 95f, Stun = def.Stun, Burn = def.Burn,
                    FallT = Bal.FixSpellFallDelay ? Bal.SpellFallDelay : 0f,
                    ColorKey = "anchor"
                });
            }
        }

        /// <summary>Aim point for an AI-cast Broadside Battery: the densest
        /// opposing cluster (ships and troops both count — every shell
        /// splashes over the card radius at the aim point), tie-broken to
        /// the cluster nearest the caster's King, with the aim led by the
        /// target's travel during shell flight so moving troops are hit
        /// where they will be, not where they were. The old fixed lane
        /// point (AiSpellZ) routinely missed both: it sits ~185 units
        /// short of the player gunboats and only crosses moving troops
        /// by chance.</summary>
        private bool PickAiBroadsideAim(Side caster, out float ax, out float az)
        {
            ax = 0f; az = 0f;
            float radius = CardDatabase.Get("broadside_battery").Radius;
            Side foe = caster == Side.Player ? Side.Enemy : Side.Player;
            Entity king = null;
            foreach (var e in Entities)
                if (e.IsShip && e.Role == UnitRole.King && e.Side == caster && e.Hp > 0f) { king = e; break; }

            Entity best = null; int bestScore = -1; float bestKingDist = float.MaxValue;
            foreach (var cand in Entities)
            {
                if (cand.Side != foe || cand.Hp <= 0f) continue;
                int score = 0;
                foreach (var o in Entities)
                {
                    if (o.Side != foe || o.Hp <= 0f) continue;
                    if (Dist(o.X, o.Z, cand.X, cand.Z) <= radius) score++;
                }
                float kingDist = king != null ? Dist(king.X, king.Z, cand.X, cand.Z) : cand.Z;
                if (score > bestScore || (score == bestScore && kingDist < bestKingDist))
                {
                    bestScore = score; bestKingDist = kingDist; best = cand;
                }
            }
            if (best == null) return false;

            ax = best.X; az = best.Z;
            // Lead the target: shells fly from the caster's King at 1.35x
            // projectile speed; troops advance along z toward the caster.
            if (king != null && !best.IsShip && best.Speed > 0f)
            {
                float travel = Dist(king.X, king.Z, best.X, best.Z) / (Bal.ProjectileSpeed * 1.35f);
                float dirZ = best.Side == Side.Player ? -1f : 1f;
                az = Clamp(best.Z + dirZ * best.Speed * travel, -Bal.DeployBoundZ - 120f, Bal.DeployBoundZ + 120f);
            }
            return true;
        }

        /// <summary>One AI decision for the enemy side (HTML behaviour).</summary>
        public bool AiThinkEnemy()
        {
            if (Over || EnemyDeck.Count == 0) return false;
            string cid = EnemyDeck[Rng.NextInt(EnemyDeck.Count)];
            var def = CardDatabase.Get(cid);
            if (EnemyElixir < def.Cost) return false;
            // Broadside Battery is aimed like a player's tap: at a real
            // ship/troop cluster, led for shell travel — not a fixed lane.
            if (cid == "broadside_battery" && PickAiBroadsideAim(Side.Enemy, out float bx, out float bz))
                return TryDeploy(Side.Enemy, cid, bx, bz, -1, out _);
            float laneX = Rng.NextDouble() < 0.5 ? -Bal.LaneX : Bal.LaneX;
            float z = def.Terrain == Terrain.Island ? Bal.AiIslandZ : (def.Terrain == Terrain.Spell ? Bal.AiSpellZ : Bal.AiDeployZ);
            float x = def.Terrain == Terrain.Island ? Rng.Range(-Bal.AiLaneJitter, Bal.AiLaneJitter) : laneX + Rng.Range(-Bal.AiLaneJitter, Bal.AiLaneJitter);
            return TryDeploy(Side.Enemy, cid, x, z, -1, out _);
        }

        /// <summary>AI driver for the player side (AI-vs-AI tests / attract mode). Mirrors enemy AI placement.</summary>
        public bool AiThinkPlayer()
        {
            if (Over || Hand.Count == 0) return false;
            int slot = Rng.NextInt(Hand.Count);
            var def = CardDatabase.Get(Hand[slot]);
            if (PlayerElixir < def.Cost) return false;
            if (Hand[slot] == "broadside_battery" && PickAiBroadsideAim(Side.Player, out float bx, out float bz))
                return TryPlayHandSlot(slot, bx, bz, out _);
            float laneX = Rng.NextDouble() < 0.5 ? -Bal.LaneX : Bal.LaneX;
            float z = def.Terrain == Terrain.Island ? Bal.AiIslandZ : (def.Terrain == Terrain.Spell ? -Bal.AiSpellZ : -Bal.AiDeployZ);
            float x = def.Terrain == Terrain.Island ? Rng.Range(-Bal.AiLaneJitter, Bal.AiLaneJitter) : laneX + Rng.Range(-Bal.AiLaneJitter, Bal.AiLaneJitter);
            return TryPlayHandSlot(slot, x, z, out _);
        }

        // ---------------- damage ----------------
        public void ApplyDamage(Side attackerSide, Entity target, float dmg, float stun = 0f, float burn = 0f, float slow = 0f, float kb = 0f)
        {
            if (target == null || target.Hp <= 0f) return;
            float final = dmg;
            if (Bal.ShellArmorEnabled && target.ShellArmor) final *= (1f - Bal.ShellArmorReduction);
            if (target.Role == UnitRole.Tank && stun > 0f) final *= Bal.TankStunDamageFactor;
            target.Hp -= final;
            if (attackerSide == Side.Player) DmgDealt += final;
            if (slow > 0f) target.SlowT = Math.Max(target.SlowT, Bal.SlowDuration);
            if (burn > 0f) target.BurnT = Math.Max(target.BurnT, burn);
            if (stun > 0f && !target.IsShip) target.StunT = Math.Max(target.StunT, stun);
            if (kb != 0f && !target.IsShip) target.Z += (attackerSide == Side.Player ? -1f : 1f) * kb;
            Emit(SimEventType.Hit, attackerSide, target.Id, target.CardId, target.X, target.Z, final);
        }

        public void FinishMatch(MatchOutcome outcome, string reason)
        {
            if (Over) return;
            Over = true; Outcome = outcome; EndReason = reason;
            Emit(SimEventType.MatchEnd, outcome == MatchOutcome.Victory ? Side.Player : Side.Enemy, 0, null, 0f, 0f, 0f, reason, true);
        }

        public void Tick() => Step(TickDt);

        public void Step(float dt)
        {
            Events.Clear();
            if (Over) return;
            Elapsed += dt;
            TimeRemaining -= dt;

            if (TimeRemaining <= 60f && !Overtime && !SuddenDeath)
            {
                Overtime = true;
                Emit(SimEventType.Overtime, Side.Player, 0, null, 0f, 0f, 0f, "Double Elixir Overtime!");
            }
            if (TimeRemaining <= 0f)
            {
                int pC = PlayerCrowns, eC = EnemyCrowns;
                if (pC != eC) { FinishMatch(pC > eC ? MatchOutcome.Victory : MatchOutcome.Defeat, "Time"); return; }
                if (!SuddenDeath)
                {
                    SuddenDeath = true; Overtime = true; TimeRemaining = Bal.SuddenDeathDuration;
                    Emit(SimEventType.SuddenDeath, Side.Player, 0, null, 0f, 0f, 0f, "Sudden Death!");
                }
                else { FinishMatch(MatchOutcome.Defeat, "SuddenDeathTie"); return; }
            }

            float beaconBonus = (Bal.BeaconSiegeEnabled && Mode == MatchMode.BeaconSiege) ? Bal.BeaconSiegeBonusElixir : Bal.BeaconBonusElixir;
            float pRate = (Overtime ? Bal.PlayerOvertimeRegen : Bal.PlayerRegen) + (BeaconOwner == Side.Player ? beaconBonus : 0f);
            PlayerElixir = Math.Min(Bal.MaxElixir, PlayerElixir + dt * pRate);
            float aiRate = Ai.Regen * (Overtime ? Bal.AiOvertimeMultiplier : 1f);
            if (Bal.BeaconBonusAppliesToAi && BeaconOwner == Side.Enemy) aiRate += beaconBonus;
            EnemyElixir = Math.Min(Bal.MaxElixir, EnemyElixir + dt * aiRate);

            EnemyAiCd -= dt;
            if (EnemyAiCd <= 0f) { EnemyAiCd = Ai.ThinkInterval; AiThinkEnemy(); }

            UpdateBeacon(dt);
            if (Over) return;

            UpdateEntities(dt);
            SeparateUnits();
            EnforceIslandCollision(dt);
            HandleDeaths();
            if (Over) return;
            UpdateProjectiles(dt);
            UpdateWaves(dt);
        }

        private void UpdateBeacon(float dt)
        {
            int pPres = 0, ePres = 0;
            foreach (var e in Entities)
            {
                if (e.Hp <= 0f || e.IsShip || e.Mine) continue;
                float v = (e.X / Bal.BeaconCountRx) * (e.X / Bal.BeaconCountRx) + (e.Z / Bal.BeaconCountRz) * (e.Z / Bal.BeaconCountRz);
                if (Math.Sqrt(v) <= Bal.BeaconCountRadius) { if (e.Side == Side.Player) pPres++; else ePres++; }
            }
            if (pPres > ePres) BeaconProg = Math.Min(100f, BeaconProg + dt * Bal.BeaconProgressRate);
            else if (ePres > pPres) BeaconProg = Math.Max(-100f, BeaconProg - dt * Bal.BeaconProgressRate);

            if (BeaconProg >= Bal.BeaconCaptureThreshold && BeaconOwner != Side.Player)
            {
                BeaconOwner = Side.Player; Emit(SimEventType.Capture, Side.Player, 0, null, 0f, 0f, 0f, "You captured the Island Beacon!");
                AddTicker("You captured the Island Beacon!");
            }
            if (BeaconProg <= -Bal.BeaconCaptureThreshold && BeaconOwner != Side.Enemy)
            {
                BeaconOwner = Side.Enemy; Emit(SimEventType.Capture, Side.Enemy, 0, null, 0f, 0f, 0f, "Enemy captured the Island Beacon!");
                AddTicker("Enemy captured the Island Beacon!");
            }

            if (Bal.BeaconSiegeEnabled && Mode == MatchMode.BeaconSiege)
            {
                if (BeaconOwner == Side.Player)
                {
                    BeaconHoldPlayer += dt;
                    if (BeaconHoldPlayer >= Bal.BeaconSiegeHoldSeconds) FinishMatch(MatchOutcome.Victory, "BeaconSiege");
                }
                else if (BeaconOwner == Side.Enemy)
                {
                    BeaconHoldEnemy += dt;
                    if (BeaconHoldEnemy >= Bal.BeaconSiegeHoldSeconds) FinishMatch(MatchOutcome.Defeat, "BeaconSiege");
                }
            }
        }

        /// <summary>Ground/water units steer around the middle island; air
        /// units fly over it, island units belong on it, and a unit chasing
        /// a target that sits on the island (a deployed building) is allowed
        /// to approach that target.</summary>
        private bool AvoidsIsland(Entity e, Entity target)
        {
            if (e.TerrainType == Terrain.Air || e.TerrainType == Terrain.Island) return false;
            if (target != null && target.TerrainType == Terrain.Island) return false;
            return true;
        }

        /// <summary>Range at which <paramref name="e"/> may attack
        /// <paramref name="target"/>. Normally the card range. Exception:
        /// the Shark Dragon throws jelly at island troops, and island
        /// push-out holds it at the body-expanded collide boundary — from
        /// there the farthest island target is the long collide radius +
        /// body radius away, so its jelly range against island targets is
        /// extended to exactly that (derived from the active island
        /// ellipse, so editor slider changes keep it correct). Without
        /// this the dragon orbited the boundary forever, never reaching
        /// bite range of anything on the island.</summary>
        private float EffectiveAttackRange(Entity e, Entity target)
        {
            if (target == null) return e.Range;

            // Island-boundary exceptions: island push-out holds water units
            // at the body-expanded collide boundary, far outside card range
            // of anything standing on the island, so jelly/fire-breath range
            // against island targets extends to exactly that boundary
            // distance (derived from the active island ellipse).
            if (target.TerrainType == Terrain.Island &&
                (e.CardId == "dragon_turtle" || e.CardId == "shark_dragon"))
            {
                float islandRange = e.CardId == "dragon_turtle"
                    ? Bal.IslandCollideRx + CollisionRadius(e)
                    : Bal.IslandCollideRx + BodyRadius(e);
                return Math.Max(e.Range, islandRange);
            }

            // Separation-aware reach, symmetric for attacker and defender:
            // separation holds a pair at SeparationDistance centres apart
            // (touching, never overlapping), so a card range shorter than
            // that distance could NEVER land a hit — melee troops bounced
            // off the Megalodon/Dolphin/Dragon Turtle hulls forever without
            // attacking them, while those units' own bites had hand-tuned
            // extensions. Every unit may therefore attack at least at the
            // touching distance (+2 slack so a separation-held pair is
            // reliably in range).
            float sep = SeparationDistance(e, target);
            if (sep > 0f)
                return Math.Max(e.Range, sep + 2f);

            return e.Range;
        }

        /// <summary>Large-bodied units whose rendered hull/nose envelope (not
        /// the shared troop body circle) defines touching distance against
        /// anything: Megalodon snout, Dragon Turtle shell+head, Dolphin
        /// nose-to-tail. Pairs involving one use visual half-extent sums in
        /// separation, including against arena ships.</summary>
        private static bool IsHullUnit(Entity e) =>
            e.CardId == "megalodon" || e.CardId == "dragon_turtle" || e.CardId == "dolphin_rider";

        /// <summary>Centre distance at which two units touch (meshes just
        /// meet, no overlap, no gap) under separation, or 0 when the pair
        /// has no separation (air vs surface units, arena-ship pairs with
        /// no hull unit). Mirrors <see cref="SeparateUnits"/> exactly so
        /// attack reach and mine fuses can key off the same distance.</summary>
        private float SeparationDistance(Entity a, Entity b)
        {
            if ((a.TerrainType == Terrain.Air) != (b.TerrainType == Terrain.Air)) return 0f;
            if (IsHullUnit(a) || IsHullUnit(b))
                return VisualHalfRadius(a) + VisualHalfRadius(b);
            if (a.IsShip || b.IsShip) return 0f;
            return CollisionRadius(a) + CollisionRadius(b);
        }

        /// <summary>Nearest living enemy (other than <paramref name="exclude"/>)
        /// standing in the dragon's midway: within engagement corridor of
        /// the segment e → (destX,destZ), ahead of e (projection in (0,1)).
        /// Corridor half-width is the dragon's effective attack range vs
        /// that enemy plus the enemy's body radius — enemies just beside
        /// the path line count, distant bystanders do not.</summary>
        private Entity FindMidwayBlocker(Entity e, float destX, float destZ, Entity exclude)
        {
            float dx = destX - e.X, dz = destZ - e.Z;
            float len2 = dx * dx + dz * dz;
            if (len2 < 1f) return null;

            Entity bestEnt = null; float bestD = float.MaxValue;
            foreach (var other in Entities)
            {
                if (other.Side == e.Side || other.Hp <= 0f || other == exclude) continue;
                float px = other.X - e.X, pz = other.Z - e.Z;
                float t = (px * dx + pz * dz) / len2;
                if (t <= 0.02f || t >= 0.98f) continue;
                float perp = Dist(other.X, other.Z, e.X + dx * t, e.Z + dz * t);
                if (perp > EffectiveAttackRange(e, other) + BodyRadius(other)) continue;
                float d = Dist(other.X, other.Z, e.X, e.Z);
                if (d < bestD) { bestD = d; bestEnt = other; }
            }
            return bestEnt;
        }

        /// <summary>True when point (x,z) lies inside the island collide
        /// ellipse expanded by extraR on both radii. Passing a unit's body
        /// radius keeps the whole hull/body clear of the island mesh —
        /// testing only the centre let large troops overlap the mesh while
        /// their centre sat outside the ellipse.</summary>
        private bool InsideIslandEllipse(float x, float z, float extraR)
        {
            float rx = Bal.IslandCollideRx + extraR, rz = Bal.IslandCollideRz + extraR;
            if (rx <= 0f || rz <= 0f) return false;
            float ex = (x - Bal.IslandCollideCx) / rx;
            float ez = (z - Bal.IslandCollideCz) / rz;
            return ex * ex + ez * ez < 1f;
        }

        /// <summary>Nearest living enemy island-terrain entity (a building
        /// deployed on the island), or null.</summary>
        private Entity NearestIslandEnemy(Entity e)
        {
            Entity bestEnt = null; float best = float.MaxValue;
            foreach (var o in Entities)
            {
                if (o.Side == e.Side || o.Hp <= 0f || o.TerrainType != Terrain.Island) continue;
                float d = Dist(o.X, o.Z, e.X, e.Z);
                if (d < best) { best = d; bestEnt = o; }
            }
            return bestEnt;
        }

        /// <summary>Final island guarantee, run after movement AND unit
        /// separation (knockback, kraken pull and separation pushes can all
        /// shove a unit into the mesh between movement steps). Any
        /// water/ground unit inside the body-expanded collide ellipse is
        /// put back on its boundary — unless it spawned on the island
        /// (InsideIsland) or it can already reach an island building from
        /// here (it shoots over the mesh edge instead of sailing through
        /// it). Chasing a far-side island building slides the unit along
        /// the boundary toward the building's side.</summary>
        private void EnforceIslandCollision(float dt)
        {
            foreach (var e in Entities)
            {
                if (e.Hp <= 0f || e.IsShip) continue;
                if (e.TerrainType == Terrain.Air || e.TerrainType == Terrain.Island) continue;
                if (e.InsideIsland) continue;

                float bodyR = e.CardId == "dragon_turtle" ? CollisionRadius(e) : BodyRadius(e);
                if (!InsideIslandEllipse(e.X, e.Z, bodyR)) continue;

                var islandTarget = NearestIslandEnemy(e);
                if (islandTarget != null &&
                    Dist(islandTarget.X, islandTarget.Z, e.X, e.Z) <= EffectiveAttackRange(e, islandTarget))
                    continue; // in range: fire over the mesh edge (Shark Dragon jelly included)

                float rx = Bal.IslandCollideRx + bodyR, rz = Bal.IslandCollideRz + bodyR;
                float relX = e.X - Bal.IslandCollideCx, relZ = e.Z - Bal.IslandCollideCz;
                float ex = relX / rx, ez = relZ / rz;
                float v = ex * ex + ez * ez;
                if (v < 0.000001f) { relX = rx; relZ = 0f; v = 1f; }
                float f = 1f / (float)Math.Sqrt(v);
                e.X = Bal.IslandCollideCx + relX * f;
                e.Z = Bal.IslandCollideCz + relZ * f;

                // Slide along the boundary toward a far-side island target
                // so the unit orbits the mesh instead of deadlocking head-on.
                if (islandTarget != null && e.Speed > 0f && dt > 0f)
                {
                    float tx = -(e.Z - Bal.IslandCollideCz) / rz;
                    float tz = (e.X - Bal.IslandCollideCx) / rx;
                    float tl = (float)Math.Sqrt(tx * tx + tz * tz);
                    if (tl > 0.000001f)
                    {
                        tx /= tl; tz /= tl;
                        float toTx = islandTarget.X - e.X, toTz = islandTarget.Z - e.Z;
                        if (tx * toTx + tz * toTz < 0f) { tx = -tx; tz = -tz; }
                        float step = e.Speed * (e.SlowT > 0f ? Bal.SlowSpeedFactor : 1f) * dt;
                        float nx = e.X + tx * step, nz = e.Z + tz * step;
                        if (!InsideIslandEllipse(nx, nz, bodyR)) { e.X = nx; e.Z = nz; }
                    }
                }
            }
        }

        private void UpdateEntities(float dt)
        {
            for (int i = 0; i < Entities.Count; i++)
            {
                var e = Entities[i];
                if (e.Hp <= 0f) continue;
                if (e.Mine) { UpdateMine(e, dt); continue; }
                if (e.JumpCooldown > 0f) e.JumpCooldown -= dt;
                if (e.JumpT > 0f) e.JumpT = Math.Max(0f, e.JumpT - dt);
                if (e.CardId == "dolphin_rider" && e.JumpObstacleId != 0 && !DolphinObstacleStillNear(e))
                    e.JumpObstacleId = 0;
                if (!e.IsShip)
                {
                    e.LifeT -= dt;
                    if (e.LifeT <= 0f) { e.Hp = 0f; continue; }
                    if (e.BurnT > 0f) { e.BurnT -= dt; e.Hp -= Bal.BurnDps * dt; }
                    if (e.SlowT > 0f) e.SlowT -= dt;
                    if (e.StunT > 0f) { e.StunT -= dt; continue; }
                    if (e.HealAura > 0f)
                    {
                        foreach (var ally in Entities)
                        {
                            if (ally.Side == e.Side && ally.Hp > 0f && ally.Hp < ally.MaxHp &&
                                Dist(ally.X, ally.Z, e.X, e.Z) < Bal.HealAuraRadius)
                                ally.Hp = Math.Min(ally.MaxHp, ally.Hp + e.HealAura * dt);
                        }
                    }
                }

                e.Cd = Math.Max(0f, e.Cd - dt);
                Entity target = null; float best = float.MaxValue;
                foreach (var other in Entities)
                {
                    if (other.Side == e.Side || other.Hp <= 0f) continue;
                    if (e.Role == UnitRole.Ship && other.TerrainType == Terrain.Air && !e.DualShot) continue;
                    // Bomber Parrots / Giant Turtle: no intermediary targets — only the enemy
                    // King and its gunboats (arena Flank ships) are valid prey.
                    if (e.TargetsKingGunboats && !(other.IsShip && (other.Role == UnitRole.King || other.Role == UnitRole.Flank))) continue;
                    // Dolphin Rider: water-surface striker — does not attack
                    // air troops or island-terrain troops/posts.
                    if ((e.CardId == "dolphin_rider" || e.CardId == "megalodon") &&
                        (other.TerrainType == Terrain.Air || other.TerrainType == Terrain.Island)) continue;
                    float d = Dist(other.X, other.Z, e.X, e.Z);
                    if (d < best) { best = d; target = other; }
                }

                // Shark Dragon / Dragon Turtle: an enemy found in its midway (on
                // the segment to its current target, or on its forward path to
                // the goal) is cleared FIRST — engaged as the target until dead —
                // and only then does it resume to its original target.
                if ((e.CardId == "shark_dragon" || e.CardId == "dragon_turtle") && target != null)
                {
                    float fwdX = e.X < 0f ? -Bal.LaneX : Bal.LaneX;
                    float fwdZ = e.Side == Side.Player ? Bal.GoalZPlayer : Bal.GoalZEnemy;
                    var blocker = FindMidwayBlocker(e, target.X, target.Z, target);
                    if (blocker == null && target.TerrainType == Terrain.Island)
                        blocker = FindMidwayBlocker(e, fwdX, fwdZ, target);
                    if (blocker != null)
                    {
                        target = blocker;
                        best = Dist(blocker.X, blocker.Z, e.X, e.Z);
                    }
                }

                if (e.CardId == "dolphin_rider" && !e.IsJumping &&
                    e.JumpCooldown <= 0f && e.Speed > 0f)
                    TryStartDolphinJump(e, target);

                if (target != null && best <= EffectiveAttackRange(e, target))
                {
                    if (e.Cd <= 0f)
                    {
                        e.Cd = e.AtkCd;
                        Attack(e, target);
                    }
                }
                else if (!e.IsShip && e.Speed > 0f)
                {
                    float goalZ = e.Side == Side.Player ? Bal.GoalZPlayer : Bal.GoalZEnemy;
                    float goalX = target != null ? target.X : (e.X < 0f ? -Bal.LaneX : Bal.LaneX);
                    // Shark Dragon engaging a (midway) enemy: swim straight at
                    // it — target position, not (target.X, far goalZ), which
                    // sails past the blocker instead of clearing it.
                    if ((e.CardId == "shark_dragon" || e.CardId == "dragon_turtle" || e.CardId == "giant_turtle" || e.CardId == "dolphin_rider" || e.CardId == "megalodon") && target != null &&
                        target.TerrainType != Terrain.Island)
                    {
                        // Face-ram units must close on the actual intermediary
                        // troop instead of passing beside it toward the lane.
                        goalX = target.X;
                        goalZ = target.Z;
                    }
                    float dx = goalX - e.X, dz = goalZ - e.Z;
                    float len = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (len < 0.001f) len = 0.001f;
                    float sp = e.Speed * (e.SlowT > 0f ? Bal.SlowSpeedFactor : 1f);
                    float mx = dx / len, mz = dz / len;

                    // Steer around the middle island instead of crossing it
                    // (air units fly over; island units belong on it; a unit
                    // whose target sits on the island may approach it).
                    // The blend weight ramps smoothly from 0 at the steering
                    // boundary to 1 well inside the hard ellipse, and the
                    // pass side is persisted per unit — together these keep
                    // the heading continuous (no boundary snap / tangent
                    // flip-flop, which made obstructed ships flicker).
                    if (AvoidsIsland(e, target))
                    {
                        // Steering ellipse grows by this unit's body radius:
                        // a ship's hull must clear the mesh, not just its centre.
                        float bodyR = CollisionRadius(e);
                        float avx = Bal.IslandCollideRx + Bal.IslandAvoidMargin + bodyR;
                        float avz = Bal.IslandCollideRz + Bal.IslandAvoidMargin + bodyR;
                        float relX = e.X - Bal.IslandCollideCx, relZ = e.Z - Bal.IslandCollideCz;
                        float ex = relX / avx, ez = relZ / avz;
                        if (ex * ex + ez * ez < 1f)
                        {
                            float gx = relX / (avx * avx), gz = relZ / (avz * avz);
                            float gl = (float)Math.Sqrt(gx * gx + gz * gz);
                            if (gl < 0.000001f) { gx = -mz; gz = mx; gl = 1f; }
                            float nx = gx / gl, nz = gz / gl;       // outward
                            float tx = -nz, tz = nx;                 // tangent
                            if (e.IslandSide == 0)
                                e.IslandSide = tx * mx + tz * mz < 0f ? (sbyte)-1 : (sbyte)1;
                            tx *= e.IslandSide; tz *= e.IslandSide;

                            float hvx = relX / (Bal.IslandCollideRx + bodyR), hvz = relZ / (Bal.IslandCollideRz + bodyR);
                            float vh = hvx * hvx + hvz * hvz;
                            float w = Math.Max(0f, Math.Min(1f, (1.25f - vh) / 0.45f));
                            w = w * w * (3f - 2f * w); // smoothstep

                            float ax = tx * 0.85f + nx * 0.45f;
                            float az = tz * 0.85f + nz * 0.45f;
                            float al = (float)Math.Sqrt(ax * ax + az * az);
                            if (al > 0.000001f)
                            {
                                ax /= al; az /= al;
                                float bx = mx * (1f - w) + ax * w;
                                float bz = mz * (1f - w) + az * w;
                                float bl = (float)Math.Sqrt(bx * bx + bz * bz);
                                if (bl > 0.000001f) { mx = bx / bl; mz = bz / bl; }
                            }
                        }
                        else
                        {
                            e.IslandSide = 0;
                        }
                    }

                    e.X += mx * sp * dt;
                    e.Z += mz * sp * dt;
                }

                // Hard guarantee: a unit that ENTERS the island proper from
                // outside (despite steering, or via knockback/kraken pull
                // between moves) is put straight back on the boundary.
                // Units spawned inside keep fighting there (InsideIsland).
                if (!e.IsShip && AvoidsIsland(e, target))
                {
                    float relX = e.X - Bal.IslandCollideCx, relZ = e.Z - Bal.IslandCollideCz;
                    float bodyR = CollisionRadius(e);
                    float ex = relX / (Bal.IslandCollideRx + bodyR), ez = relZ / (Bal.IslandCollideRz + bodyR);
                    float v = ex * ex + ez * ez;
                    if (v < 1f && !e.InsideIsland && v > 0.000001f)
                    {
                        float f = 1f / (float)Math.Sqrt(v);
                        e.X = Bal.IslandCollideCx + relX * f;
                        e.Z = Bal.IslandCollideCz + relZ * f;
                        v = 1f;
                    }
                    // InsideIsland tracks the bare mesh ellipse (spawned-on
                    // units keep fighting there); the push-out boundary above
                    // is body-expanded so hulls never overlap the mesh.
                    float ux = relX / Bal.IslandCollideRx, uz = relZ / Bal.IslandCollideRz;
                    e.InsideIsland = ux * ux + uz * uz < 1f;
                    if (v >= 1.2f) e.IslandSide = 0; // well clear: forget pass side
                }
                else
                {
                    e.InsideIsland = false;
                }
            }
        }

        /// <summary>Starts a Dolphin Rider jump before it reaches a mine or
        /// one of its own surface troops. The obstacle is intentionally
        /// limited to the travel corridor: the dolphin still collides with
        /// enemies and can attack them normally instead of hopping every
        /// time a fight begins.</summary>
        private void TryStartDolphinJump(Entity dolphin, Entity target)
        {
            float goalX = target != null && target.TerrainType != Terrain.Island
                ? target.X
                : (dolphin.X < 0f ? -Bal.LaneX : Bal.LaneX);
            float goalZ = target != null && target.TerrainType != Terrain.Island
                ? target.Z
                : (dolphin.Side == Side.Player ? Bal.GoalZPlayer : Bal.GoalZEnemy);
            float dx = goalX - dolphin.X, dz = goalZ - dolphin.Z;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length < 0.001f) return;
            dx /= length; dz /= length;

            Entity obstacle = null;
            float nearest = float.MaxValue;
            foreach (var other in Entities)
            {
                if (other == dolphin || other.Hp <= 0f) continue;
                bool mine = other.Mine && other.Side != dolphin.Side;
                bool friendlyTroop = other.Side == dolphin.Side &&
                    !other.Mine && !other.IsShip &&
                    other.TerrainType != Terrain.Air &&
                    other.TerrainType != Terrain.Island;
                if (!mine && !friendlyTroop) continue;

                float ox = other.X - dolphin.X, oz = other.Z - dolphin.Z;
                float forward = ox * dx + oz * dz;
                if (forward < 0f) continue;
                float lateral = Math.Abs(ox * dz - oz * dx);
                float clearance = VisualHalfRadius(dolphin) + VisualHalfRadius(other);
                if (lateral > Bal.DolphinJumpLaneWidth + clearance) continue;
                float trigger = clearance + Bal.DolphinJumpTriggerDistance;
                if (forward > trigger) continue;
                if (forward < nearest) { nearest = forward; obstacle = other; }
            }

            if (obstacle == null) return;
            dolphin.JumpDuration = Math.Max(0.1f, Bal.DolphinJumpDuration);
            dolphin.JumpCooldown = Math.Max(0f, Bal.DolphinJumpCooldown);
            dolphin.JumpT = dolphin.JumpDuration;
            dolphin.JumpObstacleId = obstacle.Id;
        }

        private bool DolphinObstacleStillNear(Entity dolphin)
        {
            Entity obstacle = null;
            foreach (var e in Entities)
                if (e.Id == dolphin.JumpObstacleId) { obstacle = e; break; }
            if (obstacle == null || obstacle.Hp <= 0f) return false;
            return Dist(dolphin.X, dolphin.Z, obstacle.X, obstacle.Z) <=
                VisualHalfRadius(dolphin) + VisualHalfRadius(obstacle) + Bal.DolphinJumpTriggerDistance;
        }

        private bool DolphinObstacleAhead(Entity dolphin, Entity obstacle)
        {
            float goalX = dolphin.X < 0f ? -Bal.LaneX : Bal.LaneX;
            float goalZ = dolphin.Side == Side.Player ? Bal.GoalZPlayer : Bal.GoalZEnemy;
            float dx = goalX - dolphin.X, dz = goalZ - dolphin.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.001f) return false;
            dx /= len; dz /= len;
            float ox = obstacle.X - dolphin.X, oz = obstacle.Z - dolphin.Z;
            float forward = ox * dx + oz * dz;
            float lateral = Math.Abs(ox * dz - oz * dx);
            float clearance = VisualHalfRadius(dolphin) + VisualHalfRadius(obstacle);
            return forward >= 0f &&
                forward <= clearance + Bal.DolphinJumpTriggerDistance &&
                lateral <= Bal.DolphinJumpLaneWidth + clearance;
        }

        /// <summary>Proximity fuse: an enemy (non-air) inside Range lights
        /// the fuse; after MineFuseDelay the mine detonates. Enemy-only
        /// blast (defensive card) — friendly units are never harmed.
        /// Large hull units (Megalodon, Dolphin Rider, Dragon Turtle) are
        /// held at their touching distance by separation, which is beyond
        /// the card Range — for them the fuse also lights on contact
        /// (separation distance), so a dolphin nose actually touching the
        /// mine sets it off instead of staying forever out of reach.</summary>
        private void UpdateMine(Entity e, float dt)
        {
            if (e.Exploded) return;
            if (e.FuseT >= 0f)
            {
                e.FuseT -= dt;
                if (e.FuseT <= 0f) DetonateMine(e);
                return;
            }
            foreach (var o in Entities)
            {
                if (o.Side == e.Side || o.Hp <= 0f) continue;
                if (o.TerrainType == Terrain.Air) continue;
                // A jumping Dolphin Rider is clearing this mine in the air;
                // do not light the proximity fuse while it is above the
                // obstacle. The next mine can still be jumped after cooldown.
                if (o.CardId == "dolphin_rider" &&
                    (o.IsJumping || o.JumpObstacleId == e.Id ||
                     (o.JumpCooldown <= 0f && DolphinObstacleAhead(o, e))))
                    continue;
                float trigger = Math.Max(e.Range, SeparationDistance(e, o) + 2f);
                if (Dist(o.X, o.Z, e.X, e.Z) <= trigger)
                {
                    e.FuseT = Bal.MineFuseDelay;
                    break;
                }
            }
        }

        /// <summary>Blast: damage non-mine enemies in Splash radius; nearby
        /// armed mines chain-detonate after MineChainDelay (never friendly
        /// fire, air units fly over the blast).</summary>
        private void DetonateMine(Entity m)
        {
            if (m.Exploded) return;
            m.Exploded = true;
            m.Hp = 0f;
            Emit(SimEventType.Explosion, m.Side, m.Id, m.CardId, m.X, m.Z, m.Splash, null, true);
            foreach (var o in Entities)
            {
                if (o.Side == m.Side || o.Hp <= 0f) continue;
                if (o.TerrainType == Terrain.Air) continue;
                // Blast reach is measured from the unit's body edge, not
                // its centre: hull units touch the mine at 110 (Dolphin) /
                // 160 (Megalodon) centre distance, beyond the 95 splash —
                // centre-based checks made them completely mine-immune
                // even when their nose/snout was on the mine.
                if (Dist(o.X, o.Z, m.X, m.Z) - CollisionRadius(o) > m.Splash) continue;
                if (o.Mine)
                {
                    if (!o.Exploded && (o.FuseT < 0f || o.FuseT > Bal.MineChainDelay))
                        o.FuseT = Bal.MineChainDelay;
                    continue;
                }
                ApplyDamage(m.Side, o, m.Dmg);
            }
        }

        private void Attack(Entity e, Entity target)
        {
            bool dual = Bal.DualShotEnabled && e.DualShot;
            int shots = dual ? 2 : 1;
            float dmgMul = dual ? Bal.DualShotDamageFactor : 1f;
            e.HasAttacked = true;
            // Combined attack: the dragon keeps its close-range bite against
            // water troops in open water, and spits a pressurised water
            // jelly at troops it cannot bite — air troops, and island
            // troops (thrown from the island boundary: island push-out
            // keeps the dragon off the mesh, and its bite range could
            // never reach a target on the island from there).
            ProjKind attackKind = e.CardId == "shark_dragon" &&
                (target.TerrainType == Terrain.Air || target.TerrainType == Terrain.Island)
                ? ProjKind.WaterJelly
                : e.Proj;
            Events.Add(new SimEvent { Type = SimEventType.Shot, Side = e.Side, EntityId = e.Id, CardId = e.CardId, AttackerCardId = e.CardId, X = e.X, Z = e.Z, Tx = target.X, Tz = target.Z, ProjKindInt = (int)attackKind, Heavy = e.IsShip });

            if (attackKind != ProjKind.None)
            {
                // Spawn at the weapon muzzle (offset toward the target),
                // not the body centre, for units with a visible barrel.
                float sx = e.X, sz = e.Z;
                if (e.MuzzleOffset > 0f)
                {
                    float dx = target.X - e.X, dz = target.Z - e.Z;
                    float len = (float)Math.Sqrt(dx * dx + dz * dz);
                    // Spawn at the muzzle, but never past halfway to the
                    // target (close-range shots must not overshoot).
                    float moff = Math.Min(e.MuzzleOffset, len * 0.5f);
                    if (len > 0.001f) { sx += dx / len * moff; sz += dz / len * moff; }
                }
                for (int s = 0; s < shots; s++)
                {
                    Projectiles.Add(new Projectile
                    {
                        Side = e.Side, SpellKind = SpellProjKind.Unit, Kind = attackKind,
                        X = sx, Z = sz, Tx = target.X, Tz = target.Z,
                        Y = e.CardId == "duck_musketeer" ? 37f : (e.TerrainType == Terrain.Air ? 42f : 24f), Spd = attackKind == ProjKind.FireBreath ? Bal.ProjectileSpeed * 1.15f : Bal.ProjectileSpeed,
                        Dmg = e.Dmg * dmgMul, Radius = e.Splash, Slow = e.Slow, Burn = e.Burn,
                        ColorKey = attackKind == ProjKind.WaterJelly ? "water_jelly" :
                            (attackKind == ProjKind.FireBreath ? "firebreath" :
                            (attackKind == ProjKind.Orb ? "orb" : (attackKind == ProjKind.Cannon ? "cannon" : (attackKind == ProjKind.Arrow ? "arrow" : "bullet"))))
                    });
                }
            }
            else
            {
                ApplyDamage(e.Side, target, e.Dmg * dmgMul, 0f, 0f, e.Slow, 0f);
                if (e.Splash > 0f)
                {
                    foreach (var o in Entities)
                    {
                        if (o.Side != e.Side && o.Hp > 0f && o.Id != target.Id && Dist(o.X, o.Z, target.X, target.Z) <= e.Splash)
                        {
                            // A surface melee splash (bite wave, tail wash)
                            // does not splash fliers overhead.
                            if (o.TerrainType == Terrain.Air && e.TerrainType != Terrain.Air) continue;
                            ApplyDamage(e.Side, o, (float)Math.Round(e.Dmg * dmgMul * Bal.MeleeSplashFactor), 0f, 0f, e.Slow, 0f);
                        }
                    }
                }
            }
        }

        private void HandleDeaths()
        {
            int count = Entities.Count;
            for (int i = 0; i < count; i++)
            {
                var e = Entities[i];
                if (e.Hp > 0f || e.Awarded) continue;
                e.Awarded = true;
                Emit(SimEventType.Death, e.Side, e.Id, e.CardId, e.X, e.Z, 0f, null, e.IsShip);
                if (e.Mine && !e.Exploded)
                    DetonateMine(e); // shot/killed mines still go off
                if (e.IsShip)
                {
                    if (e.Side == Side.Enemy) { ShipsSunk++; AddTicker($"Sunk Enemy {e.Role} Ship!"); }
                    Emit(SimEventType.ShipSunk, e.Side, e.Id, e.CardId, e.X, e.Z, 0f, null, true);
                    if (e.Role == UnitRole.King)
                    {
                        FinishMatch(e.Side == Side.Enemy ? MatchOutcome.Victory : MatchOutcome.Defeat, "KingSunk");
                        return;
                    }
                }
                else if (!string.IsNullOrEmpty(e.DeathSpawn))
                {
                    SpawnUnits(CardDatabase.Get(e.DeathSpawn), e.X, e.Z, e.Side, 1);
                }
            }
            Entities.RemoveAll(en => !en.IsShip && en.Hp <= 0f);
        }

        private void UpdateProjectiles(float dt)
        {
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                if (p.FallT > 0f) { p.FallT -= dt; continue; }
                float dx = p.Tx - p.X, dz = p.Tz - p.Z;
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d <= p.Spd * dt + Bal.ProjectileHitSlack)
                {
                    float r = p.Radius > 0f ? p.Radius : Bal.DefaultProjectileSplash;
                    bool waterImpact = false;
                    foreach (var o in Entities)
                    {
                        if (o.Side != p.Side && o.Hp > 0f &&
                            o.TerrainType == Terrain.Water &&
                            Dist(o.X, o.Z, p.Tx, p.Tz) <= r)
                        {
                            waterImpact = true;
                            break;
                        }
                    }
                    Emit(SimEventType.ProjectileHit, p.Side, 0, p.ColorKey, p.Tx, p.Tz, r, null,
                        p.SpellKind == SpellProjKind.Anchor || p.SpellKind == SpellProjKind.KrakenTentacle || p.SpellKind == SpellProjKind.Keg);
                    int impactEventIndex = Events.Count - 1;
                    var impactEvent = Events[impactEventIndex];
                    impactEvent.WaterImpact = waterImpact;
                    Events[impactEventIndex] = impactEvent;
                    foreach (var o in Entities)
                    {
                        if (o.Side == p.Side || o.Hp <= 0f) continue;
                        if (Dist(o.X, o.Z, p.Tx, p.Tz) > r) continue;
                        ApplyDamage(p.Side, o, p.Dmg, p.Stun, p.Burn, p.Slow, 0f);
                        if (p.SpellKind == SpellProjKind.KrakenTentacle && Bal.KrakenPullEnabled && !o.IsShip && o.Role != UnitRole.Ship)
                        {
                            float pdx = p.Cx - o.X, pdz = p.Cz - o.Z;
                            float len = (float)Math.Sqrt(pdx * pdx + pdz * pdz);
                            float pull = Math.Min(Bal.KrakenPullDistance, len);
                            if (len > 0.001f) { o.X += pdx / len * pull; o.Z += pdz / len * pull; }
                        }
                    }
                    Projectiles.RemoveAt(i);
                }
                else
                {
                    p.X += dx / d * p.Spd * dt;
                    p.Z += dz / d * p.Spd * dt;
                }
            }
        }

        private void UpdateWaves(float dt)
        {
            for (int i = Waves.Count - 1; i >= 0; i--)
            {
                var s = Waves[i];
                s.Z += s.Dir * s.Speed * dt;
                s.Life -= dt;
                foreach (var o in Entities)
                {
                    if (o.Side == s.Side || o.Hp <= 0f || s.HitIds.Contains(o.Id)) continue;
                    if (Math.Abs(o.Z - s.Z) < Bal.TidalHitHalfWidth)
                    {
                        s.HitIds.Add(o.Id);
                        ApplyDamage(s.Side, o, s.Dmg, 0f, 0f, s.Slow, s.Kb);
                    }
                }
                if (s.Life <= 0f || Math.Abs(s.Z) > Bal.TidalRemovalZ) Waves.RemoveAt(i);
            }
        }

        // Body radii for unit-unit collision and placement overlap. The
        // dolphin has a separate visual nose envelope used only by
        // unit-unit separation; arena ships (IsShip) are towers measured by
        // range from their centre and are excluded from separation.
        private static float BodyRadius(Entity e) =>
            e.Role == UnitRole.Ship ? 22f :
            e.Role == UnitRole.Building ? 20f : 14f;

        private float CollisionRadius(Entity e) =>
            e.CardId == "dolphin_rider" ? Math.Max(BodyRadius(e), Bal.DolphinCollisionRadius) :
            e.CardId == "dragon_turtle" ? Math.Max(BodyRadius(e), Bal.DragonTurtleCollisionRadius) :
            e.CardId == "giant_turtle" ? Math.Max(BodyRadius(e), 80f) :
            e.CardId == "megalodon" ? Math.Max(BodyRadius(e), Bal.MegalodonCollisionRadius) : BodyRadius(e);

        private float VisualHalfRadius(Entity e) =>
            e.CardId == "megalodon" ? Math.Max(BodyRadius(e), Bal.MegalodonCollisionRadius) :
            e.CardId == "dragon_turtle" ? Math.Max(BodyRadius(e), Bal.DragonTurtleCollisionRadius) :
            e.CardId == "giant_turtle" ? Math.Max(BodyRadius(e), 80f) :
            e.CardId == "dolphin_rider" ? Math.Max(BodyRadius(e), Bal.DolphinCollisionRadius) :
            e.CardId == "shark_dragon" ? 88f :
            e.IsShip ? (e.Role == UnitRole.King ? 58f : 44f) :
            e.Role == UnitRole.Ship ? 44f :
            e.Role == UnitRole.Building ? 20f :
            e.CardId == "sea_mines" ? 28f : // measured spiky-ball mesh radius (±0.28 m)
            BodyRadius(e);

        private static float PlacementRadius(CardData def) =>
            def.Id == "dragon_turtle" ? 22f :
            def.Role == UnitRole.Ship ? 22f :
            def.Role == UnitRole.Building ? 20f : 14f;

        private static float EntityPlaceRadius(Entity e) =>
            e.IsShip ? (e.Role == UnitRole.King ? 60f : 45f) :
            e.CardId == "dragon_turtle" ? 22f : BodyRadius(e);

        private static float BodyMass(Entity e) =>
            e.IsShip || e.Mine || e.Role == UnitRole.Building ? float.PositiveInfinity :
            e.Role == UnitRole.Ship ? 3f : 1f;

        /// <summary>Physics-style positional separation: overlapping units
        /// (troops and deployed ships alike) are pushed apart along their
        /// connecting axis by mass share, so nothing passes through another
        /// unit. Air units only collide with air units. Hull units
        /// (Megalodon, Dragon Turtle, Dolphin Rider) use full visual hull
        /// clearance against all non-air units and immovable arena ships so
        /// snout/nose never clips through meshes — touching distance only,
        /// never overlap. A separation step
        /// that would push a unit into the island from outside is cancelled
        /// for that unit (island push-out owns that boundary).</summary>
        private void SeparateUnits()
        {
            var ents = Entities;
            for (int i = 0; i < ents.Count; i++)
            {
                var a = ents[i];
                if (a.Hp <= 0f) continue;
                bool aAir = a.TerrainType == Terrain.Air;

                for (int j = i + 1; j < ents.Count; j++)
                {
                    var b = ents[j];
                    if (b.Hp <= 0f) continue;
                    // The Dolphin's jump is the intentional exception to
                    // surface separation: it must be able to pass through a
                    // mine or friendly troop instead of being pushed backward
                    // by the overlap solver during the airborne window.
                    if ((a.CardId == "dolphin_rider" && (a.IsJumping || a.JumpObstacleId == b.Id)) ||
                        (b.CardId == "dolphin_rider" && (b.IsJumping || b.JumpObstacleId == a.Id)))
                        continue;
                    if ((a.IsShip || b.IsShip) && !IsHullUnit(a) && !IsHullUnit(b)) continue;
                    if (aAir != (b.TerrainType == Terrain.Air)) continue;

                    float dx = b.X - a.X, dz = b.Z - a.Z;
                    float rr = SeparationDistance(a, b);
                    if (rr <= 0f) continue;
                    float d2 = dx * dx + dz * dz;
                    if (d2 >= rr * rr) continue;

                    float dist = (float)Math.Sqrt(d2);
                    float ux, uz;
                    if (dist > 0.0001f) { ux = dx / dist; uz = dz / dist; }
                    else { ux = 1f; uz = 0f; dist = 0f; }

                    float overlap = rr - dist;
                    float ma = BodyMass(a), mb = BodyMass(b);
                    float ia = float.IsPositiveInfinity(ma) ? 0f : 1f / ma;
                    float ib = float.IsPositiveInfinity(mb) ? 0f : 1f / mb;
                    float sum = ia + ib;
                    if (sum <= 0f) continue;

                    TrySeparatePush(a, -ux * overlap * ia / sum, -uz * overlap * ia / sum);
                    TrySeparatePush(b, ux * overlap * ib / sum, uz * overlap * ib / sum);
                }
            }
        }

        private void TrySeparatePush(Entity e, float pushX, float pushZ)
        {
            float nx = e.X + pushX, nz = e.Z + pushZ;

            // Don't let separation shove a unit into the island from outside
            // (body-expanded ellipse: the hull, not just the centre, must
            // stay clear of the mesh).
            if (e.TerrainType != Terrain.Island && e.TerrainType != Terrain.Air)
            {
                float bodyR = CollisionRadius(e);
                if (!InsideIslandEllipse(e.X, e.Z, bodyR) && InsideIslandEllipse(nx, nz, bodyR))
                    return;
            }

            e.X = nx; e.Z = nz;
        }

        public static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
