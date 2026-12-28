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
    public class SharkDragonTests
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
        public IEnumerator SharkDragon_SwimsAndBitesWithAnimations()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "shark_dragon", -100f, 200f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "dolphin_rider", 100f, -200f, -1, out _), Is.True);
            for (int i = 0; i < 30; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith("shark_dragon")) { view = v; break; }
            }
            Assert.That(view, Is.Not.Null, "shark dragon view spawned from the library prefab");
            var entity = bc.Sim.Entities.Find(x => x.Id == view.EntityId);
            Assert.That(entity, Is.Not.Null);
            Assert.That(entity.TerrainType, Is.EqualTo(PirateRoyale.Data.Terrain.Water));

            var animator = view.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, "shark dragon prefab carries an Animator");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null, "animator has a controller");
            Assert.That(animator.HasState(0, Animator.StringToHash("Swim")), Is.True, "controller has Swim state");
            Assert.That(animator.HasState(0, Animator.StringToHash("Attack")), Is.True, "controller has Attack state");

            // The Swim loop must actually move the tail (not bind pose).
            var tail = FindDeep(view.transform, "tail_04");
            Assert.That(tail, Is.Not.Null, "tail_04 bone present in the FBX rig");
            Vector3 tailA = tail.position;
            Vector3 rootA = view.transform.position;
            // Wing regression guard: the first export's fold rotations stacked
            // down the wing chain and wrapped wingtips across/under the body
            // (tips beside the head, local z > 0). Folded tips point backward
            // (local z < -0.3) for the whole swim loop.
            var tipL = FindDeep(view.transform, "wing_finger_02.L");
            var tipR = FindDeep(view.transform, "wing_finger_02.R");
            Assert.That(tipL, Is.Not.Null, "left wingtip bone present");
            Assert.That(tipR, Is.Not.Null, "right wingtip bone present");
            float maxTipLocalZ = float.NegativeInfinity;
            float maxTailExcursion = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                maxTailExcursion = Mathf.Max(maxTailExcursion, Vector3.Distance(tail.position, tailA));
                maxTipLocalZ = Mathf.Max(maxTipLocalZ,
                    view.transform.InverseTransformPoint(tipL.position).z,
                    view.transform.InverseTransformPoint(tipR.position).z);
            }
            Assert.That(maxTipLocalZ, Is.LessThan(-0.25f),
                $"wingtips stay folded behind the body (max tip local z {maxTipLocalZ:F2})");
            Assert.That(maxTailExcursion, Is.GreaterThan(0.01f),
                $"tail animates while swimming (excursion {maxTailExcursion:F3} m)");

            // Heading: the head bone must lead along the swim velocity
            // (model yaw verified — raw FBX faced backwards).
            var vel = view.transform.position - rootA; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "dragon actually swims");
            var headBone = FindDeep(view.transform, "head");
            var tailBone = FindDeep(view.transform, "tail_06");
            Assert.That(headBone, Is.Not.Null, "head bone present");
            Assert.That(tailBone, Is.Not.Null, "tail_06 bone present");
            Vector3 axis = headBone.position - tailBone.position; axis.y = 0f;
            Debug.Log($"[SharkDragonTests] heading vel={vel.normalized} axis={axis.normalized} " +
                      $"head={headBone.position} tail={tailBone.position}");
            Assert.That(Vector3.Dot(axis.normalized, vel.normalized), Is.GreaterThan(0.5f),
                "head leads the swim direction (model faces travel direction)");

            // Proof render: frame the beast and save a PNG.
            RenderProof(view);

            // Bite: park the enemy shark right in front of the dragon and
            // expect the Attack state on the animator (UnitView fire edge).
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy);
            Assert.That(prey, Is.Not.Null);
            prey.X = entity.X;
            prey.Z = entity.Z - 45f;
            prey.Hp = prey.MaxHp;
            float preyHp = prey.Hp;
            bool sawAttack = false;
            for (int i = 0; i < 900 && !sawAttack; i++)
            {
                yield return null;
                var st = animator.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == Animator.StringToHash("Attack")) sawAttack = true;
            }
            Assert.That(sawAttack, Is.True, "Attack (bite) state plays when the dragon fires");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "the bite damages the prey");

            // Rotation: park the prey BESIDE the (now stationary) dragon.
            // It must turn to face the side target while biting, not keep
            // its last travel heading.
            prey.Speed = 0f;
            prey.Hp = prey.MaxHp;
            float sideHp = prey.Hp;
            prey.X = entity.X + 45f;
            prey.Z = entity.Z;
            var head2 = FindDeep(view.transform, "head");
            var tail2 = FindDeep(view.transform, "tail_06");
            float bestDot = -1f;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                prey.X = entity.X + 45f;
                prey.Z = entity.Z;
                prey.Speed = 0f;
                if (head2 == null || tail2 == null) break;
                Vector3 axis2 = head2.position - tail2.position; axis2.y = 0f;
                Vector3 toPrey = ArenaView.ToUnity(prey.X, prey.Z) - view.transform.position; toPrey.y = 0f;
                if (axis2.sqrMagnitude > 0.0001f && toPrey.sqrMagnitude > 0.0001f)
                    bestDot = Mathf.Max(bestDot, Vector3.Dot(axis2.normalized, toPrey.normalized));
            }
            Assert.That(prey.Hp, Is.LessThan(sideHp), "dragon bites the side-parked midway prey");
            Assert.That(bestDot, Is.GreaterThan(0.6f),
                $"dragon rotates to face its target while attacking (best heading dot {bestDot:F2})");
        }

        /// <summary>The anti-air jelly is a polished layered creature shot:
        /// pulsing bell + tentacle strands + particle trail, all pooled and
        /// visible in flight (not a plain tinted ball).</summary>
        [UnityTest]
        public IEnumerator SharkDragon_JellyProjectileIsLayeredCreatureWithParticles()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "bomber_parrots", 0f, -200f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Player, "shark_dragon", 0f, 200f, -1, out _), Is.True);
            var air = bc.Sim.Entities.First(e => e.CardId == "bomber_parrots" && e.Side == Side.Enemy);
            var dragon = bc.Sim.Entities.First(e => e.CardId == "shark_dragon" && e.Side == Side.Player);
            // Bombers ignore the dragon (they only hunt ships) and would
            // outrun it — park them like the old gull prey (which chased it).
            foreach (var b in bc.Sim.Entities.Where(e => e.CardId == "bomber_parrots")) { b.Speed = 0f; b.Dmg = 0f; }
            dragon.X = air.X;
            dragon.Z = air.Z + 45f; // in jelly range of the air troop

            bool sawJelly = false;
            int tentacles = 0;
            int effects = 0;
            for (int i = 0; i < 240 && !sawJelly; i++)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                if (bc.Arena.ActiveJellyCount > 0)
                {
                    sawJelly = true;
                    tentacles = bc.Arena.ActiveJellyTentacleCount;
                    effects = bc.Arena.ActiveEffectsCount;
                }
            }
            Assert.That(sawJelly, Is.True, "layered jelly bell visible in flight");
            Assert.That(tentacles, Is.GreaterThanOrEqualTo(5),
                $"five tentacle strands trail the jelly (saw {tentacles})");
            Assert.That(effects, Is.GreaterThan(0), "jelly particle trail/effects active");

            // Proof render: frame a live jelly close-up.
            // Deterministic proof: inject a mid-flight jelly into the sim,
            // sync the views manually, and render that same frame (catching
            // a natural 3-tick flight in a coroutine is frame-pacing flaky).
            bc.Sim.EnemyElixir = 0f;
            var jp = new Projectile
            {
                Side = Side.Player, SpellKind = SpellProjKind.Unit, Kind = ProjKind.WaterJelly,
                X = air.X + 30f, Z = air.Z + 90f, Tx = air.X, Tz = air.Z,
                Y = 24f, Spd = 460f, Dmg = 0f, Radius = 60f, ColorKey = "water_jelly"
            };
            bc.Sim.Projectiles.Add(jp);
            bc.Arena.SyncProjectiles(bc.Sim, bc.Sim.Bal);
            Assert.That(bc.Arena.ActiveJellyCount, Is.GreaterThan(0), "injected jelly synced as layered bell");
            Assert.That(bc.Arena.ActiveJellyTentacleCount, Is.GreaterThanOrEqualTo(5),
                "injected jelly tentacles synced");

            Vector3 focus = ArenaView.ToUnity(jp.X, jp.Z);
            focus.y = 0.72f;
            // Hide unit views so the pooled jelly parts are clean.
            var hiddenProof = new System.Collections.Generic.List<Renderer>();
            foreach (var r in Object.FindObjectsOfType<Renderer>())
            {
                if (r.GetComponentInParent<UnitView>() == null) continue;
                if (r.enabled) { r.enabled = false; hiddenProof.Add(r); }
            }
            var camGo = new GameObject("JellyProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.10f, 0.28f, 0.38f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 40f;
            cam.transform.position = focus + new Vector3(2.0f, 0.45f, 0.9f);
            cam.transform.LookAt(focus);
            var rt = new RenderTexture(640, 480, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "jelly_proof.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
            Debug.Log($"[SharkDragonTests] jelly proof -> {path}");
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            foreach (var r in hiddenProof) if (r != null) r.enabled = true;
            bc.Sim.Projectiles.Remove(jp);

            bc.ExitToHub();
        }

        private static void RenderProof(UnitView view)
        {
            Vector3 target = view.transform.position;
            // Isolate the dragon: hide every other renderer (decor, ships,
            // island) and its own health bar for a clean model shot.
            var hidden = new System.Collections.Generic.List<Renderer>();
            foreach (var r in Object.FindObjectsOfType<Renderer>())
            {
                if (r.transform.IsChildOf(view.transform)) continue;
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            var bar = view.transform.Find("BarGroup");
            bool barWas = bar != null && bar.gameObject.activeSelf;
            if (bar != null) bar.gameObject.SetActive(false);

            var camGo = new GameObject("SharkProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.35f, 0.55f, 0.65f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 35f;
            // Close three-quarter from the front-side (player dragon heads
            // Unity +Z) so heading + waterline read in the frame.
            cam.transform.position = target + new Vector3(1.45f, 0.55f, 1.55f);
            cam.transform.LookAt(target + Vector3.up * 0.05f);
            var rt = new RenderTexture(640, 480, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "shark_dragon_proof.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
            Debug.Log($"[SharkDragonTests] proof render -> {path}");
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            foreach (var r in hidden) if (r != null) r.enabled = true;
            if (bar != null) bar.gameObject.SetActive(barWas);
        }
    }
}
