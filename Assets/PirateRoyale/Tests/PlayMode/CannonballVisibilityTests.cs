using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.UI;
using PirateRoyale.View;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PirateRoyale.PlayTests
{
    public class CannonballVisibilityTests
    {
        private static float MaxCannonballScale(ArenaView arena)
        {
            var f = typeof(ArenaView).GetField("_cannonballs",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var list = f.GetValue(arena) as System.Collections.IEnumerable;
            float max = 0f;
            foreach (var item in list)
            {
                var go = item.GetType().GetField("Go").GetValue(item) as GameObject;
                if (go != null) max = Mathf.Max(max, go.transform.localScale.x);
            }
            return max;
        }

        [UnityTest]
        public IEnumerator GunboatFiresVisibleCannonball_AndShipCannonballsAreLarge()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;
            var arena = bc.Arena;
            Assert.That(arena != null, Is.True, "ArenaView available on the controller");

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;

            // --- tower (enemy gunboat) shot visual ---
            var gunboat = bc.Sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy &&
                                                     e.Role == UnitRole.Flank && e.X > 0f);
            Assert.That(bc.Sim.TryDeploy(Side.Player, "dolphin_rider", gunboat.X, 220f, -1, out _), Is.True);
            var bait = bc.Sim.Entities.LastOrDefault(e => e.CardId == "dolphin_rider" && e.Side == Side.Player);
            Assert.That(bait, Is.Not.Null);
            bait.X = gunboat.X;
            bait.Z = gunboat.Z + 150f; // inside gunboat range (200)
            bait.Dmg = 0f;
            bait.Speed = 0f;

            float maxScale = 0f;
            bool sawBall = false;
            for (int i = 0; i < 6000 && !sawBall; i++)
            {
                yield return null;
                if (arena.ActiveCannonballCount > 0)
                {
                    sawBall = true;
                    maxScale = MaxCannonballScale(arena);
                }
            }
            Assert.That(sawBall, Is.True, "enemy gunboat shot spawns a visible cannonball");
            Assert.That(maxScale, Is.GreaterThanOrEqualTo(2.0f),
                $"cannonball is large/readable (scale {maxScale:F1} x 0.12 m prefab)");

            // --- broadside shell (cannon projectile) scale ---
            // No deployed ship cards remain in the roster; the King's
            // Broadside Battery shells are the player cannon projectiles.
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "dolphin_rider", -100f, -220f, -1, out _), Is.True);
            var enemyPrey = bc.Sim.Entities.LastOrDefault(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy);
            Assert.That(enemyPrey, Is.Not.Null);
            enemyPrey.X = -100f;
            enemyPrey.Z = 70f; // aim point for the broadside cast
            enemyPrey.Dmg = 0f;
            enemyPrey.Speed = 0f;
            bc.Sim.PlayerElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "broadside_battery", enemyPrey.X, enemyPrey.Z, -1, out _), Is.True);

            bool sawCannonProj = false;
            for (int i = 0; i < 6000 && !sawCannonProj; i++)
            {
                yield return null;
                if (bc.Sim.Projectiles.Any(p => p.Kind == ProjKind.Cannon && p.Side == Side.Player))
                    sawCannonProj = true;
            }
            Assert.That(sawCannonProj, Is.True, "broadside battery fires cannon projectiles");

            // The pooled projectile view for a cannonball must be big.
            var poolField = typeof(ArenaView).GetField("_projPool",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var pool = poolField.GetValue(arena) as System.Collections.IList;
            bool sawLarge = false;
            for (int i = 0; i < 6000 && !sawLarge; i++)
            {
                yield return null;
                foreach (var o in pool)
                {
                    var go = o as GameObject;
                    if (go != null && go.activeSelf && go.transform.localScale.x >= 2.0f)
                        sawLarge = true;
                }
                if (bc.Sim.Projectiles.Any(p => p.Kind == ProjKind.Cannon && p.Side == Side.Player))
                {
                    // one frame of sync grace handled by the loop itself
                }
            }
            Assert.That(sawLarge, Is.True, "broadside cannonball view is scaled large (2.04x)");
        }
    }
}
