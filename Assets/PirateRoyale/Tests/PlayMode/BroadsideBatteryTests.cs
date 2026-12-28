using System.Collections;
using System.Linq;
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
    public class BroadsideBatteryTests
    {
        [UnityTest]
        public IEnumerator Broadside_KingTurnsSideOnAndFiresThreeShells()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "dolphin_rider", 0f, -200f, -1, out _), Is.True);
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy);
            Assert.That(prey != null, Is.True);
            prey.Dmg = 0f;
            prey.Speed = 0f; // parked at the aim point for the shell flight
            float preyHp = prey.Hp;

            var king = bc.Sim.Entities.First(e => e.IsShip && e.Role == UnitRole.King && e.Side == Side.Player);
            UnitView kingView = null;
            for (int i = 0; i < 60 && kingView == null; i++)
            {
                yield return null;
                foreach (var v in Object.FindObjectsOfType<UnitView>())
                    if (v.EntityId == king.Id) kingView = v;
            }
            Assert.That(kingView != null, Is.True, "player king view present");
            // Aim well off the king's default heading (player king faces -z
            // HTML / +z Unity by default; aim to the side instead).
            float aimX = prey.X + 150f, aimZ = prey.Z;
            prey.X = aimX; // cluster at the aim point

            // Real input flow (not direct sim deploy): TryDeploySelected
            // drains the SpellCast event immediately, rotating the King.
            bc.Sim.Hand[0] = "broadside_battery";
            bc.SelectedSlot = 0;
            Assert.That(bc.TryDeploySelected(aimX, aimZ), Is.True,
                "broadside battery cast via selected-card flow");

            bool sawShells = false, sawFx = false, sawFireGlow = false;
            float minAbsFacingDot = 1f;
            for (int i = 0; i < 6000; i++)
            {
                yield return null;
                if (bc.Sim.Projectiles.Any(p => p.Kind == ProjKind.Cannon && p.Side == Side.Player &&
                                                p.ColorKey == "fireball"))
                    sawShells = true;
                if (bc.Arena.ActiveFireGlowCount > 0) sawFireGlow = true;
                if (bc.Arena.ActiveEffectsCount > 0 || bc.Arena.ActiveCannonballCount > 0)
                    sawFx = true;
                Vector3 toAim = new Vector3((aimX - king.X) / 100f, 0f, -(aimZ - king.Z) / 100f);
                Vector3 fwd = kingView.transform.forward; fwd.y = 0f;
                if (toAim.sqrMagnitude > 0.0001f && fwd.sqrMagnitude > 0.0001f)
                    minAbsFacingDot = Mathf.Min(minAbsFacingDot,
                        Mathf.Abs(Vector3.Dot(fwd.normalized, toAim.normalized)));
                if (sawShells && sawFireGlow && prey.Hp < preyHp && minAbsFacingDot < 0.35f) break;
            }
            Assert.That(sawShells, Is.True, "king side cannons spawn fireball shells");
            Assert.That(sawFireGlow, Is.True, "shells show glowing fire heads in flight");
            Assert.That(sawFx, Is.True, "broadside shot produces visible FX (side muzzle puffs / balls)");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "broadside shells damage the aim-point target");
            Assert.That(minAbsFacingDot, Is.LessThan(0.35f),
                $"king turns SIDE-ON to the aim (not bow-front; min |forward.aim| {minAbsFacingDot:F2})");
        }
    }
}
