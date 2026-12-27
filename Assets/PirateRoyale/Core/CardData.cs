using System;
using System.Collections.Generic;
using PirateRoyale.Data;

namespace PirateRoyale.Core
{
    /// <summary>Plain-data card definition (table from the HTML). Editor writes CardDefinition assets from these.</summary>
    public class CardData
    {
        public string Id, Name, ShortLabel, DeathSpawn;
        public int Cost, Count = 1, Tentacles;
        public Terrain Terrain;
        public UnitRole Role;
        public float Hp, Dmg, Range, Speed, AtkCd, Splash, Slow, Burn, Stun, Kb, Radius, Pull, HealAura, LifeT;
        public ProjKind Proj;
        public bool DualShot, ShellArmor;
        /// <summary>Bomber Parrots: ignores intermediary troops/buildings/deployed
        /// ships entirely — flies straight for the enemy King and gunboats
        /// (arena Flank ships) and only bombs those.</summary>
        public bool TargetsKingGunboats;
        /// <summary>Sea Mines: stationary proximity mine. Range = trigger
        /// radius, Splash = blast radius, Dmg = blast damage.</summary>
        public bool Mine;
        /// <summary>Projectile spawn offset from the unit centre toward the
        /// target (HTML units) so shots visibly leave the weapon muzzle
        /// (duck musket / archer crossbow) instead of the body.</summary>
        public float MuzzleOffset;
        public float VisualScale = 1f;

        public static CardData Spawn(string id, string name, string label, int cost, Terrain t, UnitRole r,
            float hp, float dmg, float range, float speed, float cd, int count = 1, ProjKind proj = ProjKind.None,
            float splash = 0f, float slow = 0f, float healAura = 0f, float lifeT = 0f, string deathSpawn = null,
            bool dualShot = false, bool shellArmor = false, float visualScale = 1f, bool kingGunboatsOnly = false, bool mine = false, float muzzleOffset = 0f)
        {
            return new CardData
            {
                Id = id, Name = name, ShortLabel = label, Cost = cost, Terrain = t, Role = r,
                Hp = hp, Dmg = dmg, Range = range, Speed = speed, AtkCd = cd, Count = count, Proj = proj,
                Splash = splash, Slow = slow, HealAura = healAura, LifeT = lifeT, DeathSpawn = deathSpawn,
                DualShot = dualShot, ShellArmor = shellArmor, VisualScale = visualScale,
                TargetsKingGunboats = kingGunboatsOnly, Mine = mine, MuzzleOffset = muzzleOffset
            };
        }

        public static CardData Spell(string id, string name, string label, int cost, float dmg, float radius,
            float kb = 0f, float slow = 0f, float burn = 0f, float stun = 0f, float pull = 0f, int tentacles = 0)
        {
            return new CardData
            {
                Id = id, Name = name, ShortLabel = label, Cost = cost, Terrain = Terrain.Spell, Role = UnitRole.Spell,
                Dmg = dmg, Radius = radius, Kb = kb, Slow = slow, Burn = burn, Stun = stun, Pull = pull,
                Tentacles = tentacles, AtkCd = 1f
            };
        }
    }

    public struct AiTierData
    {
        public AiTierId Tier;
        public string TierName;
        public float Regen, ThinkInterval, FirstDelay;
        public static AiTierData Of(AiTierId t, BalanceData b) => t switch
        {
            AiTierId.Admiral => new AiTierData { Tier = t, TierName = "Admiral", Regen = b.AiRegenAdmiral, ThinkInterval = b.AiThinkAdmiral, FirstDelay = b.AiFirstThinkDelay },
            AiTierId.Corsair => new AiTierData { Tier = t, TierName = "Corsair", Regen = b.AiRegenCorsair, ThinkInterval = b.AiThinkCorsair, FirstDelay = b.AiFirstThinkDelay },
            _ => new AiTierData { Tier = t, TierName = "Sailor", Regen = b.AiRegenSailor, ThinkInterval = b.AiThinkSailor, FirstDelay = b.AiFirstThinkDelay },
        };
    }

