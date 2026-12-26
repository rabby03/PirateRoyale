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
    public class DuckMusketeerTests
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
        public IEnumerator DuckMusketeer_IdlesAimsAndShoots()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "duck_musketeer", -150f, 250f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "trained_shark", 300f, -350f, -1, out _), Is.True);
            for (int i = 0; i < 25; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith("duck_musketeer")) { view = v; break; }
            }
            Assert.That(view != null, Is.True, "duck musketeer view spawned from the library prefab");
            var entity = bc.Sim.Entities.Find(x => x.Id == view.EntityId);
            Assert.That(entity != null, Is.True);
            Assert.That(entity.TerrainType, Is.EqualTo(PirateRoyale.Data.Terrain.Water));

            var animator = view.GetComponentInChildren<Animator>(true);
            Assert.That(animator != null, Is.True, "duck prefab carries an Animator");
            Assert.That(animator.runtimeAnimatorController != null, Is.True, "animator has a controller");
            var idleHash = Animator.StringToHash("Idle");
            var atkHash = Animator.StringToHash("Attack");
            Assert.That(animator.HasState(0, idleHash), Is.True, "controller has Idle state");
            Assert.That(animator.HasState(0, atkHash), Is.True, "controller has Attack state");

            // Shots spawn from the musket muzzle node.
            Assert.That(view.TryGetMuzzleWorld(out var muzzlePos), Is.True, "muzzle world position resolved");
            Assert.That(muzzlePos.y, Is.GreaterThan(0.15f), "muzzle sits at musket height");

            var head = FindDeep(view.transform, "Head");
            var musket = FindDeep(view.transform, "Musket");
            Assert.That(head != null, Is.True, "Head bone present (reconstructed rig)");
            Assert.That(musket != null, Is.True, "Musket node present");

            // Glide phase: advancing with Idle playing; muzzle leads velocity
            // (model yaw -90 verified: duck faces travel direction).
            Vector3 rootA = view.transform.position;
            Vector3 headLocalA = view.transform.InverseTransformPoint(head.position);
            bool sawIdle = false;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == idleHash) sawIdle = true;
            }
            Assert.That(sawIdle, Is.True, "Idle plays while gliding");
            var vel = view.transform.position - rootA; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "duck actually advances");
            Vector3 mzAxis = muzzlePos - view.transform.position; mzAxis.y = 0f;
            Debug.Log($"[DuckMusketeerTests] heading vel={vel.normalized} muzzleAxis={mzAxis.normalized} muzzle={muzzlePos}");
            Assert.That(Vector3.Dot(mzAxis.normalized, vel.normalized), Is.GreaterThan(0.2f),
                "musket muzzle leads the travel direction (model faces travel direction)");

            RenderProof(view);

            // Shoot: park the enemy shark inside musket range; Attack state
            // must play, the head must recoil, and the prey must take damage.
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "trained_shark" && e.Side == Side.Enemy);
            Assert.That(prey != null, Is.True);
            prey.X = entity.X;
            prey.Z = entity.Z - 180f;
            prey.Hp = prey.MaxHp;
            prey.Dmg = 0f;
            float preyHp = prey.Hp;
            bool sawAttack = false;
            float maxHeadShift = 0f;
            for (int i = 0; i < 6000; i++)
            {
                yield return null;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == atkHash)
                {
                    sawAttack = true;
                    maxHeadShift = Mathf.Max(maxHeadShift, Vector3.Distance(
                        view.transform.InverseTransformPoint(head.position), headLocalA));
                }
                if (sawAttack && prey.Hp < preyHp && maxHeadShift > 0.015f) break;
            }
            Assert.That(sawAttack, Is.True, "Attack (recoil) state plays when the duck fires");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "musket fire damages the prey");
            Assert.That(maxHeadShift, Is.GreaterThan(0.015f),
                $"head recoils during the shot (local shift {maxHeadShift:F3} m)");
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

            var camGo = new GameObject("DuckProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.35f, 0.55f, 0.65f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 35f;
            cam.transform.position = target + new Vector3(1.15f, 0.6f, 1.3f);
            cam.transform.LookAt(target + Vector3.up * 0.3f);
            var rt = new RenderTexture(640, 480, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "duck_musketeer_proof.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
            Debug.Log($"[DuckMusketeerTests] proof render -> {path}");
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            foreach (var r in hidden) if (r != null) r.enabled = true;
            if (bar != null) bar.gameObject.SetActive(barWas);
        }
    }
}
