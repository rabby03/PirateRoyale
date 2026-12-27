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
    /// <summary>Glitches near the middle island: hull yaw snapping while
    /// steering around the boundary, and projectiles clipping through the
    /// island dome slope.</summary>
    public class IslandGlitchTests
    {
        private static UnitView FindView(string prefix)
        {
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith(prefix)) return v;
            }
            return null;
        }

        [UnityTest]
        public IEnumerator ShipSteeringAroundIsland_YawDoesNotSnap()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 0f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "pirate_ship", 0f, 220f, -1, out _), Is.True);
            var ship = bc.Sim.Entities.First(e => e.CardId == "pirate_ship" && e.Side == Side.Player);
            UnitView view = null;
            for (int i = 0; i < 180 && view == null; i++)
            {
                yield return null;
                view = FindView("pirate_ship");
            }
            Assert.That(view, Is.Not.Null, "pirate ship view spawned");

            float maxYawStep = 0f;
            float prevYaw = view.transform.eulerAngles.y;
            float deadline = Time.realtimeSinceStartup + 40f;
            bool crossed = false;
            while (Time.realtimeSinceStartup < deadline && ship.Hp > 0f)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                float yaw = view.transform.eulerAngles.y;
                maxYawStep = Mathf.Max(maxYawStep, Mathf.Abs(Mathf.DeltaAngle(prevYaw, yaw)));
                prevYaw = yaw;
                if (ship.Z < 0f) { crossed = true; break; }
            }
            Assert.That(crossed, Is.True, "ship steered around the island to the enemy side");
            Assert.That(maxYawStep, Is.LessThan(25f),
                $"hull yaw turns smoothly around the island (max frame step {maxYawStep:F1}deg, was snapping up to ~44deg)");

            bc.ExitToHub();
        }

        [UnityTest]
        public IEnumerator ProjectilesOverIsland_RideAboveMeshSurface()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "cannon_post", 15f, 0f, -1, out _), Is.True,
                "enemy island post deployed");
            Assert.That(bc.Sim.TryDeploy(Side.Player, "pirate_ship", 15f, 260f, -1, out _), Is.True,
                "player ship deployed in post range south of the island");

            var poolField = typeof(ArenaView).GetField("_projPool",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var pool = poolField.GetValue(bc.Arena) as System.Collections.IList;

            bool sawOverIsland = false;
            float deadline = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < deadline && !sawOverIsland)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                bc.Sim.PlayerElixir = 0f;
                foreach (var o in pool)
                {
                    var go = o as GameObject;
                    if (go == null || !go.activeSelf) continue;
                    if (go.transform.localScale.x < 1.9f) continue; // cannonballs only
                    var pos = go.transform.position;
                    if (bc.Arena.TryGetIslandHeight(pos.x, pos.z, out var h) && h > 0.2f)
                    {
                        sawOverIsland = true;
                        Assert.That(pos.y, Is.GreaterThanOrEqualTo(h + 0.03f),
                            $"projectile over island rides above mesh (y={pos.y:F2} vs surface {h:F2})");
                        break;
                    }
                }
            }
            Assert.That(sawOverIsland, Is.True, "a cannonball was observed flying over the island dome");

            bc.ExitToHub();
        }
    }
}