    public class BalanceData
    {
        public float MatchDuration = 180f, SuddenDeathDuration = 30f, StartElixir = 5f, MaxElixir = 10f;
        public float PlayerRegen = 0.38f, PlayerOvertimeRegen = 0.72f, BeaconBonusElixir = 0.08f;
        public float AiRegenSailor = 0.34f, AiRegenCorsair = 0.39f, AiRegenAdmiral = 0.44f, AiOvertimeMultiplier = 1.8f;
        public float AiFirstThinkDelay = 2f, AiThinkSailor = 3.3f, AiThinkCorsair = 2.5f, AiThinkAdmiral = 1.8f;
        public float PlayerDeployMinZ = 0f, EnemyDeployMaxZ = 0f;
        public float IslandDeployRx = 105f, IslandDeployRz = 58f, IslandDeployRadius = 1.05f;
        // Middle-island collision ellipse (centre + radii, HTML units),
        // manually selectable: set here/BalanceConfig, or override in the
        // scene with the ArenaView island-collider inspector sliders
        // (applied at match start, refreshed live while a match runs).
        // Defaults are fitted to the visible IslandGroup/Island mesh
        // footprint at the waterline (menu Fit Island Collider To Island
        // Mesh): centre (0.15, -0.07) m, radii 2.13 x 1.24 m (exact cover, no extra margin).
        // Steering deflects inside radii + margin + body radius; units are
        // pushed out of the body-expanded ellipse; non-island troops
        // cannot be placed inside it (group members included).
        public float IslandCollideCx = 15f, IslandCollideCz = 7f;
        public float IslandCollideRx = 213f, IslandCollideRz = 124f;
        public float IslandAvoidMargin = 18f;
        // The rendered dolphin and rider reach far beyond the shared troop
        // body circle. This envelope covers both the nose and the boy; it is
        // a collision envelope, not a placement radius.
        public float DolphinCollisionRadius = 82f;
        // Megalodon visual hull clearance (exact snout tip at peak bite lunge), in HTML units.
        public float MegalodonCollisionRadius = 132f;
        public float DeployBoundX = 400f, DeployBoundZ = 480f, GroupOffsetX = 34f, GroupOffsetAltZ = 12f;
        public float FirstAttackDelay = 0.35f, LevelScalePerLevel = 0.1f;
        public float ProjectileSpeed = 460f, ProjectileHitSlack = 14f, DefaultProjectileSplash = 32f;
        public float MeleeSplashFactor = 0.55f, SlowDuration = 2.2f, SlowSpeedFactor = 0.55f, BurnDps = 24f;
        public float TankStunDamageFactor = 0.85f, HealAuraRadius = 150f;
        public float GoalZPlayer = -400f, GoalZEnemy = 400f, LaneX = 210f, AiLaneJitter = 35f;
        public float AiDeployZ = -240f, AiIslandZ = 0f, AiSpellZ = 220f;
        public float PlayerKingHp = 2800f, PlayerKingDmg = 145f, PlayerKingRange = 245f, PlayerKingCd = 1.25f;
        public float PlayerFlankHp = 1650f, PlayerFlankDmg = 105f, PlayerFlankRange = 215f, PlayerFlankCd = 1.35f;
        public float EnemyKingHp = 2800f, EnemyKingDmg = 140f, EnemyKingRange = 245f, EnemyKingCd = 1.3f;
        public float EnemyFlankHp = 1650f, EnemyFlankDmg = 100f, EnemyFlankRange = 215f, EnemyFlankCd = 1.4f;
        public float FlankX = 245f, FlankZ = 335f, KingZ = 420f;
        // Sideboats beside the king (option replacing full flank ships)
        public bool UseSideboatsAsFlanks = true;
        public float PlayerSideboatHp = 1100f, PlayerSideboatDmg = 80f, PlayerSideboatRange = 200f, PlayerSideboatCd = 1.25f;
        public float EnemySideboatHp = 1100f, EnemySideboatDmg = 75f, EnemySideboatRange = 200f, EnemySideboatCd = 1.3f;
        public float SideboatOffsetX = 215f, SideboatForwardOffset = 15f;
        public float BeaconProgressRate = 24f, BeaconCaptureThreshold = 60f, BeaconCountRx = 115f, BeaconCountRz = 70f, BeaconCountRadius = 1.1f;
        public float TidalSpeed = 420f, TidalHitHalfWidth = 85f, TidalLifeOriginal = 1f, TidalLifeFullArena = 2.05f, TidalRemovalZ = 680f;
        public float KrakenRingFactor = 0.5f, KrakenDamageFactor = 1.3f, KrakenHitRadius = 55f, KrakenProjectileSpeed = 520f;
        public float SpellFallDelay = 0.4f;
        // Sea mines: proximity fuse burn time / sympathetic chain delay (s).
        // Kept in BalanceData defaults only (not overridden by BalanceConfig).
        public float MineFuseDelay = 0.35f, MineChainDelay = 0.18f;
        // Fixes
        public bool FixTidalWaveFullArena = true, FixCodexCountComputed = true, FixSpellFallDelay = true;
        // Finished features
        public bool BeaconSiegeEnabled = true;
        public float BeaconSiegeBonusElixir = 0.15f, BeaconSiegeHoldSeconds = 60f;
        public bool BeaconBonusAppliesToAi = true;
        public bool DualShotEnabled = true;
        public float DualShotDamageFactor = 0.6f;
        public bool ShellArmorEnabled = true;
        public float ShellArmorReduction = 0.20f;
        public bool KrakenPullEnabled = true;
        public float KrakenPullDistance = 45f;
        public bool ExplodeOnFirstAttackEnabled = true;
        public bool QuestsReset24h = true;
        public float QuestResetHours = 24f;

