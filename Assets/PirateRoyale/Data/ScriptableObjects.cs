using System;
using UnityEngine;

namespace PirateRoyale.Data
{
    public enum Side { Player, Enemy }
    public enum Terrain { Water, Air, Island, Spell }
    public enum UnitRole { Swarm, Ranged, Air, Melee, Tank, Building, Ship, Spell, King, Flank }
    // Keep existing values stable: Shot events and saved diagnostic output use
    // these integer values. WaterJelly is appended for the Shark Dragon's
    // anti-air attack and FireBreath for the Dragon Turtle's fire attack.
    public enum ProjKind { None, Bullet, Orb, Cannon, Arrow, WaterJelly, FireBreath }
    public enum MatchMode { Standard, BeaconSiege }
    public enum AiTierId { Sailor, Corsair, Admiral }

    [CreateAssetMenu(menuName = "PirateRoyale/Card Definition", fileName = "Card")]
    public class CardDefinition : ScriptableObject
    {
        public string cardId;
        public string cardName;
        public int cost;
        public Terrain terrain;
        public UnitRole role;
        public int count = 1;
        public float hp;
        public float dmg;
        public float range;
        public float speed;
        public float atkCd = 1f;
        public ProjKind proj;
        public float splash;
        public float slow;          // slow amount carried by hits (>0 = applies slow)
        public float burn;          // burn duration seconds (spells)
        public float stun;          // stun duration seconds (spells)
        public float kb;            // knockback (tidal wave)
        public float radius;        // spell radius
        public int tentacles;       // kraken
        public float pull;          // kraken pull distance (flag-gated in sim)
        public bool dualShot;
        public bool shellArmor;
        [Tooltip("Bomber Parrots: target only the enemy King and gunboats (arena Flank ships), ignoring all intermediary troops/buildings.")]
        public bool targetsKingGunboats;
        [Tooltip("Sea Mines: stationary proximity mine — detonates when an enemy comes within range (trigger radius); blast radius = splash, blast damage = dmg.")]
        public bool mine;
        public float muzzleOffset; // projectile spawn offset toward target (HTML units)
        public float healAura;
        public float lifeT;         // 0 = no lifetime limit
        public string deathSpawn;
        public float visualScale = 1f;
        public string shortLabel = "?"; // 2-3 char label used instead of emoji
        public Color bodyColor = Color.white;
    }

    [CreateAssetMenu(menuName = "PirateRoyale/Deck Preset", fileName = "DeckPreset")]
    public class DeckPreset : ScriptableObject
    {
        public string presetId;
        public string presetName;
        public string[] cardIds = Array.Empty<string>();
    }

    [CreateAssetMenu(menuName = "PirateRoyale/AI Tier", fileName = "AiTier")]
    public class AiTier : ScriptableObject
    {
        public AiTierId tier;
        public string tierName;
        public float regen = 0.34f;
        public float thinkInterval = 3.3f;
        public float firstThinkDelay = 2.0f;
    }

    /// <summary>All tunable balance numbers + fix/feature flags. Mirrored by Core.BalanceData.</summary>
    [CreateAssetMenu(menuName = "PirateRoyale/Balance Config", fileName = "BalanceConfig")]
    public class BalanceConfig : ScriptableObject
    {
        [Header("Match")]
        public float matchDuration = 180f;
        public float suddenDeathDuration = 30f;
        public float startElixir = 5f;
        public float maxElixir = 10f;
        public float playerRegen = 0.38f;
        public float playerOvertimeRegen = 0.72f;
        public float beaconBonusElixir = 0.08f;
        public float aiRegenSailor = 0.34f;
        public float aiRegenCorsair = 0.39f;
        public float aiRegenAdmiral = 0.44f;
        public float aiOvertimeMultiplier = 1.8f;
        public float aiFirstThinkDelay = 2.0f;
        public float aiThinkSailor = 3.3f;
        public float aiThinkCorsair = 2.5f;
        public float aiThinkAdmiral = 1.8f;

