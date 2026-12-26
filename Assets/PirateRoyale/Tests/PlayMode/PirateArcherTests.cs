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
        public IEnumerator PirateArcher_RunsIdlesAndShootsWithAnimations()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            // Archer far from the enemy shark so she must RUN toward it first;
            // the enemy then gets parked inside bolt range for the shot test.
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
            foreach (var state in new[] { "Idle", "Run", "Attack" })
                Assert.That(animator.HasState(0, Animator.StringToHash(state)), Is.True, $"controller has {state} state");
            Assert.That(animator.parameters.Any(p => p.name == "Moving" &&
                p.type == AnimatorControllerParameterType.Bool), Is.True, "controller has Moving bool");

            // While advancing she must be in Run with moving legs.
            var foot = FindDeep(view.transform, "foot.L");
            Assert.That(foot, Is.Not.Null, "foot.L bone present in the FBX rig");
            // Prop regression ("bow not moving, arrow not seen"): Unity's FBX
            // importer flattens Blender bone-parented meshes to the model
            // root. The builder reparents Crossbow/Bolt under hand.R; the
            // crossbow's root-local offset must therefore CHANGE between the
            // run carry and the attack aim, and the bolt must render.
            var crossbowEarly = FindDeep(view.transform, "Crossbow");
            var boltEarly = FindDeep(view.transform, "Bolt");
            Assert.That(crossbowEarly, Is.Not.Null, "Crossbow node present");
            Assert.That(boltEarly, Is.Not.Null, "Bolt node present");
            var boltRend = boltEarly.GetComponentInChildren<Renderer>(true);
            Assert.That(boltRend, Is.Not.Null, "Bolt has a renderer");
            Assert.That(boltRend.enabled, Is.True, "Bolt renderer enabled (arrow visible)");
            Vector3 footA = foot.position;
            Vector3 rootA = view.transform.position;
            Vector3 crossbowLocalRun = view.transform.InverseTransformPoint(crossbowEarly.position);
            float maxFootExcursion = 0f;
            bool sawRun = false;
            var runHash = Animator.StringToHash("Run");
            for (int i = 0; i < 120; i++)
            {
                yield return null;
                maxFootExcursion = Mathf.Max(maxFootExcursion, Vector3.Distance(foot.position, footA));
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == runHash) sawRun = true;
            }
            Assert.That(sawRun, Is.True, "Run state plays while advancing");
            Assert.That(maxFootExcursion, Is.GreaterThan(0.02f),
                $"legs animate while running (excursion {maxFootExcursion:F3} m)");

            // Heading: the crossbow (held forward) must lead the swim/run
            // velocity — model faces travel direction at yaw 0.
            var vel = view.transform.position - rootA; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "archer actually advances");
            var crossbow = FindDeep(view.transform, "Crossbow");
            var hips = FindDeep(view.transform, "hips");
            Assert.That(crossbow, Is.Not.Null, "Crossbow mesh present");
            Assert.That(hips, Is.Not.Null, "hips bone present");
            Vector3 fwdAxis = crossbow.position - hips.position; fwdAxis.y = 0f;
            Debug.Log($"[PirateArcherTests] heading vel={vel.normalized} crossbowAxis={fwdAxis.normalized} " +
                      $"crossbow={crossbow.position} hips={hips.position}");
            Assert.That(Vector3.Dot(fwdAxis.normalized, vel.normalized), Is.GreaterThan(0.2f),
                "crossbow leads the travel direction (model faces travel direction)");

            RenderProof(view);

            // Shoot: park the enemy shark inside bolt range; the Attack
            // state must play on the fire edge and damage the prey.
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "trained_shark" && e.Side == Side.Enemy);
            Assert.That(prey, Is.Not.Null);
            prey.X = entity.X;
            prey.Z = entity.Z - 180f;
            prey.Hp = prey.MaxHp;
            prey.Dmg = 0f; // harmless: bolt flight + cooldown need sim-time to elapse
            float preyHp = prey.Hp;
            bool sawAttack = false;
            float maxCrossbowLocalShift = 0f;
            var atkHash = Animator.StringToHash("Attack");
            for (int i = 0; i < 900 && !sawAttack; i++)
            {
                yield return null;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == atkHash)
                {
                    sawAttack = true;
                    maxCrossbowLocalShift = Vector3.Distance(
                        view.transform.InverseTransformPoint(crossbowEarly.position), crossbowLocalRun);
                }
            }
            Assert.That(sawAttack, Is.True, "Attack (aim/fire) state plays when the archer shoots");
            // Keep sampling through the aim peak (state entry is the raise start).
            for (int i = 0; i < 180; i++)
            {
                yield return null;
                maxCrossbowLocalShift = Mathf.Max(maxCrossbowLocalShift, Vector3.Distance(
                    view.transform.InverseTransformPoint(crossbowEarly.position), crossbowLocalRun));
            }
            Assert.That(maxCrossbowLocalShift, Is.GreaterThan(0.03f),
                $"crossbow follows the hand into the aim pose (local shift {maxCrossbowLocalShift:F3} m)");
            // Batchmode render frames outrun FixedUpdate sim ticks, so wait
            // on sim progress (cooldown + projectile flight), not frame count.
            for (int i = 0; i < 6000 && prey.Hp >= preyHp; i++)
                yield return null;
            Assert.That(prey.Hp, Is.LessThan(preyHp), "the bolt damages the prey");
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