        public static BalanceData Default => new BalanceData();

        public static BalanceData FromConfig(BalanceConfig c)
        {
            if (c == null) return Default;
            var b = Default;
            b.MatchDuration = c.matchDuration; b.SuddenDeathDuration = c.suddenDeathDuration;
            b.StartElixir = c.startElixir; b.MaxElixir = c.maxElixir;
            b.PlayerRegen = c.playerRegen; b.PlayerOvertimeRegen = c.playerOvertimeRegen; b.BeaconBonusElixir = c.beaconBonusElixir;
            b.AiRegenSailor = c.aiRegenSailor; b.AiRegenCorsair = c.aiRegenCorsair; b.AiRegenAdmiral = c.aiRegenAdmiral;
            b.AiOvertimeMultiplier = c.aiOvertimeMultiplier; b.AiFirstThinkDelay = c.aiFirstThinkDelay;
            b.AiThinkSailor = c.aiThinkSailor; b.AiThinkCorsair = c.aiThinkCorsair; b.AiThinkAdmiral = c.aiThinkAdmiral;
            b.PlayerDeployMinZ = c.playerDeployMinZ; b.EnemyDeployMaxZ = c.enemyDeployMaxZ;
            b.IslandDeployRx = c.islandDeployRx; b.IslandDeployRz = c.islandDeployRz; b.IslandDeployRadius = c.islandDeployRadius;
            b.IslandCollideCx = c.islandCollideCx; b.IslandCollideCz = c.islandCollideCz;
            b.IslandCollideRx = c.islandCollideRx; b.IslandCollideRz = c.islandCollideRz;
            b.IslandAvoidMargin = c.islandAvoidMargin;
            b.DolphinCollisionRadius = c.dolphinCollisionRadius;
            b.MegalodonCollisionRadius = c.megalodonCollisionRadius;
            b.DeployBoundX = c.deployBoundX; b.DeployBoundZ = c.deployBoundZ; b.GroupOffsetX = c.groupOffsetX; b.GroupOffsetAltZ = c.groupOffsetAltZ;
            b.FirstAttackDelay = c.firstAttackDelay; b.LevelScalePerLevel = c.levelScalePerLevel;
            b.ProjectileSpeed = c.projectileSpeed; b.ProjectileHitSlack = c.projectileHitSlack; b.DefaultProjectileSplash = c.defaultProjectileSplash;
            b.MeleeSplashFactor = c.meleeSplashFactor; b.SlowDuration = c.slowDuration; b.SlowSpeedFactor = c.slowSpeedFactor; b.BurnDps = c.burnDps;
            b.TankStunDamageFactor = c.tankStunDamageFactor; b.HealAuraRadius = c.healAuraRadius;
            b.GoalZPlayer = c.goalZPlayer; b.GoalZEnemy = c.goalZEnemy; b.LaneX = c.laneX; b.AiLaneJitter = c.aiLaneJitter;
            b.AiDeployZ = c.aiDeployZ; b.AiIslandZ = c.aiIslandZ; b.AiSpellZ = c.aiSpellZ;
            b.PlayerKingHp = c.playerKingHp; b.PlayerKingDmg = c.playerKingDmg; b.PlayerKingRange = c.playerKingRange; b.PlayerKingCd = c.playerKingCd;
            b.PlayerFlankHp = c.playerFlankHp; b.PlayerFlankDmg = c.playerFlankDmg; b.PlayerFlankRange = c.playerFlankRange; b.PlayerFlankCd = c.playerFlankCd;
            b.EnemyKingHp = c.enemyKingHp; b.EnemyKingDmg = c.enemyKingDmg; b.EnemyKingRange = c.enemyKingRange; b.EnemyKingCd = c.enemyKingCd;
            b.EnemyFlankHp = c.enemyFlankHp; b.EnemyFlankDmg = c.enemyFlankDmg; b.EnemyFlankRange = c.enemyFlankRange; b.EnemyFlankCd = c.enemyFlankCd;
            b.FlankX = c.flankX; b.FlankZ = c.flankZ; b.KingZ = c.kingZ;
            b.UseSideboatsAsFlanks = c.useSideboatsAsFlanks;
            b.PlayerSideboatHp = c.playerSideboatHp; b.PlayerSideboatDmg = c.playerSideboatDmg; b.PlayerSideboatRange = c.playerSideboatRange; b.PlayerSideboatCd = c.playerSideboatCd;
            b.EnemySideboatHp = c.enemySideboatHp; b.EnemySideboatDmg = c.enemySideboatDmg; b.EnemySideboatRange = c.enemySideboatRange; b.EnemySideboatCd = c.enemySideboatCd;
            b.SideboatOffsetX = c.sideboatOffsetX; b.SideboatForwardOffset = c.sideboatForwardOffset;
            b.BeaconProgressRate = c.beaconProgressRate; b.BeaconCaptureThreshold = c.beaconCaptureThreshold;
            b.BeaconCountRx = c.beaconCountRx; b.BeaconCountRz = c.beaconCountRz; b.BeaconCountRadius = c.beaconCountRadius;
            b.TidalSpeed = c.tidalSpeed; b.TidalHitHalfWidth = c.tidalHitHalfWidth; b.TidalLifeOriginal = c.tidalLifeOriginal;
            b.TidalLifeFullArena = c.tidalLifeFullArena; b.TidalRemovalZ = c.tidalRemovalZ;
            b.KrakenRingFactor = c.krakenRingFactor; b.KrakenDamageFactor = c.krakenDamageFactor; b.KrakenHitRadius = c.krakenHitRadius;
            b.KrakenProjectileSpeed = c.krakenProjectileSpeed; b.SpellFallDelay = c.spellFallDelay;
            b.FixTidalWaveFullArena = c.fixTidalWaveFullArena; b.FixCodexCountComputed = c.fixCodexCountComputed; b.FixSpellFallDelay = c.fixSpellFallDelay;
            b.BeaconSiegeEnabled = c.beaconSiegeEnabled; b.BeaconSiegeBonusElixir = c.beaconSiegeBonusElixir; b.BeaconSiegeHoldSeconds = c.beaconSiegeHoldSeconds;
            b.BeaconBonusAppliesToAi = c.beaconBonusAppliesToAi;
            b.DualShotEnabled = c.dualShotEnabled; b.DualShotDamageFactor = c.dualShotDamageFactor;
            b.ShellArmorEnabled = c.shellArmorEnabled; b.ShellArmorReduction = c.shellArmorReduction;
            b.KrakenPullEnabled = c.krakenPullEnabled; b.KrakenPullDistance = c.krakenPullDistance;
            b.ExplodeOnFirstAttackEnabled = c.explodeOnFirstAttackEnabled;
            b.QuestsReset24h = c.questsReset24h; b.QuestResetHours = c.questResetHours;
            return b;
        }
    }