        [Header("Deployment")]
        public float playerDeployMinZ = 0f;
        public float enemyDeployMaxZ = 0f;
        public float islandDeployRx = 105f;
        public float islandDeployRz = 58f;
        public float islandDeployRadius = 1.05f;
        [Header("Middle Island Collision (manually selectable)")]
        [Tooltip("Collision ellipse centre (HTML units) and radii, fitted to the IslandGroup island mesh waterline footprint (centre ~(15,0), radii ~(220,142)). Overridden by the ArenaView island-collider inspector sliders when enabled there (live in Play Mode).")]
        public float islandCollideCx = 15f, islandCollideCz = 7f;
        public float islandCollideRx = 213f, islandCollideRz = 124f;
        [Tooltip("Troops steer around the island inside collide-radii + this margin.")]
        public float islandAvoidMargin = 18f;
        [Tooltip("Dolphin Rider's full dolphin-and-rider visual clearance in HTML units. Covers the nose and boy; affects troop separation only, not deployment spacing.")]
        public float dolphinCollisionRadius = 82f;
        [Header("Dolphin Rider Jump")]
        [Tooltip("How long Dolphin Rider stays airborne while clearing a mine or friendly troop.")]
        public float dolphinJumpDuration = 0.72f;
        [Tooltip("Cooldown after a Dolphin Rider jump before it can jump again.")]
        public float dolphinJumpCooldown = 0.55f;
        [Tooltip("Extra forward look-ahead, in HTML units, used to start a jump before contact.")]
        public float dolphinJumpTriggerDistance = 24f;
        [Tooltip("Maximum sideways miss from the Dolphin Rider's travel line for a jump obstacle.")]
        public float dolphinJumpLaneWidth = 58f;
        [Tooltip("Megalodon's visual hull clearance in HTML units (exact snout tip at peak bite lunge). Used by troop/ship separation, attack distance, and island avoidance.")]
        public float megalodonCollisionRadius = 132f;
        [Tooltip("Dragon Turtle's visual hull clearance in HTML units (shell + head envelope). Used by troop/ship separation, island clearance, and attack distance so hulls never overlap.")]
        public float dragonTurtleCollisionRadius = 55f;
        public float deployBoundX = 400f;
        public float deployBoundZ = 480f;
        public float groupOffsetX = 34f;
        public float groupOffsetAltZ = 12f;
        public float firstAttackDelay = 0.35f;
        public float levelScalePerLevel = 0.1f;

        [Header("Combat")]
        public float projectileSpeed = 460f;
        public float projectileHitSlack = 14f;
        public float defaultProjectileSplash = 32f;
        public float meleeSplashFactor = 0.55f;
        public float slowDuration = 2.2f;
        public float slowSpeedFactor = 0.55f;
        public float burnDps = 24f;
        public float tankStunDamageFactor = 0.85f;
        public float healAuraRadius = 150f;
        public float goalZPlayer = -400f;
        public float goalZEnemy = 400f;
        public float laneX = 210f;
        public float aiLaneJitter = 35f;
        public float aiDeployZ = -240f;
        public float aiIslandZ = 0f;
        public float aiSpellZ = 220f;

        [Header("Arena ships (HP/dmg/range/cd)")]
        public float playerKingHp = 2800f, playerKingDmg = 145f, playerKingRange = 245f, playerKingCd = 1.25f;
        public float playerFlankHp = 1650f, playerFlankDmg = 105f, playerFlankRange = 215f, playerFlankCd = 1.35f;
        public float enemyKingHp = 2800f, enemyKingDmg = 140f, enemyKingRange = 245f, enemyKingCd = 1.3f;
        public float enemyFlankHp = 1650f, enemyFlankDmg = 100f, enemyFlankRange = 215f, enemyFlankCd = 1.4f;
        public float flankX = 245f, flankZ = 335f, kingZ = 420f;

        [Header("Sideboats beside the king (replaces the full flank ships when on)")]
        [Tooltip("On: each king gets two small sideboats lashed beside its hull instead of two full flank ships. Off: legacy full flank ships at flankX/flankZ.")]
        public bool useSideboatsAsFlanks = true;
        public float playerSideboatHp = 1100f, playerSideboatDmg = 80f, playerSideboatRange = 200f, playerSideboatCd = 1.25f;
        public float enemySideboatHp = 1100f, enemySideboatDmg = 75f, enemySideboatRange = 200f, enemySideboatCd = 1.3f;
        [Tooltip("HTML units sideways from the king centre, and how far toward the enemy from the king line.")]
        public float sideboatOffsetX = 215f, sideboatForwardOffset = 15f;

        [Header("Beacon")]
        public float beaconProgressRate = 24f;
        public float beaconCaptureThreshold = 60f;
        public float beaconCountRx = 115f;
        public float beaconCountRz = 70f;
        public float beaconCountRadius = 1.1f;

        [Header("Spells")]
        public float tidalSpeed = 420f;
        public float tidalHitHalfWidth = 85f;
        public float tidalLifeOriginal = 1.0f;
        public float tidalLifeFullArena = 2.05f;
        public float tidalRemovalZ = 680f;
        public float krakenRingFactor = 0.5f;
        public float krakenDamageFactor = 1.3f;
        public float krakenHitRadius = 55f;
        public float krakenProjectileSpeed = 520f;
        public float spellFallDelay = 0.4f;

        [Header("Fixes (HTML bugs)")]
        public bool fixTidalWaveFullArena = true;
        public bool fixCodexCountComputed = true;
        public bool fixSpellFallDelay = true;

        [Header("Finished features")]
        public bool beaconSiegeEnabled = true;
        public float beaconSiegeBonusElixir = 0.15f;
        public float beaconSiegeHoldSeconds = 60f;
        public bool beaconBonusAppliesToAi = true;
        public bool dualShotEnabled = true;
        public float dualShotDamageFactor = 0.6f;
        public bool shellArmorEnabled = true;
        public float shellArmorReduction = 0.20f;
        public bool krakenPullEnabled = true;
        public float krakenPullDistance = 45f;
        public bool explodeOnFirstAttackEnabled = true;
        public bool questsReset24h = true;
        public float questResetHours = 24f;
    }
}
