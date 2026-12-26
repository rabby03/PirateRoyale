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
    public class BarrelSpellTests
    {
        [UnityTest]
        public IEnumerator Barrel_KingRotatesToAimAndSideCannonsFire()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "trained_shark", 0f, -200f, -1, out _), Is.True);
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "trained_shark" && e.Side == Side.Enemy);
            Assert.That(prey != null, Is.True);
            prey.Dmg = 0f;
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

            Assert.That(bc.Sim.TryDeploy(Side.Player, "barrel", aimX, aimZ, -1, out _), Is.True);

            bool sawShells = false, sawFx = false;
            float bestFacingDot = -1f;
            for (int i = 0; i < 6000; i++)
            {
                yield return null;
                if (bc.Sim.Projectiles.Any(p => p.Kind == ProjKind.Cannon && p.Side == Side.Player))
                    sawShells = true;
                if (bc.Arena.ActiveEffectsCount > 0 || bc.Arena.ActiveCannonballCount > 0)
                    sawFx = true;
                Vector3 toAim = new Vector3((aimX - king.X) / 100f, 0f, -(aimZ - king.Z) / 100f);
                Vector3 fwd = kingView.transform.forward; fwd.y = 0f;
                if (toAim.sqrMagnitude > 0.0001f && fwd.sqrMagnitude > 0.0001f)
                    bestFacingDot = Mathf.Max(bestFacingDot,
                        Vector3.Dot(fwd.normalized, toAim.normalized));
                if (sawShells && prey.Hp < preyHp && bestFacingDot > 0.7f) break;
            }
            Assert.That(sawShells, Is.True, "king side cannons spawn cannon shells");
            Assert.That(sawFx, Is.True, "barrel shot produces visible FX (muzzle puff / balls)");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "barrel shells damage the aim-point target");
            Assert.That(bestFacingDot, Is.GreaterThan(0.7f),
                $"king rotates its side cannons onto the aim point (best dot {bestFacingDot:F2})");
        }
    }
}
