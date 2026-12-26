using System.Collections;
using System.IO;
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
    public class PirateArcherTests
    {
        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var hit = FindDeep(c, name);
                if (hit != null) return hit;
            }
            return null;
        }

        [UnityTest]
        public IEnumerator PirateArcher_IdlesOnRaftTurnsToTargetAndFiresArrows()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            // Archer far from the enemy shark so she must glide toward it first;
            // the enemy then gets parked off to her side for the turn-to-target shot.
            Assert.That(bc.Sim.TryDeploy(Side.Player, "pirate_archer", -150f, 250f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "trained_shark", 300f, -350f, -1, out _), Is.True);
            for (int i = 0; i < 25; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith("pirate_archer")) { view = v; break; }
            }
            Assert.That(view, Is.Not.Null, "pirate archer view spawned from the library prefab");
            var entity = bc.Sim.Entities.Find(x => x.Id == view.EntityId);
            Assert.That(entity, Is.Not.Null);
            Assert.That(entity.TerrainType, Is.EqualTo(PirateRoyale.Data.Terrain.Water));

            var animator = view.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, "pirate archer prefab carries an Animator");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null, "animator has a controller");
            var idleHash = Animator.StringToHash("Idle");
            var atkHash = Animator.StringToHash("Attack");
            Assert.That(animator.HasState(0, idleHash), Is.True, "controller has Idle state");
            Assert.That(animator.HasState(0, atkHash), Is.True, "controller has Attack state");
            Assert.That(animator.HasState(0, Animator.StringToHash("Run")), Is.False,
                "no walk/run locomotion — she idles on the raft");

            // Shots spawn from the crossbow muzzle node.
            Assert.That(view.TryGetMuzzleWorld(out var muzzlePos), Is.True, "muzzle world position resolved");
            Assert.That(muzzlePos.y, Is.GreaterThan(0.2f), "muzzle sits at crossbow height");

            // Prop regression ("bow not moving, arrow not seen"): Unity's FBX
            // importer flattens Blender bone-parented meshes to the model
            // root. The builder reparents Crossbow/Arrow/Muzzle under hand.R;
            // the crossbow's root-local offset must therefore CHANGE between
            // idle carry and the attack aim, and the arrow must render.
            var crossbow = FindDeep(view.transform, "Crossbow");
            var arrow = FindDeep(view.transform, "Arrow");
            Assert.That(crossbow, Is.Not.Null, "Crossbow node present");
            Assert.That(arrow, Is.Not.Null, "Arrow node present");
            var arrowRend = arrow.GetComponentInChildren<Renderer>(true);
            Assert.That(arrowRend, Is.Not.Null, "Arrow has a renderer");
            Assert.That(arrowRend.enabled, Is.True, "Arrow renderer enabled (loaded bolt visible)");

            // While gliding she stays in Idle (no walk cycle on the raft) and
            // the feet do not stride relative to the root.
            var foot = FindDeep(view.transform, "foot.L");
            Assert.That(foot, Is.Not.Null, "foot.L bone present in the FBX rig");
            Vector3 rootA = view.transform.position;
            Vector3 crossbowLocalIdle = view.transform.InverseTransformPoint(crossbow.position);
            float maxFootLocalExcursion = 0f;
            Vector3 footLocalA = view.transform.InverseTransformPoint(foot.position);
            bool sawIdle = false;
            for (int i = 0; i < 120; i++)
            {
                yield return null;
                float ex = Vector3.Distance(view.transform.InverseTransformPoint(foot.position), footLocalA);
                maxFootLocalExcursion = Mathf.Max(maxFootLocalExcursion, ex);
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == idleHash) sawIdle = true;
            }
            Assert.That(sawIdle, Is.True, "Idle plays while gliding on the raft");
            Assert.That(maxFootLocalExcursion, Is.LessThan(0.03f),
                $"feet do not walk on the raft (local excursion {maxFootLocalExcursion:F3} m)");

            // Heading while gliding: the crossbow (held forward) leads velocity.
            var vel = view.transform.position - rootA; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "archer actually advances (glides)");
            var hips = FindDeep(view.transform, "hips");
            Assert.That(hips, Is.Not.Null, "hips bone present");
            Vector3 fwdAxis = crossbow.position - hips.position; fwdAxis.y = 0f;
            Debug.Log($"[PirateArcherTests] heading vel={vel.normalized} crossbowAxis={fwdAxis.normalized} " +
                      $"crossbow={crossbow.position} hips={hips.position}");
            Assert.That(Vector3.Dot(fwdAxis.normalized, vel.normalized), Is.GreaterThan(0.2f),
                "crossbow leads the travel direction (model faces travel direction)");

            RenderProof(view);

            // Shoot: park the enemy shark off to her right-rear side inside
            // bolt range. She must turn to face it, play Attack, spawn an
            // Arrow projectile from the muzzle, and damage it.
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "trained_shark" && e.Side == Side.Enemy);
            Assert.That(prey, Is.Not.Null);
            prey.X = entity.X + 150f;
            prey.Z = entity.Z + 60f;
            prey.Hp = prey.MaxHp;
            prey.Dmg = 0f; // harmless: bolt flight + cooldown need sim-time to elapse
            float preyHp = prey.Hp;
            bool sawAttack = false, sawArrow = false;
            float maxCrossbowLocalShift = 0f;
            float bestFacingDot = -1f;
            for (int i = 0; i < 6000; i++)
            {
                yield return null;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == atkHash)
                {
                    sawAttack = true;
                    maxCrossbowLocalShift = Vector3.Distance(
                        view.transform.InverseTransformPoint(crossbow.position), crossbowLocalIdle);
                }
                if (bc.Sim.Projectiles.Any(p => p.Kind == ProjKind.Arrow)) sawArrow = true;
                Vector3 toPrey = new Vector3((prey.X - entity.X) / 100f, 0f, -(prey.Z - entity.Z) / 100f);
                if (toPrey.sqrMagnitude > 0.0001f)
                {
                    Vector3 fwd = view.transform.forward; fwd.y = 0f;
                    bestFacingDot = Mathf.Max(bestFacingDot,
                        Vector3.Dot(fwd.normalized, toPrey.normalized));
                }
                if (sawAttack && sawArrow && prey.Hp < preyHp && bestFacingDot > 0.6f &&
                    maxCrossbowLocalShift > 0.03f)
                    break;
            }
            Assert.That(sawAttack, Is.True, "Attack (aim/fire) state plays when the archer shoots");
            Assert.That(sawArrow, Is.True, "an Arrow projectile is spawned on fire");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "the arrow damages the prey");
            Assert.That(maxCrossbowLocalShift, Is.GreaterThan(0.03f),
                $"crossbow follows the hand into the aim pose (local shift {maxCrossbowLocalShift:F3} m)");
            Assert.That(bestFacingDot, Is.GreaterThan(0.6f),
                $"archer turns to face her target (best facing dot {bestFacingDot:F2})");
        }

        private static void RenderProof(UnitView view)
        {
            Vector3 target = view.transform.position;
            var hidden = new System.Collections.Generic.List<Renderer>();
            foreach (var r in Object.FindObjectsOfType<Renderer>())
            {
                if (r.transform.IsChildOf(view.transform)) continue;
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            var bar = view.transform.Find("BarGroup");
            bool barWas = bar != null && bar.gameObject.activeSelf;
            if (bar != null) bar.gameObject.SetActive(false);

            var camGo = new GameObject("ArcherProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.35f, 0.55f, 0.65f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 35f;
            cam.transform.position = target + new Vector3(1.15f, 0.55f, 1.25f);
            cam.transform.LookAt(target + Vector3.up * 0.35f);
            var rt = new RenderTexture(640, 480, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "pirate_archer_proof.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
            Debug.Log($"[PirateArcherTests] proof render -> {path}");
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            foreach (var r in hidden) if (r != null) r.enabled = true;
            if (bar != null) bar.gameObject.SetActive(barWas);
        }
    }
}