    public static class CardDatabase
    {
        public static readonly IReadOnlyList<CardData> All = new List<CardData>
        {
            CardData.Spawn("skelly_crew","Skeleton Crew","SK",2,Terrain.Water,UnitRole.Swarm,110,38,36,76,0.95f,count:3),
            CardData.Spawn("buccaneer","Buccaneer","BU",3,Terrain.Water,UnitRole.Ranged,310,76,165,62,1.1f,proj:ProjKind.Bullet),
            CardData.Spawn("musketeer","Musketeer","MU",4,Terrain.Water,UnitRole.Ranged,340,118,215,54,1.3f,proj:ProjKind.Bullet,dualShot:true),
            CardData.Spawn("pirate_archer","Pirate Archer","PA",4,Terrain.Water,UnitRole.Ranged,300,130,235,54,1.4f,proj:ProjKind.Arrow,muzzleOffset:40f),
            CardData.Spawn("duck_musketeer","Duck Musketeer","DM",4,Terrain.Water,UnitRole.Ranged,330,120,215,56,1.25f,proj:ProjKind.Bullet,muzzleOffset:30f),
            CardData.Spawn("sea_witch","Sea Witch","SW",5,Terrain.Water,UnitRole.Ranged,420,92,190,50,1.45f,proj:ProjKind.Orb,splash:55),
            CardData.Spawn("parrot_bomb","Parrot Bomber","PB",2,Terrain.Air,UnitRole.Air,160,145,48,98,1.1f,splash:65),
            CardData.Spawn("bomber_parrots","Bomber Parrots","BMB",4,Terrain.Air,UnitRole.Air,300,175,58,106,1.8f,count:3,splash:65,visualScale:0.85f,kingGunboatsOnly:true),
            CardData.Spawn("gull_gliders","Gull Gliders","GG",3,Terrain.Air,UnitRole.Swarm,95,44,52,105,0.9f,count:3),
            CardData.Spawn("bat_corsairs","Bat Corsairs","BC",3,Terrain.Air,UnitRole.Swarm,105,52,42,96,0.85f,count:3),
            CardData.Spawn("kite_sniper","Kite Sniper","KS",4,Terrain.Air,UnitRole.Ranged,250,102,220,64,1.25f,proj:ProjKind.Bullet),
            CardData.Spawn("pelican_drop","Pelican Drop","PD",4,Terrain.Air,UnitRole.Tank,490,85,55,72,1.2f,deathSpawn:"skelly_crew",visualScale:1.2f),
            CardData.Spawn("trained_shark","Trained Shark","TS",3,Terrain.Water,UnitRole.Melee,460,105,46,92,1.0f),
            CardData.Spawn("dolphin_rider","Dolphin Rider","DR",4,Terrain.Water,UnitRole.Melee,680,125,52,96,1.05f),
            CardData.Spawn("shark_dragon","Shark Dragon","SD",5,Terrain.Water,UnitRole.Tank,1200,155,54,78,1.15f,splash:60,muzzleOffset:50f),
            CardData.Spawn("megalodon","Megalodon","MEG",6,Terrain.Water,UnitRole.Tank,1750,210,68,58,1.35f,splash:82,visualScale:1.15f),
            CardData.Spawn("barrel_float","Barrel Floaters","BF",2,Terrain.Water,UnitRole.Swarm,135,48,40,78,1.0f,count:3),
            CardData.Spawn("croc_raider","Croc Raider","CR",4,Terrain.Water,UnitRole.Tank,740,112,48,60,1.2f,visualScale:1.25f),
            CardData.Spawn("surf_goblin","Surf Goblin","SG",2,Terrain.Water,UnitRole.Melee,175,165,36,120,0.8f,splash:50),
            CardData.Spawn("triton_merc","Triton Merc","TM",4,Terrain.Water,UnitRole.Ranged,430,84,175,65,1.25f,proj:ProjKind.Orb,slow:0.35f),
            CardData.Spawn("turtle_shield","Turtle Shield","TU",3,Terrain.Water,UnitRole.Tank,690,68,130,46,1.4f,proj:ProjKind.Cannon,shellArmor:true,visualScale:1.2f),
            CardData.Spawn("reef_giant","Reef Giant","RG",6,Terrain.Water,UnitRole.Tank,1650,165,52,40,1.5f,splash:70,visualScale:1.55f),
            CardData.Spawn("cannon_post","Cannon Post","CP",3,Terrain.Island,UnitRole.Building,620,115,210,0,1.15f,proj:ProjKind.Cannon,splash:45,lifeT:26),
            CardData.Spawn("harpoon_ballista","Harpoon Post","HP",3,Terrain.Island,UnitRole.Building,560,96,245,0,1.0f,proj:ProjKind.Bullet,lifeT:28),
            CardData.Spawn("pirate_mortar","Island Mortar","IM",4,Terrain.Island,UnitRole.Building,680,185,290,0,2.2f,proj:ProjKind.Cannon,splash:85,lifeT:30),
            CardData.Spawn("wooden_dock","Repair Dock","RD",2,Terrain.Island,UnitRole.Building,520,0,0,0,2.0f,healAura:28,lifeT:24),
            CardData.Spawn("pirate_ship","Pirate Sloop","PS",4,Terrain.Water,UnitRole.Ship,920,115,195,52,1.35f,proj:ProjKind.Cannon,splash:48,visualScale:1.15f),
            CardData.Spawn("powder_barge","Powder Barge","PB2",3,Terrain.Water,UnitRole.Ship,410,320,44,88,1.0f,splash:105),
            CardData.Spawn("sea_mines","Sea Mines","SM",3,Terrain.Water,UnitRole.Swarm,130,240,60,0,1.0f,count:3,splash:95,mine:true),
            CardData.Spawn("armored_galleon","War Galleon","WG",6,Terrain.Water,UnitRole.Ship,1580,150,215,39,1.45f,proj:ProjKind.Cannon,splash:65,dualShot:true,visualScale:1.35f),
            CardData.Spell("tidal_wave","Tidal Wave","TW",3,155,130,kb:65,slow:0.45f),
            CardData.Spell("powder_barrel","Powder Keg","PK",2,225,95,burn:2.5f),
            CardData.Spell("iron_anchor","Iron Anchor","IA",3,265,90,stun:1.4f),
            CardData.Spell("broadside_battery","Broadside Battery","BB",4,360,110,kb:25f),
            CardData.Spell("sea_kraken","Sea Kraken","SK2",6,360,155,stun:1.7f,pull:45,tentacles:5),
        };

