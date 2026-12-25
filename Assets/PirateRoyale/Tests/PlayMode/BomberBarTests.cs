using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PirateRoyale.Data;
using PirateRoyale.UI;
using PirateRoyale.View;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PirateRoyale.PlayTests
{
    public class BomberBarTests
    {
        private static Color FgColor(UnitView v)
        {
            var f = typeof(UnitView).GetField("_fg", BindingFlags.NonPublic | BindingFlags.Instance);
            var fg = (Transform)f.GetValue(v);
            Assert.That(fg, Is.Not.Null, "UnitView._fg must reference the live Fg (EnsureBar/Collect regression)");
            var r = fg.GetComponent<Renderer>();
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            Assert.That(mpb.HasColor("_BaseColor"), Is.True, "Fg must carry the team-colour property block from Bind");
            return mpb.GetColor("_BaseColor");
        }

        private static Transform FgOf(UnitView v)
        {
            var f = typeof(UnitView).GetField("_fg", BindingFlags.NonPublic | BindingFlags.Instance);
            return (Transform)f.GetValue(v);
        }

        [UnityTest]
        public IEnumerator BomberParrots_BarIsTeamColouredAndTracksHp()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f; bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "bomber_parrots", -100f, 200f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "bomber_parrots", 100f, -200f, -1, out _), Is.True);
            for (int i = 0; i < 45; i++) yield return null;

            UnitView playerBird = null, enemyBird = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null ||
                    !v.PrefabKey.StartsWith("bomber_parrots")) continue;
                var e = bc.Sim.Entities.Find(x => x.Id == v.EntityId);
                if (e == null) continue;
                if (e.Side == Side.Player && playerBird == null) playerBird = v;
                if (e.Side == Side.Enemy && enemyBird == null) enemyBird = v;
            }
            Assert.That(playerBird, Is.Not.Null, "player bomber view");
            Assert.That(enemyBird, Is.Not.Null, "enemy bomber view");

            // Team colours, not white: player green, enemy red (UnitView.Bind).
            var pc = FgColor(playerBird);
            var ec = FgColor(enemyBird);
            Assert.That(pc.g, Is.GreaterThan(0.5f), "player bar green, got " + pc);
            Assert.That(ec.r, Is.GreaterThan(0.5f), "enemy bar red, got " + ec);

            // Fill tracks HP live (and therefore resets to full for a fresh
            // pooled view at full HP in a new match).
            var fg = FgOf(playerBird);
            float fullW = fg.localScale.x;
            Assert.That(fullW, Is.GreaterThan(0.1f), "fill starts at full width");
            var playerEntity = bc.Sim.Entities.Find(x => x.Id == playerBird.EntityId);
            playerEntity.Hp = playerEntity.MaxHp * 0.5f;
            yield return null; yield return null;
            Assert.That(fg.localScale.x, Is.LessThan(fullW * 0.75f), "fill shrinks with HP");
            playerEntity.Hp = playerEntity.MaxHp;
            yield return null; yield return null;
            Assert.That(fg.localScale.x, Is.GreaterThan(fullW * 0.9f), "fill resets to full at full HP");
        }

        [UnityTest]
        public IEnumerator BomberParrots_BarResetsAfterRedeploy()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            UnitView FindBird(Side side)
            {
                foreach (var v in Object.FindObjectsOfType<UnitView>())
                {
                    if (!v.gameObject.activeInHierarchy || v.PrefabKey == null ||
                        !v.PrefabKey.StartsWith("bomber_parrots")) continue;
                    var e = bc.Sim.Entities.Find(x => x.Id == v.EntityId);
                    if (e != null && e.Side == side) return v;
                }
                return null;
            }

            // --- player side: damage -> die -> redeploy ---
            bc.Sim.PlayerElixir = 10f; bc.Sim.EnemyElixir = 0f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "bomber_parrots", -100f, 200f, -1, out _), Is.True);
            for (int i = 0; i < 20; i++) yield return null;
            var bird = FindBird(Side.Player);
            Assert.That(bird, Is.Not.Null, "player bomber view (first deploy)");
            var fg1 = FgOf(bird);
            float nominalFullW = fg1.localScale.x;
            Assert.That(nominalFullW, Is.GreaterThan(0.1f), "fill nominal width captured");

            foreach (var e in bc.Sim.Entities.Where(x => x.CardId == "bomber_parrots" && x.Side == Side.Player))
                e.Hp = e.MaxHp * 0.3f;
            yield return null; yield return null;
            Assert.That(fg1.localScale.x, Is.LessThan(nominalFullW * 0.6f), "fill shrinks when damaged");

            foreach (var e in bc.Sim.Entities.Where(x => x.CardId == "bomber_parrots" && x.Side == Side.Player))
                e.Hp = 0f;
            for (int i = 0; i < 15; i++) yield return null;

            bc.Sim.PlayerElixir = 10f; bc.Sim.EnemyElixir = 0f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "bomber_parrots", -100f, 200f, -1, out _), Is.True);
            for (int i = 0; i < 20; i++) yield return null;
            var bird2 = FindBird(Side.Player);
            Assert.That(bird2, Is.Not.Null, "player bomber view (redeploy)");
            var pc = FgColor(bird2);
            Assert.That(pc.g, Is.GreaterThan(0.5f), "redeployed player bar green again, got " + pc);
            var fg2 = FgOf(bird2);
            Assert.That(fg2.localScale.x, Is.GreaterThan(nominalFullW * 0.9f),
                $"redeployed fill resets to full (was {fg2.localScale.x:F3}, nominal {nominalFullW:F3})");

            // --- enemy side: colour must come back red on redeploy too ---
            bc.Sim.EnemyElixir = 10f; bc.Sim.PlayerElixir = 0f;
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "bomber_parrots", 100f, -200f, -1, out _), Is.True);
            for (int i = 0; i < 20; i++) yield return null;
            foreach (var e in bc.Sim.Entities.Where(x => x.CardId == "bomber_parrots" && x.Side == Side.Enemy))
                e.Hp = 0f;
            for (int i = 0; i < 15; i++) yield return null;

            bc.Sim.EnemyElixir = 10f; bc.Sim.PlayerElixir = 0f;
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "bomber_parrots", 100f, -200f, -1, out _), Is.True);
            for (int i = 0; i < 20; i++) yield return null;
            var enemyBird2 = FindBird(Side.Enemy);
            Assert.That(enemyBird2, Is.Not.Null, "enemy bomber view (redeploy)");
            var ec = FgColor(enemyBird2);
            Assert.That(ec.r, Is.GreaterThan(0.5f), "redeployed enemy bar red again, got " + ec);
        }
    }
}
