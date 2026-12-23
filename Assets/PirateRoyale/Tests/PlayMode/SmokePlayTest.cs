using System.Collections;
using NUnit.Framework;
using PirateRoyale.Data;
using PirateRoyale.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PirateRoyale.PlayTests
{
    public class SmokePlayTest
    {
        [UnityTest]
        public IEnumerator HubBuildsBattleStartsAndDeployWorks()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            Assert.That(gm, Is.Not.Null, "GameManager in scene");
            Assert.That(gm.ProfileSvc, Is.Not.Null);
            Assert.That(gm.Hub, Is.Not.Null);
            Assert.That(gm.Hub.transform.childCount, Is.GreaterThanOrEqualTo(5), "hub UI built in code");
            var deckGrid = gm.Hub.transform.Find("HubScroll/Viewport/Content/tabBattle/ActiveDeckPanel/HubDeckGrid");
            Assert.That(deckGrid, Is.Not.Null, "hub deck grid exists");
            Assert.That(deckGrid.childCount, Is.EqualTo(4), "hub deck preview populated");
            Assert.That(gm.Hud.gameObject.activeSelf, Is.False, "HUD hidden in hub");

            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;
            Assert.That(bc.InBattle, Is.True);
            Assert.That(bc.Sim, Is.Not.Null);
            Assert.That(bc.Sim.Entities.Count, Is.EqualTo(6), "6 arena ships at start");
            Assert.That(gm.Hud.gameObject.activeSelf, Is.True, "HUD shown in battle");
            Assert.That(gm.Hub.gameObject.activeSelf, Is.False);

            // deploy first affordable hand card via controller API (same path as tap/drag)
            bc.Sim.PlayerElixir = 10f;
            bc.SelectSlot(0);
            Assert.That(bc.SelectedSlot, Is.EqualTo(0));
            int before = bc.Sim.Entities.Count;
            bool ok = bc.TryDeploySelected(0f, 300f);
            // slot 0 is parrot_bomb (air) in default deck: 1 unit expected
            Assert.That(ok, Is.True);
            Assert.That(bc.Sim.Entities.Count, Is.GreaterThan(before));

            // let it run a few frames (fixed ticks, AI, views)
            for (int i = 0; i < 30; i++) yield return null;
            Assert.That(bc.Sim.Over, Is.False);

            // capture the rendered battle view for visual verification
            ScreenCapture.CaptureScreenshot("/tmp/opencode/battle_shot.png");
            yield return new WaitForSecondsRealtime(1f);

            // cannon fire must be visible: park an enemy in front of the player king and
            // assert a tracer/puff/cannonball effect becomes active
            var enemyUnit = bc.Sim.Entities.Find(e => !e.IsShip && e.Side == PirateRoyale.Data.Side.Enemy);
            if (enemyUnit == null)
            {
                bc.Sim.TryDeploy(PirateRoyale.Data.Side.Enemy, "trained_shark", 0f, -100f, -1, out _);
                enemyUnit = bc.Sim.Entities.Find(e => !e.IsShip && e.Side == PirateRoyale.Data.Side.Enemy);
            }
            Assert.That(enemyUnit, Is.Not.Null, "enemy unit to test cannon fire");
            enemyUnit.X = 0f; enemyUnit.Z = 400f; // in front of player king (range 245 html)
            float fxDeadline = Time.realtimeSinceStartup + 6f;
            while (bc.Arena.ActiveEffectsCount == 0 && Time.realtimeSinceStartup < fxDeadline) yield return null;
            Assert.That(bc.Arena.ActiveEffectsCount, Is.GreaterThan(0), "king shot produces visible tracer/puff/projectile");

            // sink the enemy king -> match ends -> end modal -> Harbor returns to hub
            var enemyKing = bc.Sim.Entities.Find(e => e.IsShip && e.Role == PirateRoyale.Data.UnitRole.King && e.Side == PirateRoyale.Data.Side.Enemy);
            bc.Sim.ApplyDamage(PirateRoyale.Data.Side.Player, enemyKing, 999999f);
            var endModal = gm.Hud.transform.Find("EndModal");
            Assert.That(endModal, Is.Not.Null);
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!endModal.gameObject.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(endModal.gameObject.activeSelf, Is.True, "end modal shown after king sunk");
            var harborBtn = endModal.Find("EndBox/EndActions/Btn_Harbor").GetComponent<UnityEngine.UI.Button>();
            Assert.That(harborBtn, Is.Not.Null);
            harborBtn.onClick.Invoke();
            yield return null; yield return null;
            yield return null;
            Assert.That(bc.InBattle, Is.False);
            Assert.That(gm.Hub.gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator SideboatFiresFromGunboatMuzzle()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;
            Assert.That(bc.InBattle, Is.True);

            var sideboats = bc.Sim.Entities.FindAll(e => e.CardId == "sideboat" && e.Side == PirateRoyale.Data.Side.Player);
            Assert.That(sideboats.Count, Is.EqualTo(2), "two player sideboats");
            var boat = sideboats.Find(e => e.X > 0f); // starboard only: park spot stays outside king range
            Assert.That(boat, Is.Not.Null);

            // Enemy only in this sideboat's range, outside the king's range.
            bc.Sim.TryDeploy(PirateRoyale.Data.Side.Enemy, "trained_shark", 0f, -100f, -1, out _);
            var enemyUnit = bc.Sim.Entities.Find(e => !e.IsShip && e.Side == PirateRoyale.Data.Side.Enemy);
            Assert.That(enemyUnit, Is.Not.Null);
            enemyUnit.Speed = 0f;
            float hp0 = enemyUnit.Hp;

            float deadline = Time.realtimeSinceStartup + 8f;
            bool sawFx = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                enemyUnit.X = boat.X + 80f;
                enemyUnit.Z = boat.Z - 145f; // ~165 html from sideboat, >300 from king
                enemyUnit.Speed = 0f;
                bc.Sim.PlayerElixir = 0f;
                bc.Sim.EnemyElixir = 0f; // no AI deploys: sideboat is the only possible shooter
                yield return null;
                if (bc.Arena.ActiveEffectsCount > 0) sawFx = true;
                if (enemyUnit.Hp < hp0 && sawFx) break;
            }
            Assert.That(enemyUnit.Hp, Is.LessThan(hp0), "sideboat shot the parked enemy (damage applied)");
            Assert.That(sawFx, Is.True, "sideboat shot produced visible muzzle FX (puff/tracer)");

            // Muzzle marker exists under a gunboat instance (blue_muzzle matched),
            // not just under the king (muzzle_blue).
            Transform marker = null;
            foreach (var t in Object.FindObjectsOfType<Transform>())
            {
                if (t.name == "FrontCannonMuzzle" && t.gameObject.activeSelf &&
                    t.name != null && t.GetComponentInParent<PirateRoyale.View.UnitView>() != null &&
                    System.Text.RegularExpressions.Regex.IsMatch(t.parent.name, "muzzle"))
                {
                    // parent chain: marker -> blue_muzzle node -> gunboat root
                    Transform n = t.parent;
                    while (n != null && !n.name.Contains("Gunboat")) n = n.parent;
                    if (n != null) { marker = t; break; }
                }
            }
            Assert.That(marker, Is.Not.Null, "gunboat muzzle marker found (FindMuzzle matched blue_muzzle)");
        }
    }
}