        private static readonly Dictionary<string, CardData> ById = BuildIndex();
        private static Dictionary<string, CardData> BuildIndex()
        {
            var d = new Dictionary<string, CardData>();
            foreach (var c in All) d[c.Id] = c;
            return d;
        }

        public static CardData Get(string id) => ById.TryGetValue(id, out var c) ? c : All[0];
        public static bool Has(string id) => ById.ContainsKey(id);
        public static float LevelScale(int level, BalanceData b) => 1f + b.LevelScalePerLevel * Math.Max(0, level - 1);
        public static float AvgElixir(IEnumerable<string> deck)
        {
            float s = 0f; int n = 0;
            foreach (var id in deck) { s += Get(id).Cost; n++; }
            return n == 0 ? 0f : s / n;
        }

        public static readonly string[] DefaultDeck = { "parrot_bomb", "trained_shark", "reef_giant", "pirate_ship", "cannon_post", "iron_anchor", "tidal_wave", "skelly_crew" };

        public static readonly (string Id, string Name, string[] Cards)[] Presets =
        {
            ("balanced", "Balanced", DefaultDeck),
            ("rush", "Rush", new[] { "skelly_crew", "bomber_parrots", "gull_gliders", "surf_goblin", "barrel_float", "powder_barge", "bat_corsairs", "tidal_wave" }),
            ("siege", "Siege", new[] { "reef_giant", "armored_galleon", "pirate_mortar", "cannon_post", "pirate_archer", "wooden_dock", "broadside_battery", "musketeer" }),
            ("kraken", "Kraken", new[] { "sea_kraken", "sea_witch", "triton_merc", "tidal_wave", "iron_anchor", "powder_barrel", "turtle_shield", "shark_dragon" }),
        };

