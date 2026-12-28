using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.Services;

namespace PirateRoyale.Tests
{
    public class MatchSimTests
    {
        private static MatchSim NewSim(BalanceData bal = null, uint seed = 7, MatchMode mode = MatchMode.Standard,
            AiTierId tier = AiTierId.Sailor, string[] enemyDeck = null)
        {
            var sim = new MatchSim(bal ?? BalanceData.Default, CardDatabase.DefaultDeck, enemyDeck, seed, mode, tier);
            sim.PlayerElixir = 10f; sim.EnemyElixir = 10f;
            return sim;
        }

        private static void StepSec(MatchSim sim, float sec)
        {
            int n = (int)Math.Round(sec / MatchSim.TickDt);
            for (int i = 0; i < n; i++) sim.Tick();
        }

        private static Entity Find(MatchSim sim, string cardId, Side side)
            => sim.Entities.FirstOrDefault(e => e.CardId == cardId && e.Side == side && e.Hp > 0);

        private static string[] Eight(string id) => Enumerable.Repeat(id, 8).ToArray();

        /// <summary>Manual island-terrain fixture entity (no island cards
        /// remain in the roster): lets dragon-island targeting logic keep
        /// coverage without a deployable island card.</summary>
        private static Entity IslandFixture(MatchSim sim, int id = 90001)
        {
            var e = new Entity
            {
                Id = id, CardId = "island_fixture", Side = Side.Enemy, Role = UnitRole.Building,
                TerrainType = Terrain.Island, X = sim.Bal.IslandCollideCx, Z = sim.Bal.IslandCollideCz,
                Hp = 620f, MaxHp = 620f, Dmg = 0f, Range = 0f, Speed = 0f, AtkCd = 1f, Cd = 0f, LifeT = 9999f
            };
            sim.Entities.Add(e);
            return e;
        }

        /// <summary>Balance with a small sandbox island ellipse. Combat /
        /// spell tests deploy troops near the centre (e.g. (0, +/-100))
        /// for engagement geometry; the shipped default island ellipse is
        /// fitted to the island mesh (222x130) and would swallow those
        /// spawn points. Island-specific tests use the real defaults.</summary>
        private static BalanceData SmallIslandBal()
        {
            var b = BalanceData.Default;
            b.IslandCollideCx = 0f; b.IslandCollideCz = 0f;
            b.IslandCollideRx = 60f; b.IslandCollideRz = 40f;
            return b;
        }

        [Test] public void Elixir_RegenAndCap()
        {
            var sim = NewSim();
            sim.PlayerElixir = 5f;
            StepSec(sim, 10f);
            Assert.That(sim.PlayerElixir, Is.EqualTo(8.8f).Within(0.05f));
            StepSec(sim, 10f);
            Assert.That(sim.PlayerElixir, Is.EqualTo(10f));
        }

        [Test] public void Elixir_OvertimeRate()
        {
            var sim = NewSim();
            sim.TimeRemaining = 59f; sim.PlayerElixir = 0f;
            StepSec(sim, 10f);
            Assert.That(sim.Overtime, Is.True);
            Assert.That(sim.PlayerElixir, Is.EqualTo(7.2f).Within(0.1f));
        }

        [Test] public void Elixir_BeaconBonus_PlayerAndAi()
        {
            var sim = NewSim(enemyDeck: Eight("megalodon")); // 6-cost: AI never affords a deploy in 10s at 0.42/s
            sim.PlayerElixir = 0f; sim.EnemyElixir = 0f; sim.BeaconOwner = Side.Enemy;
            StepSec(sim, 10f);
            Assert.That(sim.PlayerElixir, Is.EqualTo(3.8f).Within(0.08f), "player no enemy-beacon bonus");
            Assert.That(sim.EnemyElixir, Is.EqualTo(4.2f).Within(0.08f), "AI gets beacon bonus (finished feature)");
        }

        [Test] public void Elixir_BeaconSiegeBonus()
        {
            var sim = NewSim(mode: MatchMode.BeaconSiege, enemyDeck: Eight("sea_mines"));
            sim.PlayerElixir = 0f; sim.BeaconOwner = Side.Player; sim.EnemyElixir = 0f;
            StepSec(sim, 10f);
            Assert.That(sim.PlayerElixir, Is.EqualTo(5.3f).Within(0.08f));
        }