        /// <summary>Locked codex entries copied from CODEX_EXTRA in the HTML (60 names).</summary>
        public static readonly string[] CodexExtra =
        {
            "Parrot Scout","Shark Baiter","Bombardier Monkey","Heavy Deckhand","Pegleg Grenadier","Siren Callers","Ghost Corsair","Watchtower","Treasure Skiff","Boarding Raft",
            "Cutlass Duelist","Gunner Monkey","Quartermaster","Ghostly Deckhand","Rumbling Brute","Hammerhead Shark","Electric Eel Swarm","Giant Crab","Sea Turtle Bomber","Deep Sea Angler",
            "Albatross Glider","Firefly Swarm","Hot Air Skiff","Flying Fish Raiders","Batwing Scout","Swivel Gun","Torpedo Launcher","Fire Ship","Smuggler Sloop","Command Flagship",
            "Tornado Vortex","Depth Charge","Barnacle Curse","Gold Rush","Maelstrom","Deck Swabber","Boarding Pirate","Lookout Sniper","Voodoo Shaman","Cannoneer Brigade",
            "Tentacle Swarm","Narwhal Piercer","Chum Chugger","Sea Serpent","Mud Skipper","Storm Eagle","Parrot Squadron","Pegasus Seahorse","Barrel Balloon","Ghost Bat",
            "Treasure Vault","Net Launcher","Ramming Galley","Mortar Raft","Ghost Ship","Fog Bank","Lightning Strike","Rum Rush","Whirlpool Trap","Mutiny"
        };

        /// <summary>Fix 2: total card count computed from data (HTML wrongly hard-coded 75).</summary>
        public static int TotalCardCount => All.Count + CodexExtra.Length;

        public static CardData FromDefinition(CardDefinition d)
        {
            if (d == null) return All[0];
            return new CardData
            {
                Id = d.cardId, Name = d.cardName, ShortLabel = d.shortLabel, Cost = d.cost, Count = MathfMax(1, d.count),
                Terrain = d.terrain, Role = d.role, Hp = d.hp, Dmg = d.dmg, Range = d.range, Speed = d.speed, AtkCd = d.atkCd,
                Proj = d.proj, Splash = d.splash, Slow = d.slow, Burn = d.burn, Stun = d.stun, Kb = d.kb, Radius = d.radius,
                Tentacles = d.tentacles, Pull = d.pull, DualShot = d.dualShot, ShellArmor = d.shellArmor,
                TargetsKingGunboats = d.targetsKingGunboats, Mine = d.mine, MuzzleOffset = d.muzzleOffset,
                HealAura = d.healAura, LifeT = d.lifeT, DeathSpawn = d.deathSpawn, VisualScale = d.visualScale
            };
        }
        private static int MathfMax(int a, int b) => a < b ? b : a;
    }
}