        [Test] public void Deploy_Zones()
        {
            var sim = NewSim(SmallIslandBal());
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 0f, -200f, -1, out var f1), Is.False);
            Assert.That(f1, Is.EqualTo(DeployFail.InvalidTerrain));
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 0f, 100f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 0f, 0f, -1, out var f2), Is.False);
            Assert.That(f2, Is.EqualTo(DeployFail.InvalidTerrain), "water troop cannot deploy on the middle island");
            Assert.That(sim.TryDeploy(Side.Player, "tidal_wave", 0f, -600f, -1, out _), Is.True, "spells anywhere");
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, 200f, -1, out _), Is.False);
        }

        [Test] public void Deploy_BoundsClampAndGroupOffsets()
        {
            var sim = NewSim();
            Assert.That(sim.TryDeploy(Side.Player, "sea_mines", 395f, 0f, -1, out _), Is.True);
            var xs = sim.Entities.Where(e => e.CardId == "sea_mines").Select(e => e.X).ToList();
            Assert.That(xs.Count, Is.EqualTo(3));
            Assert.That(xs.Max(), Is.EqualTo(400f));
            Assert.That(xs.Distinct().Count(), Is.GreaterThan(1), "group offsets spread units");
        }

        [Test] public void CardCycle_HandQueue()
        {
            var sim = NewSim();
            Assert.That(sim.Hand.ToArray(), Is.EqualTo(new[] { "dolphin_rider", "shark_dragon", "pirate_archer", "duck_musketeer" }));
            Assert.That(sim.NextCardId, Is.EqualTo("bomber_parrots"));
            Assert.That(sim.TryPlayHandSlot(0, 0f, 200f, out _), Is.True);
            Assert.That(sim.Hand[0], Is.EqualTo("bomber_parrots"));
            Assert.That(sim.Queue[sim.Queue.Count - 1], Is.EqualTo("dolphin_rider"));
            Assert.That(sim.NextCardId, Is.EqualTo("sea_mines"));
        }

        [Test] public void Combat_MeleeSplash55()
        {
            var sim = NewSim(SmallIslandBal());
            sim.TryDeploy(Side.Player, "shark_dragon", 200f, 20f, -1, out _);
            // Body-radius troops only: hull-unit separation (96+) would
            // always exceed the 60 splash radius around a dolphin primary.
            sim.TryDeploy(Side.Enemy, "pirate_archer", 215f, -15f, -1, out _);
            sim.TryDeploy(Side.Enemy, "duck_musketeer", 245f, -5f, -1, out _);
            var gob = Find(sim, "shark_dragon", Side.Player);
            var primary = Find(sim, "pirate_archer", Side.Enemy);
            var secondary = Find(sim, "duck_musketeer", Side.Enemy);
            float p0 = primary.Hp, s0 = secondary.Hp;
            primary.Speed = 0f; primary.Dmg = 0f;
            secondary.Speed = 0f; secondary.Dmg = 0f;
            for (int i = 0; i < 120 && !gob.HasAttacked; i++) sim.Tick();
            Assert.That(gob.HasAttacked, Is.True,
                $"dragon attacked (dragon=({gob.X:F0},{gob.Z:F0}) primary=({primary.X:F0},{primary.Z:F0}) secondary=({secondary.X:F0},{secondary.Z:F0}) hp={gob.Hp:F0}/{gob.MaxHp:F0} cd={gob.Cd:F2} stun={gob.StunT:F2})");
            Assert.That(p0 - primary.Hp, Is.EqualTo(155f).Within(2f), "full bite damage to primary");
            Assert.That(s0 - secondary.Hp, Is.EqualTo(155f * 0.55f).Within(4f),
                $"55% splash to nearby secondary (dragon=({gob.X:F0},{gob.Z:F0}) primary=({primary.X:F0},{primary.Z:F0}) secondary=({secondary.X:F0},{secondary.Z:F0}))");
        }

        [Test] public void Combat_TankStunReduction()
        {
            var sim = NewSim(SmallIslandBal());
            sim.TryDeploy(Side.Enemy, "megalodon", 0f, -100f, -1, out _);
            var mega = Find(sim, "megalodon", Side.Enemy);
            float c0 = mega.Hp;
            sim.ApplyDamage(Side.Player, mega, 100f, stun: 1f);
            Assert.That(c0 - mega.Hp, Is.EqualTo(85f).Within(0.5f), "Tank takes 85% damage while stunned");
        }

        [Test] public void Combat_SlowStunBurnStatus()
        {
            var sim = NewSim();
            sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -260f, -1, out _); // straight at the player king, clear of own ships (separation)
            // Freeze the AI: its deck is a seeded shuffle of CardDatabase.All,
            // so AI deploys (and separation pushes) must not perturb this test.
            sim.EnemyElixir = 0f; sim.EnemyAiCd = 999f;
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            float z0 = shark.Z;
            sim.ApplyDamage(Side.Player, shark, 0f, slow: 0.35f);
            Assert.That(shark.SlowT, Is.GreaterThan(2f));
            StepSec(sim, 1f);
            float slowed = shark.Z - z0;
            Assert.That(slowed, Is.EqualTo(96f * 0.55f).Within(4f));

            sim.ApplyDamage(Side.Player, shark, 0f, burn: 2f);
            float hp0 = shark.Hp;
            StepSec(sim, 1f);
            float burned = hp0 - shark.Hp;
            Assert.That(burned, Is.InRange(20f, 30f), "burn ~24/s");

            sim.ApplyDamage(Side.Player, shark, 0f, stun: 1f);
            float z1 = shark.Z; float cd1 = shark.Cd;
            StepSec(sim, 0.5f);
            Assert.That(shark.Z, Is.EqualTo(z1), "stun skips update");
            Assert.That(shark.Cd, Is.EqualTo(cd1));
        }

        [Test] public void Combat_ShipsIgnoreBurnAndStun()
        {
            var sim = NewSim();
            var king = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Player);
            float hp0 = king.Hp;
            sim.ApplyDamage(Side.Enemy, king, 10f, stun: 2f, burn: 2f);
            Assert.That(king.StunT, Is.EqualTo(0f));
            StepSec(sim, 1f);
            Assert.That(king.Hp, Is.EqualTo(hp0 - 10f).Within(30f), "no burn tick on ships (enemy may shoot)");
        }





        [Test] public void Beacon_CaptureProgress()
        {
            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            // No island-terrain cards remain; air units fly over the island
            // and still count toward beacon presence at the centre.
            Assert.That(sim.TryDeploy(Side.Player, "bomber_parrots", -200f, 150f, -1, out _), Is.True);
            foreach (var b in sim.Entities.Where(e => e.CardId == "bomber_parrots"))
            { b.Speed = 0f; b.Dmg = 0f; b.X = 0f; b.Z = 0f; }
            StepSec(sim, 1f);
            Assert.That(sim.BeaconProg, Is.InRange(20f, 28f));
            StepSec(sim, 2f);
            Assert.That(sim.BeaconOwner, Is.EqualTo(Side.Player));
            Assert.That(sim.BeaconProg, Is.LessThanOrEqualTo(100f));
        }

        [Test] public void Deploy_BeyondMiddleLineLockedUntilFlankDestroyed()
        {
            var bal = SmallIslandBal();
            var sim = NewSim(bal);
            var shark = CardDatabase.Get("dolphin_rider");

            // Base zones: own half only.
            Assert.That(sim.IsValidPosition(shark, -150f, -200f, Side.Player), Is.False, "player left pocket locked");
            Assert.That(sim.IsValidPosition(shark, 150f, -200f, Side.Player), Is.False, "player right pocket locked");
            Assert.That(sim.IsValidPosition(shark, 150f, 200f, Side.Player), Is.True, "player own side still open");
            Assert.That(sim.IsValidPosition(shark, -150f, 200f, Side.Enemy), Is.False, "enemy pocket locked");

            // Mid lines sit exactly at z=0 for both sides.
            Assert.That(sim.IsValidPosition(shark, 200f, -1f, Side.Player), Is.False, "player: z<0 locked");
            Assert.That(sim.IsValidPosition(shark, 200f, 1f, Side.Player), Is.True, "player: z>=0 open");
            Assert.That(sim.IsValidPosition(shark, 200f, 1f, Side.Enemy), Is.False, "enemy: z>0 locked");
            Assert.That(sim.IsValidPosition(shark, 200f, -1f, Side.Enemy), Is.True, "enemy: z<=0 open");

            // Destroy enemy LEFT gunboat (x<0 flank): only the left pocket opens.
            var leftBoat = sim.Entities.First(e => e.Role == UnitRole.Flank && e.Side == Side.Enemy && e.X < 0f);
            leftBoat.Hp = 0f;
            Assert.That(sim.IsValidPosition(shark, -150f, -200f, Side.Player), Is.True, "left pocket unlocked");
            Assert.That(sim.IsValidPosition(shark, 150f, -200f, Side.Player), Is.False, "right pocket still locked");
            Assert.That(sim.IsValidPosition(shark, -150f, -500f, Side.Player), Is.False,
                "pocket does not extend behind the enemy king line");
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -150f, -200f, -1, out var fail), Is.True,
                $"deploy into unlocked pocket works (fail={fail})");

            // Destroy the other flank too: whole enemy side opens.
            var rightBoat = sim.Entities.First(e => e.Role == UnitRole.Flank && e.Side == Side.Enemy && e.X > 0f);
            rightBoat.Hp = 0f;
            Assert.That(sim.IsValidPosition(shark, 150f, -200f, Side.Player), Is.True, "both flanks down: whole area");

            // Symmetric for the enemy: player flanks gate pockets on the player side.
            Assert.That(sim.IsValidPosition(shark, 150f, 200f, Side.Enemy), Is.False, "enemy right pocket locked");
            var pRight = sim.Entities.First(e => e.Role == UnitRole.Flank && e.Side == Side.Player && e.X > 0f);
            pRight.Hp = 0f;
            Assert.That(sim.IsValidPosition(shark, 150f, 200f, Side.Enemy), Is.True, "enemy right pocket unlocked by player right flank");
            Assert.That(sim.IsValidPosition(shark, -150f, 200f, Side.Enemy), Is.False, "enemy left pocket still locked");
        }

        [Test] public void Troops_SteerAroundMiddleIslandNeverInside()
        {
            var bal = BalanceData.Default;
            var sim = NewSim(bal, enemyDeck: Eight("sea_mines")); // no enemy troops interfering
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -40f, 200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.PlayerElixir = 0f;
            var unit = Find(sim, "dolphin_rider", Side.Player);
            Assert.That(unit, Is.Not.Null);

            float hx = bal.IslandCollideRx;
            float hz = bal.IslandCollideRz;
            bool crossed = false;
            for (int i = 0; i < 60 * 12 && unit.Hp > 0f; i++)
            {
                sim.Tick();
                float v = (unit.X / hx) * (unit.X / hx) + (unit.Z / hz) * (unit.Z / hz);
                Assert.That(v, Is.GreaterThanOrEqualTo(0.999f),
                    $"tick {i}: unit inside island at ({unit.X:F1},{unit.Z:F1})");
                if (unit.Z < -150f) { crossed = true; break; }
            }
            Assert.That(crossed, Is.True, "unit steered around the island and crossed to the enemy side");
        }

        [Test] public void ArenaKings_CloserTogetherThanBefore()
        {
            var bal = BalanceData.Default;
            var sim = NewSim(bal);
            var playerKing = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Player);
            var enemyKing = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy);
            float gap = playerKing.Z - enemyKing.Z;
            Assert.That(gap, Is.EqualTo(2f * bal.KingZ).Within(0.01f), "kings symmetric about centre");
            Assert.That(gap, Is.LessThan(1080f), "gap reduced from the old 1080 (kingZ 540)");
            Assert.That(gap, Is.GreaterThan(2f * bal.PlayerKingRange), "kings still out of each other's firing range at spawn");
            // Dependent lines keep their offsets from the king line.
            Assert.That(bal.GoalZEnemy, Is.EqualTo(bal.KingZ - 20f).Within(0.01f), "units walk to just short of the enemy king line");
            Assert.That(Math.Abs(bal.FlankZ - bal.KingZ), Is.EqualTo(85f).Within(0.01f), "legacy flank ships stay 85 forward of the king line");
            Assert.That(bal.DeployBoundZ, Is.LessThan(bal.KingZ + 120f), "deploy clamp tightened with the arena");
        }

        [Test] public void Sideboats_BesideKingWhenEnabled()
        {
            var bal = BalanceData.Default;
            Assert.That(bal.UseSideboatsAsFlanks, Is.True, "sideboats are the default option");
            Assert.That(bal.SideboatOffsetX, Is.GreaterThan(200f), "gunboats sit wider of the king than the old 180");
            var sim = NewSim(bal);
            foreach (var side in new[] { Side.Player, Side.Enemy })
            {
                var king = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == side);
                var boats = sim.Entities.Where(e => e.CardId == "sideboat" && e.Side == side).ToList();
                Assert.That(boats.Count, Is.EqualTo(2), $"{side}: two sideboats");
                Assert.That(boats.All(e => e.Role == UnitRole.Flank && e.IsShip), Is.True, "sideboats keep Flank role / ship crowns");
                Assert.That(boats.Select(e => e.X).OrderBy(x => x).ToArray(),
                    Is.EqualTo(new[] { king.X - bal.SideboatOffsetX, king.X + bal.SideboatOffsetX }), $"{side}: beside king hull (port/starboard)");
                float expectFwd = side == Side.Player ? king.Z - bal.SideboatForwardOffset : king.Z + bal.SideboatForwardOffset;
                Assert.That(boats.All(e => Math.Abs(e.Z - expectFwd) < 0.01f), Is.True, $"{side}: on king line, nudged toward arena");
                Assert.That(boats.All(e => e.MaxHp < king.MaxHp), Is.True, "sideboats are smaller than the king ship");
            }
            Assert.That(sim.Entities.Any(e => e.CardId == "flank_ship"), Is.False, "no full flank ships while sideboats on");
            var boat = sim.Entities.First(e => e.CardId == "sideboat" && e.Side == Side.Player);
            Assert.That(boat.MaxHp, Is.EqualTo(bal.PlayerSideboatHp));
            Assert.That(boat.Dmg, Is.EqualTo(bal.PlayerSideboatDmg));
        }

        [Test] public void Sideboats_OffRestoresFullFlankShips()
        {
            var bal = BalanceData.Default;
            bal.UseSideboatsAsFlanks = false;
            var sim = NewSim(bal);
            Assert.That(sim.Entities.Any(e => e.CardId == "sideboat"), Is.False);
            var flanks = sim.Entities.Where(e => e.CardId == "flank_ship" && e.Side == Side.Player).ToList();
            Assert.That(flanks.Count, Is.EqualTo(2));
            Assert.That(flanks.Select(e => e.X).OrderBy(x => x).ToArray(), Is.EqualTo(new[] { -bal.FlankX, bal.FlankX }));
            Assert.That(flanks.All(e => Math.Abs(e.Z - bal.FlankZ) < 0.01f && Math.Abs(e.MaxHp - bal.PlayerFlankHp) < 0.01f), Is.True);
        }

        [Test] public void Sideboats_FireAtEnemyInRangeOutsideKingRange()
        {
            var sim = NewSim(SmallIslandBal());
            var boat = sim.Entities.First(e => e.CardId == "sideboat" && e.Side == Side.Player && e.X > 0f);
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -100f, -1, out _), Is.True);
            var enemy = sim.Entities.First(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy);
            enemy.Speed = 0f;
            float hp0 = enemy.Hp;
            bool sawSideboatShot = false, sawKingShot = false;
            for (int i = 0; i < 240 && enemy.Hp >= hp0; i++)
            {
                enemy.X = boat.X + 80f; enemy.Z = boat.Z - 145f; enemy.Speed = 0f;
                sim.Tick();
                sawSideboatShot |= sim.Events.Any(ev => ev.Type == SimEventType.Shot && ev.AttackerCardId == "sideboat");
                sawKingShot |= sim.Events.Any(ev => ev.Type == SimEventType.Shot && ev.AttackerCardId == "king_ship");
            }
            Assert.That(sawSideboatShot, Is.True, "sideboat emits Shot events at in-range enemy");
            Assert.That(enemy.Hp, Is.LessThan(hp0), "sideboat damage is applied");
            Assert.That(sawKingShot, Is.False, "target stayed outside king range (isolated sideboat fire)");
        }

        [Test] public void Win_KingSunkEndsImmediately()
        {
            var sim = NewSim();
            var king = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy);
            sim.ApplyDamage(Side.Player, king, 99999f);
            sim.Tick();
            Assert.That(sim.Over, Is.True);
            Assert.That(sim.Outcome, Is.EqualTo(MatchOutcome.Victory));
            Assert.That(sim.PlayerCrowns, Is.EqualTo(1));
        }

        [Test] public void Win_TimerCrownsSuddenDeathTieLoses()
        {
            var sim = NewSim();
            var flank = sim.Entities.First(e => e.Role == UnitRole.Flank && e.Side == Side.Enemy);
            flank.Hp = 0f;
            sim.Tick();
            sim.TimeRemaining = 0.01f;
            sim.Tick();
            Assert.That(sim.Outcome, Is.EqualTo(MatchOutcome.Victory));

            var sim2 = NewSim();
            sim2.TimeRemaining = 0.01f;
            sim2.Tick();
            Assert.That(sim2.SuddenDeath, Is.True);
            Assert.That(sim2.TimeRemaining, Is.InRange(29f, 30f));
            sim2.TimeRemaining = 0.01f;
            sim2.Tick();
            Assert.That(sim2.Outcome, Is.EqualTo(MatchOutcome.Defeat), "tie at end of sudden death = player loses");
        }

        [Test] public void Win_BeaconSiegeHold()
        {
            var sim = NewSim(mode: MatchMode.BeaconSiege);
            sim.BeaconOwner = Side.Player; sim.BeaconHoldPlayer = 59.9f;
            StepSec(sim, 0.5f);
            Assert.That(sim.Over, Is.True);
            Assert.That(sim.Outcome, Is.EqualTo(MatchOutcome.Victory));
        }


        [Test] public void Spell_AnchorStuns()
        {
            var sim = NewSim(SmallIslandBal());
            sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -100f, -1, out _);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            sim.TryDeploy(Side.Player, "iron_anchor", 0f, -100f, -1, out _);
            StepSec(sim, 0.6f);
            Assert.That(shark.StunT, Is.GreaterThan(0.5f), "anchor stun 1.4s");
            Assert.That(shark.Hp, Is.LessThan(680f - 200f));
        }


        [Test] public void Spell_TidalWaveFullArenaFix()
        {
            var sim = NewSim();
            sim.TryDeploy(Side.Player, "tidal_wave", 0f, 0f, -1, out _);
            StepSec(sim, 1.2f);
            Assert.That(sim.Waves.Count, Is.EqualTo(1), "fix on: wave still travelling past mid-arena after 1.2s");
            Assert.That(sim.Waves[0].Z, Is.LessThan(-50f));

            var balOff = BalanceData.Default; balOff.FixTidalWaveFullArena = false;
            var sim2 = NewSim(balOff);
            sim2.TryDeploy(Side.Player, "tidal_wave", 0f, 0f, -1, out _);
            StepSec(sim2, 1.2f);
            Assert.That(sim2.Waves.Count, Is.EqualTo(0), "fix off: original 1.0s life");
        }

        [Test] public void Spell_TidalWave_DamagesOnlyEnemiesNotOwnShipsTroops()
        {
            Assert.That(BalanceData.Default.TidalHitHalfWidth, Is.EqualTo(85f), "widened hit band");

            var sim = NewSim(enemyDeck: Eight("sea_mines")); // AI can't afford interference casts
            sim.TryDeploy(Side.Player, "dolphin_rider", -350f, 100f, -1, out _);
            sim.TryDeploy(Side.Enemy, "dolphin_rider", -300f, -200f, -1, out _);
            foreach (var e in sim.Entities)
                if (!e.IsShip) e.Speed = 0f;

            var ownKing = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Player);
            var ownBoat = sim.Entities.First(e => e.CardId == "sideboat" && e.Side == Side.Player);
            var ownTroop = Find(sim, "dolphin_rider", Side.Player);
            var foeKing = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy);
            var foeBoat = sim.Entities.First(e => e.CardId == "sideboat" && e.Side == Side.Enemy);
            var foeTroop = Find(sim, "dolphin_rider", Side.Enemy);
            float ownTroopZ = ownTroop.Z;
            float foeTroopHp = foeTroop.Hp, foeBoatHp = foeBoat.Hp;

            // Player wave travels the arena: own advanced units stand in its path.
            sim.EnemyElixir = 0f; sim.PlayerElixir = 3f;
            Assert.That(sim.TryDeploy(Side.Player, "tidal_wave", 0f, 0f, -1, out _), Is.True);
            StepSec(sim, 2.5f);

            Assert.That(ownKing.Hp, Is.EqualTo(ownKing.MaxHp), "own king untouched by own tidal");
            Assert.That(ownBoat.Hp, Is.EqualTo(ownBoat.MaxHp), "own gunboat untouched");
            Assert.That(ownTroop.Hp, Is.EqualTo(ownTroop.MaxHp), "own troop in wave path untouched");
            Assert.That(ownTroop.Z, Is.EqualTo(ownTroopZ), "own troop not knocked back");

            Assert.That(foeTroop.Hp, Is.LessThan(foeTroopHp), "enemy troop damaged");
            Assert.That(foeBoat.Hp, Is.LessThan(foeBoatHp), "enemy gunboat damaged");

            // Mirror: enemy wave must not hurt enemy units, but hits the player king.
            foreach (var e in sim.Entities) e.Hp = e.MaxHp;
            sim.EnemyElixir = 3f; sim.PlayerElixir = 0f;
            Assert.That(sim.TryDeploy(Side.Enemy, "tidal_wave", 0f, 0f, -1, out _), Is.True);
            StepSec(sim, 2.5f);
            Assert.That(foeKing.Hp, Is.EqualTo(foeKing.MaxHp), "enemy king untouched by own tidal");
            Assert.That(ownKing.Hp, Is.LessThan(ownKing.MaxHp), "player king damaged by enemy tidal");
        }

        [Test] public void Units_CollideAndSeparate_NoPassThrough()
        {
            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            sim.PlayerElixir = 10f;
            sim.TryDeploy(Side.Player, "pirate_archer", 300f, 300f, -1, out _);
            sim.PlayerElixir = 10f;
            sim.TryDeploy(Side.Player, "duck_musketeer", 340f, 300f, -1, out _);
            sim.PlayerElixir = 10f;
            sim.TryDeploy(Side.Player, "dolphin_rider", 300f, 200f, -1, out _);
            sim.EnemyElixir = 0f; sim.PlayerElixir = 0f;
            var a = sim.Entities.First(e => e.CardId == "pirate_archer" && e.Side == Side.Player);
            var b = sim.Entities.First(e => e.CardId == "duck_musketeer" && e.Side == Side.Player);
            var ship = sim.Entities.First(e => e.CardId == "dolphin_rider" && e.Side == Side.Player);
            foreach (var e in new[] { a, b, ship }) e.Speed = 0f;

            // Force overlaps (direct placement bypasses deploy validity).
            a.X = 300f; a.Z = 300f; b.X = 310f; b.Z = 300f;       // troop-troop: dist 10 < 28
            ship.X = 300f; ship.Z = 290f;                        // hull-troop: dist 10 < 82+14 nose/body contact
            StepSec(sim, 0.5f);

            Assert.That(MatchSim.Dist(a.X, a.Z, b.X, b.Z), Is.GreaterThanOrEqualTo(27.9f),
                "troops pushed apart to body contact");
            Assert.That(MatchSim.Dist(ship.X, ship.Z, a.X, a.Z), Is.GreaterThanOrEqualTo(95.9f),
                "hull unit and troop pushed apart to nose/body contact");
        }

        [Test] public void Deploy_NoOverlapExistingTroopsOrShips()
        {
            var sim = NewSim();
            var shark = CardDatabase.Get("dolphin_rider");
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 200f, 200f, -1, out _), Is.True);

            Assert.That(sim.IsValidPosition(shark, 200f, 200f, Side.Player), Is.False, "on top of existing troop");
            Assert.That(sim.IsValidPosition(shark, 220f, 200f, Side.Player), Is.False, "within body radii (28)");
            Assert.That(sim.IsValidPosition(shark, 240f, 200f, Side.Player), Is.True, "clear of the troop");
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 200f, 200f, -1, out var fail), Is.False);
            Assert.That(fail, Is.EqualTo(DeployFail.InvalidTerrain));

            // Arena ships count too: player king at (0,420) with place radius 60.
            Assert.That(sim.IsValidPosition(shark, 0f, 380f, Side.Player), Is.False, "overlapping own king hull");
            Assert.That(sim.IsValidPosition(shark, 0f, 300f, Side.Player), Is.True, "clear of the king hull");
        }

        [Test] public void IslandCollide_CustomEllipse_CentreAndRadiiHonoured()
        {
            var bal = BalanceData.Default;
            bal.IslandCollideCx = 100f; bal.IslandCollideCz = -100f;
            bal.IslandCollideRx = 200f; bal.IslandCollideRz = 100f;
            var sim = NewSim(bal, enemyDeck: Eight("sea_mines"));
            var shark = CardDatabase.Get("dolphin_rider");

            // Inside the custom ellipse (but outside the default island): banned.
            Assert.That(sim.IsValidPosition(shark, 150f, -100f, Side.Enemy), Is.False,
                "custom collide ellipse blocks placement");
            Assert.That(sim.IsValidPosition(shark, 350f, -100f, Side.Enemy), Is.True,
                "outside custom ellipse is fine");

            // A player unit heading through the custom centre steers around it.
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 100f, 150f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.PlayerElixir = 0f;
            var unit = Find(sim, "dolphin_rider", Side.Player);
            bool crossed = false;
            for (int i = 0; i < 60 * 12 && unit.Hp > 0f; i++)
            {
                sim.Tick();
                float ex = (unit.X - bal.IslandCollideCx) / bal.IslandCollideRx;
                float ez = (unit.Z - bal.IslandCollideCz) / bal.IslandCollideRz;
                Assert.That(ex * ex + ez * ez, Is.GreaterThanOrEqualTo(0.999f),
                    $"tick {i}: inside custom island ellipse at ({unit.X:F1},{unit.Z:F1})");
                if (unit.Z < -220f) { crossed = true; break; }
            }
            Assert.That(crossed, Is.True, "unit rounds the custom ellipse and crosses");
        }

        [Test] public void IslandCollide_DefaultsCoverIslandMeshFootprint()
        {
            // Fitted to the IslandGroup/Island mesh waterline footprint
            // (visible-band extremes x[-2.00,2.30] z[-1.30,1.31] m plus
            // diagonal-lobe coverage): the old 121x67 ellipse covered less
            // than half the mesh, so troops visibly clipped into it.
            var bal = BalanceData.Default;
            Assert.That(bal.IslandCollideRx, Is.GreaterThanOrEqualTo(205f), "default rx covers mesh half-width (tight exact-cover fit)");
            Assert.That(bal.IslandCollideRz, Is.GreaterThanOrEqualTo(115f), "default rz covers mesh depth (tight exact-cover fit)");
            Assert.That(bal.IslandCollideCx, Is.EqualTo(15f).Within(30f), "centre at mesh footprint centre x=0.15m");
            Assert.That(bal.IslandCollideCz, Is.EqualTo(7f).Within(15f), "centre at mesh footprint centre z=-0.07m (html flipped)");
        }

        [Test] public void IslandPlacement_HullRadiusAndGroupMembersRespected()
        {
            var sim = NewSim();
            var bal = sim.Bal;
            var shark = CardDatabase.Get("dolphin_rider");
            float edgeX = bal.IslandCollideCx + bal.IslandCollideRx;

            // Centre outside the bare ellipse but hull (body radius)
            // overlapping the mesh: invalid. The old centre-only test
            // allowed this and the shark rendered inside the island.
            Assert.That(sim.IsValidPosition(shark, edgeX + 10f, bal.IslandCollideCz, Side.Player), Is.False,
                "centre clear of ellipse but hull overlapping mesh must be invalid");
            Assert.That(sim.IsValidPosition(shark, edgeX + 60f, bal.IslandCollideCz, Side.Player), Is.True,
                "hull fully clear of the mesh is valid");

            // Group spawn: deployment centre (and middle member) clear,
            // but the left member's spawn point lands on the island.
            var skelly = CardDatabase.Get("sea_mines");
            Assert.That(skelly.Count, Is.GreaterThan(1));
            Assert.That(sim.IsValidPosition(skelly, edgeX + 20f, bal.IslandCollideCz + 12f, Side.Player), Is.False,
                "group member spawning inside the island ellipse must be invalid");
            Assert.That(sim.IsValidPosition(skelly, edgeX + 100f, bal.IslandCollideCz + 12f, Side.Player), Is.True,
                "all group members clear of the island is valid");
        }

        [Test] public void IslandSteering_HullNeverOverlapsMesh()
        {
            var bal = BalanceData.Default;
            var sim = NewSim(bal, enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -40f, 200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.PlayerElixir = 0f;
            var unit = Find(sim, "dolphin_rider", Side.Player);
            Assert.That(unit, Is.Not.Null);

            // Melee body radius 14: the whole body (centre +- 14) must stay
            // outside the mesh ellipse on every tick, not just the centre.
            float hx = bal.IslandCollideRx + 14f, hz = bal.IslandCollideRz + 14f;
            bool crossed = false;
            for (int i = 0; i < 60 * 12 && unit.Hp > 0f; i++)
            {
                sim.Tick();
                float ex = (unit.X - bal.IslandCollideCx) / hx;
                float ez = (unit.Z - bal.IslandCollideCz) / hz;
                Assert.That(ex * ex + ez * ez, Is.GreaterThanOrEqualTo(0.999f),
                    $"tick {i}: hull inside island mesh ellipse at ({unit.X:F1},{unit.Z:F1})");
                if (unit.Z < -150f) { crossed = true; break; }
            }
            Assert.That(crossed, Is.True, "unit steered around the island and crossed");
        }

        [Test] public void Deploy_NoNonIslandTroopsOnMiddleIsland()
        {
            var sim = NewSim();
            Assert.That(sim.IsValidPosition(CardDatabase.Get("dolphin_rider"), 0f, 0f, Side.Player), Is.False,
                "water troop cannot be placed on the island");
            Assert.That(sim.IsValidPosition(CardDatabase.Get("bomber_parrots"), 0f, 0f, Side.Player), Is.False,
                "air troop cannot be placed on the island");
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 0f, 0f, -1, out var fail), Is.False);
            Assert.That(fail, Is.EqualTo(DeployFail.InvalidTerrain));
            Assert.That(sim.IsValidPosition(CardDatabase.Get("dolphin_rider"), 0f, 220f, Side.Player), Is.True,
                "water troop fine just off the island");
        }

        [Test] public void LevelScale_ScalesHpAndDamage()
        {
            var levels = new System.Collections.Generic.Dictionary<string, int> { ["dolphin_rider"] = 3 };
            // (dolphin_rider stats: 680 hp / 125 dmg at level 1)
            var sim = new MatchSim(SmallIslandBal(), CardDatabase.DefaultDeck, null, 3, MatchMode.Standard, AiTierId.Sailor, levels);
            sim.PlayerElixir = 10f;
            sim.TryDeploy(Side.Player, "dolphin_rider", 0f, 150f, -1, out _);
            var shark = Find(sim, "dolphin_rider", Side.Player);
            Assert.That(shark.MaxHp, Is.EqualTo(680f * 1.2f).Within(1f));
            Assert.That(shark.Dmg, Is.EqualTo(150f).Within(1f));
        }

        [Test] public void AiVsAi_SeededMatchesFinishNoExceptions()
        {
            foreach (var mode in new[] { MatchMode.Standard, MatchMode.BeaconSiege })
            {
                for (uint seed = 1; seed <= 100; seed++)
                {
                    var sim = new MatchSim(BalanceData.Default, CardDatabase.DefaultDeck, null, seed * 7919u + (mode == MatchMode.BeaconSiege ? 13u : 0u), mode, AiTierId.Admiral);
                    float playerAiCd = 0f;
                    int guard = 0;
                    const float dt = 0.2f;
                    while (!sim.Over && guard++ < 6000)
                    {
                        playerAiCd -= dt;
                        if (playerAiCd <= 0f) { playerAiCd = 1.8f; sim.AiThinkPlayer(); }
                        sim.Step(dt);
                    }
                    Assert.That(sim.Over, Is.True, $"match finished mode={mode} seed={seed}");
                    Assert.That(sim.Outcome, Is.Not.EqualTo(MatchOutcome.None));
                }
            }
        }

        // ---------- meta / profile ----------
        private static string TempPath() => Path.Combine(Path.GetTempPath(), "pr_test_" + Guid.NewGuid().ToString("N") + ".json");

        [Test] public void Profile_DefaultsAndRewards()
        {
            string path = TempPath();
            try
            {
                var svc = new ProfileService(path);
                var p = svc.Profile;
                Assert.That(p.Level, Is.EqualTo(1)); Assert.That(p.Trophies, Is.EqualTo(1200));
                Assert.That(p.Gold, Is.EqualTo(1500)); Assert.That(p.Gems, Is.EqualTo(200));
                Assert.That(p.Chests.ToArray(), Is.EqualTo(new[] { "wooden", "golden", null, null }));
                var r = svc.ApplyMatchResult(true, 2, false, 2, () => 0.1);
                Assert.That(r.TrophyDelta, Is.EqualTo(30));
                Assert.That(r.Gold, Is.EqualTo(220 + 80));
                Assert.That(p.Chests[2], Is.EqualTo("golden"), "30% golden on win");
                var r2 = svc.ApplyMatchResult(false, 0, true, 0, () => 0.9);
                Assert.That(r2.TrophyDelta, Is.EqualTo(-16));
                Assert.That(r2.Gold, Is.EqualTo(80 + 80), "island mode +80");
                p.Xp = 90;
                svc.ApplyMatchResult(true, 0, false, 0, () => 0.9);
                Assert.That(p.Level, Is.EqualTo(2));
                Assert.That(p.Xp, Is.EqualTo(35));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test] public void Profile_ChestsUpgradesQuests()
        {
            string path = TempPath();
            try
            {
                var svc = new ProfileService(path);
                var chest = svc.RewardChest("wooden", () => 0.5);
                Assert.That(chest.Gold, Is.EqualTo(160)); Assert.That(chest.Gems, Is.EqualTo(5));
                Assert.That(svc.Profile.Gold, Is.EqualTo(1660));
                Assert.That(svc.Profile.CardLevel(chest.CardId), Is.EqualTo(2));
                Assert.That(svc.BuyChest("golden"), Is.True);
                Assert.That(svc.Profile.Gems, Is.EqualTo(200 + 5 + 25 - 80));

                // Upgrade a card the chest did not just level (its pick depends on roster order).
                string upCard = chest.CardId == "dolphin_rider" ? "sea_mines" : "dolphin_rider";
                Assert.That(svc.UpgradeCost(upCard), Is.EqualTo(200));
                Assert.That(svc.UpgradeCard(upCard), Is.True);
                Assert.That(svc.Profile.CardLevel(upCard), Is.EqualTo(2));

                var q = svc.Profile.Quests.First(x => x.id == "wins");
                q.cur = 2;
                Assert.That(svc.ClaimQuest("wins"), Is.True);
                Assert.That(svc.ClaimQuest("wins"), Is.False, "claimed once");

                Assert.That(svc.SetDeck(CardDatabase.DefaultDeck), Is.True);
                Assert.That(svc.SetDeck(new[] { "dolphin_rider", "dolphin_rider" }), Is.False);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test] public void Profile_SaveLoadRoundTripAndQuestReset()
        {
            string path = TempPath();
            try
            {
                long now = 1700000000L;
                var svc = new ProfileService(path) { UnixNow = () => now };
                svc.Profile.Gold = 777;
                svc.Profile.Quests[0].cur = 2; svc.Profile.Quests[0].claimed = true;
                svc.Profile.QuestResetUnix = now;
                svc.Save();

                var svc2 = new ProfileService(path) { UnixNow = () => now };
                Assert.That(svc2.Profile.Gold, Is.EqualTo(777));
                svc2.Profile.QuestResetUnix = now;
                svc2.Profile.Quests[0].cur = 2; svc2.Profile.Quests[0].claimed = true;

                now += 25 * 3600;
                Assert.That(svc2.MaybeResetQuests(), Is.True);
                Assert.That(svc2.Profile.Quests[0].claimed, Is.False);
                Assert.That(svc2.Profile.Quests[0].cur, Is.EqualTo(0));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test] public void AllCards_Deployable()
        {
            foreach (var def in CardDatabase.All)
            {
                var sim = NewSim();
                sim.PlayerElixir = 10f;
                float cz = def.Terrain == Terrain.Island ? 0f : 220f;
                bool ok = sim.TryDeploy(Side.Player, def.Id, 0f, cz, -1, out var fail);
                Assert.That(ok, Is.True, $"{def.Id} deployable (fail={fail})");
                if (def.Terrain == Terrain.Spell)
                    Assert.That(sim.Projectiles.Count + sim.Waves.Count, Is.GreaterThan(0), $"{def.Id} cast effect");
                else
                    Assert.That(sim.Entities.Any(e => e.CardId == def.Id && e.Side == Side.Player), Is.True, $"{def.Id} spawned");
            }
        }


        [Test] public void Ships_EmitShotEvents()
        {
            var sim = NewSim(SmallIslandBal());
            sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -100f, -1, out _);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = 0f; shark.Z = 400f; // park it in front of the player king (range 245)
            bool sawShot = false;
            for (int i = 0; i < 180 && !sawShot; i++)
            {
                sim.Tick();
                sawShot = sim.Events.Any(ev => ev.Type == SimEventType.Shot && ev.AttackerCardId == "king_ship");
            }
            Assert.That(sawShot, Is.True, "king ship emits Shot events (drives muzzle flash/tracer/cannon sound)");
        }

        [Test] public void Roster_CountComputed()
        {
            // Kept roster only: 9 manually-added troops + 3 spells.
            Assert.That(CardDatabase.All.Count, Is.EqualTo(12));
            Assert.That(CardDatabase.TotalCardCount, Is.EqualTo(12));
            Assert.That(CardDatabase.All.All(c => CardDatabase.Has(c.Id)), Is.True);
        }

        [Test] public void DolphinRider_IgnoresAir_AttacksWaterAndShips()
        {
            var sim = NewSim(BalanceData.Default, enemyDeck: Eight("sea_mines"));
            // Park player's Dolphin Rider in open water on the player side.
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -260f, 180f, -1, out _), Is.True);
            var dolphin = Find(sim, "dolphin_rider", Side.Player);
            Assert.That(dolphin.Proj, Is.EqualTo(ProjKind.None), "dolphin attacks melee by its face");

            // Place an enemy air troop RIGHT next to the dolphin — it may
            // not be attacked (water-surface striker).
            Assert.That(sim.TryDeploy(Side.Enemy, "bomber_parrots", -260f, -150f, -1, out _), Is.True);
            var gulls = sim.Entities.Where(e => e.CardId == "bomber_parrots" && e.Side == Side.Enemy).ToList();
            foreach (var g in gulls) { g.Speed = 0f; g.Dmg = 0f; g.X = -260f; g.Z = 155f; }

            // Place dolphin within bite/ram range of the air troops.
            dolphin.X = -260f; dolphin.Z = 155f;
            dolphin.Cd = 0f;
            bool dolphinFired = false;
            for (int i = 0; i < 60; i++)
            {
                sim.Tick();
                if (sim.Events.Any(ev => ev.Type == SimEventType.Shot && ev.AttackerCardId == "dolphin_rider"))
                    dolphinFired = true;
            }
            Assert.That(dolphinFired, Is.False, "dolphin must not attack nearby air troops");
            Assert.That(gulls.All(g => g.Hp == g.MaxHp), Is.True, "air troops take no damage from dolphin");

            // Now place a water enemy right beside the dolphin: it must ram it
            // with melee (no projectiles!).
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", -260f, -200f, -1, out _), Is.True);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = dolphin.X; shark.Z = dolphin.Z - 40f; shark.Speed = 0f; shark.Dmg = 0f;
            float sharkHp = shark.Hp;
            dolphin.Cd = 0f;
            bool sawMeleeShot = false;
            for (int i = 0; i < 30; i++)
            {
                sim.Tick();
                foreach (var ev in sim.Events)
                    if (ev.Type == SimEventType.Shot && ev.AttackerCardId == "dolphin_rider")
                        sawMeleeShot = sawMeleeShot || ev.ProjKindInt == (int)ProjKind.None;
            }
            Assert.That(sawMeleeShot, Is.True, "dolphin executes melee face-ram against water troop");
            Assert.That(shark.Hp, Is.LessThan(sharkHp), "water troop takes damage from dolphin");

            // Also verify dolphin can attack an island-free enemy ship/gunboat.
            foreach (var e in sim.Entities.Where(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy).ToList())
                e.Hp = 0f;
            var gunboat = sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank);
            gunboat.Dmg = 0f;
            float boatHp = gunboat.Hp;
            dolphin.X = gunboat.X; dolphin.Z = gunboat.Z + 40f; dolphin.Cd = 0f;
            for (int i = 0; i < 30; i++) sim.Tick();
            Assert.That(gunboat.Hp, Is.LessThan(boatHp), "dolphin attacks enemy ships");
        }

        [Test] public void DolphinRider_VisualNoseDoesNotOverlapWaterTroop()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -260f, 180f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", -260f, -200f, -1, out _), Is.True);
            var dolphin = Find(sim, "dolphin_rider", Side.Player);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            dolphin.X = 0f; dolphin.Z = 180f; dolphin.Speed = 0f; dolphin.Cd = 0f;
            shark.X = 8f; shark.Z = 180f; shark.Speed = 0f; shark.Dmg = 0f;

            sim.Tick();

            float distance = MatchSim.Dist(dolphin.X, dolphin.Z, shark.X, shark.Z);
            Assert.That(distance, Is.GreaterThanOrEqualTo(sim.Bal.DolphinCollisionRadius + 14f - 0.01f),
                "dolphin nose clearance keeps the rendered head outside another water troop");
        }

        [Test] public void Megalodon_IsWaterOnlyAndUsesLargeHullClearance()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Player, "megalodon", -260f, 180f, -1, out _), Is.True);
            var mega = Find(sim, "megalodon", Side.Player);
            mega.X = -260f; mega.Z = 180f; mega.Speed = 0f; mega.Cd = 0f;

            Assert.That(sim.TryDeploy(Side.Enemy, "bomber_parrots", -260f, -150f, -1, out _), Is.True);
            var gulls = sim.Entities.Where(e => e.CardId == "bomber_parrots").ToList();
            foreach (var gull in gulls) { gull.Speed = 0f; gull.Dmg = 0f; gull.X = -260f; gull.Z = 180f; }
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", -260f, -200f, -1, out _), Is.True);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = -260f; shark.Z = 180f; shark.Speed = 0f; shark.Dmg = 0f;
            float sharkHp = shark.Hp;

            sim.Tick();

            Assert.That(gulls.All(g => g.Hp == g.MaxHp), Is.True, "Megalodon ignores air troops");
            Assert.That(shark.Hp, Is.LessThan(sharkHp), "Megalodon attacks water troops");
            Assert.That(MatchSim.Dist(mega.X, mega.Z, shark.X, shark.Z),
                Is.GreaterThanOrEqualTo(sim.Bal.MegalodonCollisionRadius + sim.Bal.DolphinCollisionRadius - 0.01f),
                "Megalodon hull clearance separates its large mesh");
        }

        [Test] public void Megalodon_KeepsClearanceFromKingShipAndSharkDragon()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            var enemyKing = sim.Entities.First(e => e.Side == Side.Enemy && e.IsShip && e.Role == UnitRole.King);
            Assert.That(sim.TryDeploy(Side.Player, "megalodon", -240f, 180f, -1, out _), Is.True);
            var mega = Find(sim, "megalodon", Side.Player);
            mega.X = enemyKing.X; mega.Z = enemyKing.Z + 90f; mega.Speed = 0f; mega.Cd = 0f;
            float kingHp = enemyKing.Hp;

            sim.Tick();

            Assert.That(enemyKing.Hp, Is.LessThan(kingHp), "Megalodon damages enemy King ship from outside its hull");
            Assert.That(MatchSim.Dist(mega.X, mega.Z, enemyKing.X, enemyKing.Z),
                Is.GreaterThanOrEqualTo(sim.Bal.MegalodonCollisionRadius + 58f - 0.01f),
                "Megalodon is pushed clear of the immovable King ship hull");

            // Shark Dragon clearance check
            Assert.That(sim.TryDeploy(Side.Enemy, "shark_dragon", -240f, -180f, -1, out _), Is.True);
            var dragon = Find(sim, "shark_dragon", Side.Enemy);
            mega.X = -240f; mega.Z = 240f; mega.Cd = 0f;
            dragon.X = -240f; dragon.Z = 180f; dragon.Speed = 0f; dragon.Dmg = 0f;
            float dragonHp = dragon.Hp;

            sim.Tick();

            Assert.That(dragon.Hp, Is.LessThan(dragonHp), "Megalodon attacks Shark Dragon from outside its mesh");
            Assert.That(MatchSim.Dist(mega.X, mega.Z, dragon.X, dragon.Z),
                Is.GreaterThanOrEqualTo(sim.Bal.MegalodonCollisionRadius + 88f - 0.01f),
                "Megalodon clears Shark Dragon's visual half-length");
        }

        [Test] public void BomberParrots_IgnoreIntermediaryTroops()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -100f, -1, out _), Is.True);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            Assert.That(sim.TryDeploy(Side.Player, "bomber_parrots", 0f, 150f, -1, out _), Is.True);
            StepSec(sim, 3f);
            var birds = sim.Entities.Where(e => e.CardId == "bomber_parrots" && e.Hp > 0f).ToList();
            Assert.That(birds.Count, Is.EqualTo(3));
            // Flown straight past the shark toward the gunboats/king, untouched it.
            Assert.That(birds.All(b => b.Z < -100f), Is.True, "bombers fly over intermediary troops without engaging");
            Assert.That(shark.Hp, Is.EqualTo(shark.MaxHp), "intermediary troop takes no bomb damage");
        }

        [Test] public void BomberParrots_BombGunboatThenKing()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Player, "bomber_parrots", 0f, 150f, -1, out _), Is.True);
            var gunboat = sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank && e.X > 0f);
            // Isolate the gunboat: the King also covers it with fire (140 dmg),
            // which would muddy the gunboat-damage assertion below.
            sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy).Dmg = 0f;
            var bird = Find(sim, "bomber_parrots", Side.Player);
            bird.X = gunboat.X - 40f; bird.Z = gunboat.Z;
            float gunboatHp = gunboat.Hp;
            for (int i = 0; i < 360 && gunboat.Hp >= gunboatHp; i++) sim.Tick();
            Assert.That(gunboat.Hp, Is.LessThan(gunboatHp), "bomber drops its bomb on the gunboat");

            // With both gunboats down, the King itself becomes the target.
            foreach (var g in sim.Entities.Where(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank)) g.Hp = 0f;
            sim.Tick();
            var king = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy);
            float kingHp = king.Hp;
            sim.PlayerElixir = 10f;
            Assert.That(sim.TryDeploy(Side.Player, "bomber_parrots", 0f, 150f, -1, out _), Is.True);
            var bird2 = sim.Entities.Last(e => e.CardId == "bomber_parrots" && e.Hp > 0f);
            bird2.X = 40f; bird2.Z = king.Z + 40f;
            for (int i = 0; i < 360 && king.Hp >= kingHp; i++) sim.Tick();
            Assert.That(king.Hp, Is.LessThan(kingHp), "bomber drops its bomb on the King once gunboats are down");
        }

        [Test] public void GiantTurtle_IgnoresTroopsAndBitesGunboatThenKing()
        {
            var def = CardDatabase.Get("giant_turtle");
            Assert.That(def.Terrain, Is.EqualTo(Terrain.Water));
            Assert.That(def.Role, Is.EqualTo(UnitRole.Tank));
            Assert.That(def.TargetsKingGunboats, Is.True);

            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            // Intermediary enemy troop parked on the turtle's lane (harmless).
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 350f, -100f, -1, out _), Is.True);
            var dolphin = Find(sim, "dolphin_rider", Side.Enemy);
            dolphin.Speed = 0f; dolphin.Dmg = 0f;
            Assert.That(sim.TryDeploy(Side.Player, "giant_turtle", 350f, 150f, -1, out _), Is.True);
            var turtle = Find(sim, "giant_turtle", Side.Player);
            Assert.That(turtle, Is.Not.Null);

            // Walks straight past the dolphin toward the enemy gunboats without
            // ever engaging/damaging it (like Bomber Parrots).
            for (int i = 0; i < 1200 && turtle.Z > dolphin.Z - 10f; i++)
            {
                dolphin.X = 350f; dolphin.Z = -100f; // separation may shove it; keep it parked on the lane
                sim.Tick();
            }
            Assert.That(turtle.Z, Is.LessThan(dolphin.Z - 10f), "giant turtle walks past intermediary troops toward the ship line");
            Assert.That(dolphin.Hp, Is.EqualTo(dolphin.MaxHp), "intermediary troop takes no damage from the giant turtle");

            // Bites the gunboat it reaches, then the King once both are down.
            var gunboat = sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank && e.X > 0f);
            sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy).Dmg = 0f;
            turtle.X = gunboat.X - 40f; turtle.Z = gunboat.Z + 40f; turtle.Cd = 0f;
            float gunboatHp = gunboat.Hp;
            for (int i = 0; i < 360 && gunboat.Hp >= gunboatHp; i++) sim.Tick();
            Assert.That(gunboat.Hp, Is.LessThan(gunboatHp), "giant turtle bites the gunboat");

            foreach (var g in sim.Entities.Where(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank)) g.Hp = 0f;
            sim.Tick();
            var king = sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy);
            float kingHp = king.Hp;
            turtle.X = 40f; turtle.Z = king.Z + 40f; turtle.Cd = 0f;
            for (int i = 0; i < 360 && king.Hp >= kingHp; i++) sim.Tick();
            Assert.That(king.Hp, Is.LessThan(kingHp), "giant turtle bites the King once gunboats are down");
        }

        [Test] public void SharkDragon_IsWaterTankThatSwimsAndBites()
        {
            var def = CardDatabase.Get("shark_dragon");
            Assert.That(def.Terrain, Is.EqualTo(Terrain.Water));
            Assert.That(def.Role, Is.EqualTo(UnitRole.Tank));
            Assert.That(def.Count, Is.EqualTo(1));

            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -120f, -1, out _), Is.True);
            var prey = Find(sim, "dolphin_rider", Side.Enemy);
            Assert.That(sim.TryDeploy(Side.Player, "shark_dragon", 0f, 200f, -1, out _), Is.True);
            var dragon = Find(sim, "shark_dragon", Side.Player);
            Assert.That(dragon, Is.Not.Null);
            Assert.That(dragon.TerrainType, Is.EqualTo(Terrain.Water));

            // Swims toward the enemy (HTML -z for the player side).
            float z0 = dragon.Z;
            StepSec(sim, 0.5f);
            Assert.That(dragon.Z, Is.LessThan(z0 - 5f), "shark dragon swims toward its target");

            // Bite: place it in melee range of the prey and expect damage.
            sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy).Dmg = 0f;
            dragon.X = prey.X; dragon.Z = prey.Z + def.Range * 0.6f;
            float preyHp = prey.Hp;
            for (int i = 0; i < 600 && prey.Hp >= preyHp; i++) sim.Tick();
            Assert.That(prey.Hp, Is.LessThan(preyHp), "shark dragon bites the prey in melee range");
        }

        [Test] public void SharkDragon_UsesWaterJellyAgainstAirButKeepsBiteAgainstWater()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Enemy, "bomber_parrots", 0f, -120f, -1, out _), Is.True);
            var air = Find(sim, "bomber_parrots", Side.Enemy);
            Assert.That(sim.TryDeploy(Side.Player, "shark_dragon", 0f, 120f, -1, out _), Is.True);
            var dragon = Find(sim, "shark_dragon", Side.Player);
            dragon.X = air.X;
            dragon.Z = air.Z + 45f;

            bool sawJelly = false;
            for (int i = 0; i < 120 && !sawJelly; i++)
            {
                sim.Tick();
                sawJelly = sim.Events.Any(e => e.Type == SimEventType.Shot &&
                    e.EntityId == dragon.Id && e.ProjKindInt == (int)ProjKind.WaterJelly);
            }
            Assert.That(sawJelly, Is.True, "the dragon fires a water jelly at an air troop");
            for (int i = 0; i < 30 && air.Hp >= air.MaxHp; i++) sim.Tick();
            Assert.That(air.Hp, Is.LessThan(air.MaxHp), "the water jelly damages the air troop");

            // Water prey still uses the established instant bite path.
            // Clear surviving gulls first: the dragon's midway-blocker logic
            // would (correctly) engage a sibling gull in its path instead.
            sim.Entities.RemoveAll(e2 => e2.CardId == "bomber_parrots");
            dragon.StunT = 0f;
            var water = new Entity
            {
                Id = 99999, CardId = "dolphin_rider", Side = Side.Enemy,
                Role = UnitRole.Melee, TerrainType = Terrain.Water,
                X = dragon.X, Z = dragon.Z - 45f, Hp = 460f, MaxHp = 460f,
                Dmg = 0f, Range = 46f, Speed = 0f, AtkCd = 1f, Cd = 0f
            };
            sim.Entities.Add(water);
            dragon.Cd = 0f;
            sim.Events.Clear();
            sim.Tick();
            Assert.That(sim.Events.Any(e => e.Type == SimEventType.Shot &&
                e.EntityId == dragon.Id && e.ProjKindInt == (int)ProjKind.None), Is.True,
                "the dragon keeps its bite attack against water troops");
            Assert.That(sim.Projectiles.Any(p => p.Kind == ProjKind.WaterJelly), Is.False,
                "water prey does not create a jelly projectile");
        }


        [Test] public void SharkDragon_ClearsMidwayEnemyThenResumesToIslandTarget()
        {
            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            var bal = sim.Bal;
            var post = IslandFixture(sim);
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", bal.IslandCollideCx, -160f, -1, out _), Is.True);
            var blocker = Find(sim, "dolphin_rider", Side.Enemy);
            Assert.That(blocker, Is.Not.Null);
            // Park the blocker in the dragon's midway: between the dragon's
            // start (z=300) and the island post (z=0), stationary.
            blocker.X = bal.IslandCollideCx;
            blocker.Z = 170f;
            blocker.Speed = 0f;

            Assert.That(sim.TryDeploy(Side.Player, "shark_dragon", bal.IslandCollideCx, 300f, -1, out _), Is.True);
            var dragon = Find(sim, "shark_dragon", Side.Player);
            Assert.That(dragon, Is.Not.Null);
            sim.EnemyElixir = 0f; sim.PlayerElixir = 0f;

            float postHp = post.Hp;
            bool sawBiteBeforeJelly = false;
            bool sawJelly = false;
            bool blockerCleared = false;
            for (int i = 0; i < 60 * 30 && post.Hp >= postHp; i++)
            {
                sim.Tick();
                float ex = (dragon.X - bal.IslandCollideCx) / (bal.IslandCollideRx + 14f);
                float ez = (dragon.Z - bal.IslandCollideCz) / (bal.IslandCollideRz + 14f);
                Assert.That(ex * ex + ez * ez, Is.GreaterThanOrEqualTo(0.999f),
                    $"tick {i}: dragon hull inside island mesh at ({dragon.X:F1},{dragon.Z:F1})");

                bool biteNow = sim.Events.Any(ev => ev.Type == SimEventType.Shot &&
                    ev.EntityId == dragon.Id && ev.ProjKindInt == (int)ProjKind.None);
                bool jellyNow = sim.Events.Any(ev => ev.Type == SimEventType.Shot &&
                    ev.EntityId == dragon.Id && ev.ProjKindInt == (int)ProjKind.WaterJelly);
                if (biteNow && !sawJelly) sawBiteBeforeJelly = true;
                if (jellyNow) sawJelly = true;

                if (!blockerCleared && blocker.Hp <= 0f)
                {
                    blockerCleared = true;
                    Assert.That(post.Hp, Is.EqualTo(postHp),
                        "island post untouched while the midway blocker is being cleared");
                }
            }
            Assert.That(blockerCleared, Is.True, "dragon clears the midway enemy");
            Assert.That(sawBiteBeforeJelly, Is.True, "dragon bites the midway water enemy before resuming");
            Assert.That(post.Hp, Is.LessThan(postHp),
                "after clearing the midway enemy the dragon resumes and jellies the island post");
            Assert.That(sawJelly, Is.True, "jelly resumed against the island target after the clear");
        }

        [Test] public void SharkDragon_JellySpawnsAtMouthOffsetTowardTarget()
        {
            // The jelly must leave from the dragon's mouth, aligned with its
            // facing/target line — not from the body centre.
            Assert.That(CardDatabase.Get("shark_dragon").MuzzleOffset, Is.EqualTo(50f).Within(0.01f));

            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            var bal = sim.Bal;
            IslandFixture(sim);
            Assert.That(sim.TryDeploy(Side.Player, "shark_dragon", bal.IslandCollideCx, 300f, -1, out _), Is.True);
            var dragon = Find(sim, "shark_dragon", Side.Player);
            Assert.That(dragon, Is.Not.Null);
            sim.EnemyElixir = 0f; sim.PlayerElixir = 0f;

            Projectile jelly = null;
            for (int i = 0; i < 60 * 10 && jelly == null; i++)
            {
                sim.Tick();
                jelly = sim.Projectiles.FirstOrDefault(pp => pp.Kind == ProjKind.WaterJelly);
            }
            Assert.That(jelly, Is.Not.Null, "jelly projectile spawned at the island target");
            // Spawned ~50 units toward the target (html -z) from the centre,
            // plus <10 units of same-tick projectile travel; dragon is
            // stationary in range now, so its position is the fire position.
            float toward = dragon.Z - jelly.Z;
            Assert.That(toward, Is.GreaterThan(45f).And.LessThan(65f),
                $"jelly spawns at the mouth offset toward the target (offset {toward:F1})");
            Assert.That(Math.Abs(jelly.X - dragon.X), Is.LessThan(2f),
                "jelly spawn is on the mouth->target axis (no sideways drift)");
        }

        [Test] public void PirateArcher_IsWaterRangedThatShootsAtRange()
        {
            var def = CardDatabase.Get("pirate_archer");
            Assert.That(def.Terrain, Is.EqualTo(Terrain.Water));
            Assert.That(def.Role, Is.EqualTo(UnitRole.Ranged));
            Assert.That(def.Proj, Is.EqualTo(ProjKind.Arrow));
            Assert.That(def.Range, Is.GreaterThan(200f), "archer is a long-range unit");

            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -160f, -1, out _), Is.True);
            var prey = Find(sim, "dolphin_rider", Side.Enemy);
            prey.Dmg = 0f; // harmless prey: kept closing for the range assertion
            sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy).Dmg = 0f;
            Assert.That(sim.TryDeploy(Side.Player, "pirate_archer", 0f, 200f, -1, out _), Is.True);
            var archer = Find(sim, "pirate_archer", Side.Player);
            Assert.That(archer, Is.Not.Null);
            Assert.That(archer.TerrainType, Is.EqualTo(Terrain.Water));

            // Runs toward the enemy until inside bolt range, then shoots.
            float z0 = archer.Z;
            StepSec(sim, 0.5f);
            Assert.That(archer.Z, Is.LessThan(z0 - 5f), "archer advances toward its target");
            float preyHp = prey.Hp;
            for (int i = 0; i < 900 && prey.Hp >= preyHp; i++) sim.Tick();
            Assert.That(prey.Hp, Is.LessThan(preyHp), "archer damages the prey with bolts");
            float dx = archer.X - prey.X, dz = archer.Z - prey.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            Assert.That(dist, Is.GreaterThan(65f),
                "archer shoots from range, not melee (prey kept closing while bolts flew)");
        }

        [Test] public void SeaMines_ProximityFuseBlastChainAndFriendlyImmunity()
        {
            var def = CardDatabase.Get("sea_mines");
            Assert.That(def.Mine, Is.True);
            Assert.That(def.Count, Is.EqualTo(3), "mines deploy as a group of 3");

            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Player, "sea_mines", 0f, 150f, -1, out _), Is.True);
            var mines = sim.Entities.Where(e => e.CardId == "sea_mines").ToList();
            Assert.That(mines.Count, Is.EqualTo(3));
            Assert.That(mines.All(m => m.Mine && m.Speed == 0f), Is.True, "mines are stationary");

            // Enemy archer parked inside the centre mine's trigger radius,
            // a friendly archer inside the blast radius (must be unharmed).
            // (Body-radius troops: a hull unit would be separation-held
            // outside the blast splash at touching distance.)
            Assert.That(sim.TryDeploy(Side.Enemy, "pirate_archer", 0f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.EnemyAiCd = 999f; // freeze AI after setup deploys
            var prey = Find(sim, "pirate_archer", Side.Enemy);
            var centre = mines[1];
            prey.X = centre.X; prey.Z = centre.Z - 40f; prey.Dmg = 0f; prey.Speed = 0f;
            Assert.That(sim.TryDeploy(Side.Player, "pirate_archer", -200f, 200f, -1, out _), Is.True);
            var witnessPre = Find(sim, "pirate_archer", Side.Player);
            witnessPre.X = centre.X + 45f; witnessPre.Z = centre.Z - 30f; // in blast, outside mine bodies
            witnessPre.Speed = 0f; witnessPre.Dmg = 0f;
            var witness = Find(sim, "pirate_archer", Side.Player);
            float preyHp = prey.Hp, witnessHp = witness.Hp;

            bool sawExplosion = false;
            for (int i = 0; i < 600 && !sawExplosion; i++)
            {
                sim.Tick();
                if (sim.Events.Any(ev => ev.Type == SimEventType.Explosion)) sawExplosion = true;
            }
            Assert.That(sawExplosion, Is.True, "proximity fuse detonates the mine");

            // Chain: neighbouring mines (34 apart, blast 95) go up too.
            for (int i = 0; i < 600 && sim.Entities.Any(e => e.CardId == "sea_mines" && e.Alive); i++) sim.Tick();
            Assert.That(sim.Entities.Any(e => e.CardId == "sea_mines" && e.Alive), Is.False,
                "all 3 mines chain-detonate");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "blast damages the enemy");
            Assert.That(witness.Hp, Is.EqualTo(witnessHp), "blast never harms friendlies (defensive mine)");
        }

        [Test] public void SeaMines_ShotMineStillDetonates()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Player, "sea_mines", 0f, 150f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Enemy, "pirate_archer", 0f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.EnemyAiCd = 999f; // freeze AI after setup deploys
            var prey = Find(sim, "pirate_archer", Side.Enemy);
            var mine = sim.Entities.First(e => e.CardId == "sea_mines");
            prey.X = mine.X; prey.Z = mine.Z - 70f; prey.Dmg = 0f; prey.Speed = 0f; // in blast (95), outside trigger (60)
            float preyHp = prey.Hp;
            sim.ApplyDamage(Side.Enemy, mine, mine.Hp + 10f); // shot dead from range

            bool sawExplosion = false;
            for (int i = 0; i < 300 && !sawExplosion; i++)
            {
                sim.Tick();
                if (sim.Events.Any(ev => ev.Type == SimEventType.Explosion)) sawExplosion = true;
            }
            Assert.That(sawExplosion, Is.True, "a destroyed mine still detonates");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "sympathetic detonation damages the shooter");
        }

        [Test] public void BroadsideBattery_OnlyKingSideCannonsFireAtAimPoint()
        {
            var def = CardDatabase.Get("broadside_battery");
            Assert.That(def.Name, Is.EqualTo("Broadside Battery"));
            Assert.That(def.Terrain, Is.EqualTo(Terrain.Spell));
            Assert.That(def.Role, Is.EqualTo(UnitRole.Spell));

            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            // Enemy cluster at the aim point (HTML -z ahead of the player king).
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.EnemyAiCd = 999f; // freeze AI after setup deploy
            var prey = Find(sim, "dolphin_rider", Side.Enemy);
            prey.Dmg = 0f;
            var king = sim.Entities.First(e => e.IsShip && e.Role == UnitRole.King && e.Side == Side.Player);
            float aimX = prey.X, aimZ = prey.Z;
            float preyHp = prey.Hp;

            sim.PlayerElixir = 10f;
            Assert.That(sim.TryDeploy(Side.Player, "broadside_battery", aimX, aimZ, -1, out _), Is.True);

            // Exactly three shells, all player-side, spawned at the KING:
            // left side cannon, centre, right side cannon (perpendicular
            // offsets 55/0/55) — the gunboats do not participate.
            var shells = sim.Projectiles.Where(p => p.Kind == ProjKind.Cannon && p.Side == Side.Player).ToList();
            Assert.That(shells.Count, Is.EqualTo(3), "king fires three broadside shells");
            var offsets = shells.Select(p =>
            {
                float ox = p.X - king.X, oz = p.Z - king.Z;
                return (float)Math.Sqrt(ox * ox + oz * oz);
            }).OrderBy(d => d).ToList();
            Assert.That(offsets[0], Is.LessThan(1f), "centre shell spawns at the king");
            Assert.That(offsets[1], Is.InRange(40f, 75f), "side cannon shell offset");
            Assert.That(offsets[2], Is.InRange(40f, 75f), "side cannon shell offset");
            foreach (var p in shells)
            {
                Assert.That(Math.Abs(p.Tx - aimX) < 0.01f && Math.Abs(p.Tz - aimZ) < 0.01f, Is.True,
                    "shells target the tapped aim point");
            }

            for (int i = 0; i < 900 && prey.Hp >= preyHp; i++) sim.Tick();
            Assert.That(prey.Hp, Is.LessThan(preyHp), "broadside shells damage the aim-point cluster");
        }

        [Test] public void EnemyMeleeWaterTroop_AttacksMegalodonAtTouchingDistance()
        {
            // Reported bug: enemy water troops never attacked the Megalodon.
            // Separation holds the pair at touching distance (132+82 for
            // this pair) but short card ranges could never reach it, so
            // attackers bounced off the hull forever. Attack reach must be
            // separation-aware on BOTH sides, not just the Megalodon's bite.
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "megalodon", -260f, 180f, -1, out _), Is.True);
            var mega = Find(sim, "megalodon", Side.Player);
            mega.X = -260f; mega.Z = 180f; mega.Speed = 0f; mega.Dmg = 0f;
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", -260f, -200f, -1, out _), Is.True);
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = -260f; shark.Z = -20f; // closing on the Megalodon
            float megaHp = mega.Hp;
            bool sharkShot = false;
            float finalDist = float.MaxValue;
            for (int i = 0; i < 60 * 20; i++)
            {
                sim.Tick();
                if (sim.Events.Any(ev => ev.Type == SimEventType.Shot && ev.AttackerCardId == "dolphin_rider" && ev.Side == Side.Enemy))
                    sharkShot = true;
                finalDist = MatchSim.Dist(shark.X, shark.Z, mega.X, mega.Z);
                if (mega.Hp < megaHp && sharkShot) break;
            }
            Assert.That(sharkShot, Is.True, "enemy melee dolphin fires at the Megalodon");
            Assert.That(mega.Hp, Is.LessThan(megaHp), "enemy melee dolphin damages the Megalodon");
            Assert.That(finalDist, Is.LessThanOrEqualTo(sim.Bal.MegalodonCollisionRadius + sim.Bal.DolphinCollisionRadius + 4f),
                $"dolphin stops at touching distance, not hovering outside its range (dist={finalDist:F1})");
        }

        [Test] public void DolphinRider_TouchesWaterTroopWithoutOverlapping()
        {
            // "Not to overlap" must still mean touching: the dolphin's nose
            // (visual reach) plus the target's body radius, no visible gap.
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -260f, 180f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Enemy, "pirate_archer", -260f, -200f, -1, out _), Is.True);
            var dolphin = Find(sim, "dolphin_rider", Side.Player);
            var shark = Find(sim, "pirate_archer", Side.Enemy);
            dolphin.X = -260f; dolphin.Z = 180f;
            shark.X = -260f; shark.Z = 60f; shark.Speed = 0f; shark.Dmg = 0f;
            float sharkHp = shark.Hp;
            for (int i = 0; i < 60 * 15 && shark.Hp >= sharkHp; i++) sim.Tick();
            Assert.That(shark.Hp, Is.LessThan(sharkHp), "dolphin face-rams the water troop");
            float dist = MatchSim.Dist(dolphin.X, dolphin.Z, shark.X, shark.Z);
            float touching = sim.Bal.DolphinCollisionRadius + 14f;
            Assert.That(dist, Is.GreaterThanOrEqualTo(touching - 0.01f),
                $"dolphin nose never overlaps the troop (dist={dist:F1})");
            Assert.That(dist, Is.LessThanOrEqualTo(touching + 3f),
                $"dolphin actually touches the troop, no hover gap (dist={dist:F1}, touching={touching:F1})");
        }

        [Test] public void DolphinRider_JumpsOverMineWithoutDetonating()
        {
            // Dolphin Rider clears a mine in the air instead of being stopped
            // by its surface collision/fuse. The mine remains armed behind it.
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -260f, 180f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Enemy, "sea_mines", -260f, -200f, -1, out _), Is.True);
            var dolphin = Find(sim, "dolphin_rider", Side.Player);
            var mines = sim.Entities.Where(e => e.CardId == "sea_mines" && e.Side == Side.Enemy).ToList();
            var mine = mines[0];
            dolphin.X = -260f; dolphin.Z = 180f;
            mine.X = -260f; mine.Z = 60f;
            for (int i = 1; i < mines.Count; i++) { mines[i].X = 350f; mines[i].Z = -450f; }

            bool jumped = false;
            for (int i = 0; i < 60 * 4; i++)
            {
                sim.Tick();
                jumped |= dolphin.IsJumping;
            }
            Assert.That(jumped, Is.True, "dolphin enters its jump clearance window");
            Assert.That(mine.Alive, Is.True, "mine is not triggered by the jump");
            Assert.That(dolphin.Hp, Is.EqualTo(dolphin.MaxHp), "jump clears the mine without taking blast damage");
        }

        [Test] public void DolphinRider_JumpsOverFriendlyWaterTroop()
        {
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", -260f, 180f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Player, "pirate_archer", -260f, 100f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Enemy, "pirate_archer", -260f, -220f, -1, out _), Is.True);
            var dolphin = Find(sim, "dolphin_rider", Side.Player);
            var ally = sim.Entities.First(e => e.CardId == "pirate_archer" && e.Side == Side.Player);
            var enemy = sim.Entities.First(e => e.CardId == "pirate_archer" && e.Side == Side.Enemy);
            dolphin.X = ally.X = enemy.X = -260f;
            dolphin.Z = 180f; ally.Z = 100f; enemy.Z = -220f;
            bool jumped = false;
            for (int i = 0; i < 60 * 4; i++)
            {
                sim.Tick();
                jumped |= dolphin.IsJumping;
            }
            Assert.That(jumped, Is.True, "dolphin starts a jump in front of its ally");
            Assert.That(dolphin.Z, Is.LessThan(ally.Z - sim.Bal.DolphinCollisionRadius),
                "dolphin clears the friendly troop instead of stopping behind it");
        }

        [Test] public void Megalodon_TakesMineDamageWhenTouching()
        {
            // Same centre-vs-edge blast bug, larger hull: separation holds
            // the Megalodon 160 from the mine centre (> 95 splash), but its
            // snout is on the mine — the blast must hurt it.
            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "megalodon", -260f, 180f, -1, out _), Is.True);
            Assert.That(sim.TryDeploy(Side.Enemy, "sea_mines", -260f, -200f, -1, out _), Is.True);
            var mega = Find(sim, "megalodon", Side.Player);
            var mines = sim.Entities.Where(e => e.CardId == "sea_mines" && e.Side == Side.Enemy).ToList();
            var mine = mines[0];
            mega.X = -260f; mega.Z = 180f;
            mine.X = -260f; mine.Z = 60f;
            for (int i = 1; i < mines.Count; i++) { mines[i].X = 350f; mines[i].Z = -450f; }

            float megaHp0 = mega.Hp;
            bool exploded = false;
            for (int i = 0; i < 60 * 20 && !exploded; i++)
            {
                sim.Tick();
                if (sim.Events.Any(ev => ev.Type == SimEventType.Explosion)) exploded = true;
            }
            Assert.That(exploded, Is.True, "megalodon touching the mine sets it off");
            Assert.That(mega.Hp, Is.LessThan(megaHp0), "mine blast damages the megalodon at touching distance");
        }

        [Test] public void EnemyAiBroadside_AimsAtPlayerTroopCluster()
        {
            // Reported bug: enemy Broadside Battery never properly targeted
            // player ships/troops — the AI aimed at a fixed lane point
            // (AiSpellZ) regardless of where anything stood.
            var sim = NewSim(enemyDeck: Eight("broadside_battery"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dolphin_rider", 0f, 280f, -1, out _), Is.True);
            var prey = Find(sim, "dolphin_rider", Side.Player);
            prey.Speed = 0f; prey.Dmg = 0f;
            var enemyKing = sim.Entities.First(e => e.IsShip && e.Role == UnitRole.King && e.Side == Side.Enemy);
            float preyHp = prey.Hp;

            sim.EnemyElixir = 10f;
            Assert.That(sim.AiThinkEnemy(), Is.True, "enemy AI casts broadside");
            var shells = sim.Projectiles.Where(p => p.Side == Side.Enemy && p.ColorKey == "fireball").ToList();
            Assert.That(shells.Count, Is.EqualTo(3), "enemy king fires three broadside shells");
            foreach (var p in shells)
            {
                Assert.That(Math.Abs(p.Tx - prey.X) < 0.01f && Math.Abs(p.Tz - prey.Z) < 0.01f, Is.True,
                    $"enemy broadside aims at the player troop (aim=({p.Tx:F0},{p.Tz:F0}), prey=({prey.X:F0},{prey.Z:F0}))");
                Assert.That(MatchSim.Dist(p.X, p.Z, enemyKing.X, enemyKing.Z), Is.LessThan(75f),
                    "enemy shells spawn at the enemy king");
            }
            for (int i = 0; i < 60 * 10 && prey.Hp >= preyHp; i++) sim.Tick();
            Assert.That(prey.Hp, Is.LessThan(preyHp), "enemy broadside shells damage the player troop");
        }

        [Test] public void DuckMusketeer_IsWaterRangedThatShoots()
        {
            var def = CardDatabase.Get("duck_musketeer");
            Assert.That(def.Terrain, Is.EqualTo(Terrain.Water));
            Assert.That(def.Role, Is.EqualTo(UnitRole.Ranged));
            Assert.That(def.Proj, Is.EqualTo(ProjKind.Bullet));

            var sim = NewSim(enemyDeck: Eight("sea_mines"));
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -160f, -1, out _), Is.True);
            sim.EnemyElixir = 0f; sim.EnemyAiCd = 999f;
            var prey = Find(sim, "dolphin_rider", Side.Enemy);
            prey.Dmg = 0f; // harmless prey (duck keeps closing-range geometry clean)
            sim.Entities.First(e => e.Role == UnitRole.King && e.Side == Side.Enemy).Dmg = 0f;
            Assert.That(sim.TryDeploy(Side.Player, "duck_musketeer", 0f, 200f, -1, out _), Is.True);
            var duck = Find(sim, "duck_musketeer", Side.Player);
            Assert.That(duck, Is.Not.Null);
            float z0 = duck.Z;
            StepSec(sim, 0.5f);
            Assert.That(duck.Z, Is.LessThan(z0 - 5f), "duck advances toward its target");
            float preyHp = prey.Hp;
            for (int i = 0; i < 900 && prey.Hp >= preyHp; i++) sim.Tick();
            Assert.That(prey.Hp, Is.LessThan(preyHp), "duck damages the prey with musket fire");
        }

        [Test] public void DragonTurtle_AttacksAllTroopTypesWithFireBreathAndBurn()
        {
            var def = CardDatabase.Get("dragon_turtle");
            Assert.That(def.Name, Is.EqualTo("Dragon Turtle"));
            Assert.That(def.Proj, Is.EqualTo(ProjKind.FireBreath));
            Assert.That(def.Terrain, Is.EqualTo(Terrain.Water));

            var sim = NewSim(BalanceData.Default, enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dragon_turtle", -250f, 180f, -1, out _), Is.True);
            var dt = Find(sim, "dragon_turtle", Side.Player);
            dt.Speed = 0f;

            // 1. Water troop
            sim.EnemyElixir = 10f;
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", -250f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f;
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = dt.X; shark.Z = dt.Z - 120f; shark.Speed = 0f; shark.Dmg = 0f;
            float sharkHp0 = shark.Hp;
            bool sawFireShot = false;
            for (int i = 0; i < 120 && shark.Hp >= sharkHp0; i++)
            {
                sim.Tick();
                if (sim.Events.Any(ev => ev.Type == SimEventType.Shot && ev.AttackerCardId == "dragon_turtle" && ev.ProjKindInt == (int)ProjKind.FireBreath))
                    sawFireShot = true;
            }
            Assert.That(sawFireShot, Is.True, "Dragon Turtle emits FireBreath Shot event");
            Assert.That(shark.Hp, Is.LessThan(sharkHp0), "Dragon Turtle fire breath damages water troop");
            Assert.That(shark.BurnT, Is.GreaterThan(0f), "Dragon Turtle fire breath applies burn");
            shark.Hp = 0f; sim.Tick();

            // 2. Air troop
            sim.EnemyElixir = 10f;
            Assert.That(sim.TryDeploy(Side.Enemy, "bomber_parrots", -250f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f;
            var gulls = sim.Entities.Where(e => e.CardId == "bomber_parrots" && e.Side == Side.Enemy).ToList();
            foreach (var g in gulls) { g.Speed = 0f; g.Dmg = 0f; g.X = dt.X; g.Z = dt.Z - 90f; }
            float gullHp0 = gulls[0].Hp;
            for (int i = 0; i < 150 && gulls.All(g => g.Hp >= gullHp0); i++) sim.Tick();
            Assert.That(gulls.Any(g => g.Hp < gullHp0), Is.True, "Dragon Turtle fire breath hits air troops");
            foreach (var g in gulls) g.Hp = 0f;
            sim.Tick();

            // 3. Island troop from outside the island boundary (manual
            // island-terrain fixture — no island cards remain in the roster)
            var post = IslandFixture(sim, 90002);
            sim.EnemyElixir = 0f;
            dt.X = sim.Bal.IslandCollideCx;
            dt.Z = sim.Bal.IslandCollideCz + sim.Bal.IslandCollideRz + sim.Bal.DragonTurtleCollisionRadius + 5f;
            float postHp0 = post.Hp;
            for (int i = 0; i < 180 && post.Hp >= postHp0; i++) sim.Tick();
            Assert.That(post.Hp, Is.LessThan(postHp0), "Dragon Turtle fire breath damages island troops from outside boundary");
            post.Hp = 0f; sim.Tick();

            // 4. Enemy sideboat/ship
            var boat = sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank);
            boat.Dmg = 0f;
            dt.X = boat.X; dt.Z = boat.Z + sim.Bal.DragonTurtleCollisionRadius + 50f;
            float boatHp0 = boat.Hp;
            for (int i = 0; i < 180 && boat.Hp >= boatHp0; i++) sim.Tick();
            Assert.That(boat.Hp, Is.LessThan(boatHp0), "Dragon Turtle fire breath damages enemy ships");
        }

        [Test] public void DragonTurtle_ProperHullClearance_NoOverlapWithTroopsShipsOrIsland()
        {
            var sim = NewSim(BalanceData.Default, enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dragon_turtle", -250f, 200f, -1, out _), Is.True);
            var dt = Find(sim, "dragon_turtle", Side.Player);

            // Water troop placed right beside it -> separated cleanly without overlapping
            sim.EnemyElixir = 10f;
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", -250f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f;
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = dt.X + 10f; shark.Z = dt.Z; shark.Speed = 0f; shark.Dmg = 0f;
            dt.Speed = 0f;
            sim.Tick();
            Assert.That(MatchSim.Dist(dt.X, dt.Z, shark.X, shark.Z),
                Is.GreaterThanOrEqualTo(sim.Bal.DragonTurtleCollisionRadius + 14f - 0.01f),
                "Dragon Turtle clears water troop body radius");
            shark.Hp = 0f; sim.Tick();

            // Enemy King ship -> separated clear of King hull
            var enemyKing = sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.King);
            enemyKing.Dmg = 0f;
            dt.X = enemyKing.X; dt.Z = enemyKing.Z + 80f;
            sim.Tick();
            Assert.That(MatchSim.Dist(dt.X, dt.Z, enemyKing.X, enemyKing.Z),
                Is.GreaterThanOrEqualTo(sim.Bal.DragonTurtleCollisionRadius + 58f - 0.01f),
                "Dragon Turtle clears King ship hull");

            // Island ellipse -> kept outside body-expanded island ellipse
            dt.X = sim.Bal.IslandCollideCx;
            dt.Z = sim.Bal.IslandCollideCz + sim.Bal.IslandCollideRz + 10f;
            sim.Tick();
            float ex = (dt.X - sim.Bal.IslandCollideCx) / (sim.Bal.IslandCollideRx + sim.Bal.DragonTurtleCollisionRadius);
            float ez = (dt.Z - sim.Bal.IslandCollideCz) / (sim.Bal.IslandCollideRz + sim.Bal.DragonTurtleCollisionRadius);
            Assert.That(ex * ex + ez * ez, Is.GreaterThanOrEqualTo(1f - 0.002f),
                "Dragon Turtle hull remains outside the island boundary");
        }

        [Test] public void DragonTurtle_FireSpawnsAtMouthOffsetTowardTarget()
        {
            var def = CardDatabase.Get("dragon_turtle");
            Assert.That(def.MuzzleOffset, Is.EqualTo(53f).Within(0.01f));

            var sim = NewSim(SmallIslandBal(), enemyDeck: Eight("sea_mines"));
            sim.EnemyAiCd = 999f;
            Assert.That(sim.TryDeploy(Side.Player, "dragon_turtle", 0f, 200f, -1, out _), Is.True);
            var dt = Find(sim, "dragon_turtle", Side.Player);
            dt.Speed = 0f; dt.Cd = 0f;

            sim.EnemyElixir = 10f;
            Assert.That(sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -200f, -1, out _), Is.True);
            sim.EnemyElixir = 0f;
            var shark = Find(sim, "dolphin_rider", Side.Enemy);
            shark.X = dt.X + 120f; shark.Z = dt.Z; shark.Speed = 0f; shark.Dmg = 0f;

            Projectile fire = null;
            for (int i = 0; i < 10 && fire == null; i++)
            {
                sim.Tick();
                fire = sim.Projectiles.FirstOrDefault(p => p.Kind == ProjKind.FireBreath);
            }
            Assert.That(fire, Is.Not.Null, "FireBreath projectile spawned");
            float distFromCenter = MatchSim.Dist(fire.X, fire.Z, dt.X, dt.Z);
            Assert.That(distFromCenter, Is.GreaterThanOrEqualTo(25f),
                $"FireBreath spawns at mouth offset toward target (dist={distFromCenter:F1})");
            Assert.That(Math.Abs(fire.Z - dt.Z), Is.LessThan(10f), "FireBreath aligns along mouth-to-target axis");
        }
    }
}
