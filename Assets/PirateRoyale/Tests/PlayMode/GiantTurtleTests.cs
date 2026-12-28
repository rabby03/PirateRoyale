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
    public class GiantTurtleTests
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

        private static void SaveCamShot(Vector3 eye, Vector3 lookAt, string fileName)
        {
            var camGo = new GameObject("GiantTurtleProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.08f, 0.22f, 0.30f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 42f;
            cam.transform.position = eye;
            cam.transform.LookAt(lookAt);

            var rt = new RenderTexture(720, 540, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(720, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 720, 540), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", fileName));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
            Debug.Log($"[GiantTurtleTests] proof -> {path}");

            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        [UnityTest]
        public IEnumerator GiantTurtle_WalksTowardShipLineAndBitesGunboat()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            bc.Sim.EnemyAiCd = 999f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "giant_turtle", 300f, 180f, -1, out _), Is.True);
            bc.Sim.EnemyElixir = 0f;
            for (int i = 0; i < 25; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith("giant_turtle")) { view = v; break; }
            }
            Assert.That(view, Is.Not.Null, "giant_turtle view spawned from UnitPrefabLibrary");
            var entity = bc.Sim.Entities.Find(x => x.Id == view.EntityId);
            Assert.That(entity, Is.Not.Null);
            Assert.That(entity.TargetsKingGunboats, Is.True, "giant turtle targets only King/gunboats like Bomber Parrots");

            var animator = view.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, "Animator attached to Giant Turtle");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
            Assert.That(animator.HasState(0, Animator.StringToHash("Idle")), Is.True, "Idle state exists");
            Assert.That(animator.HasState(0, Animator.StringToHash("Walk")), Is.True, "Walk state exists");
            Assert.That(animator.HasState(0, Animator.StringToHash("Attack")), Is.True, "Attack state exists");

            var headBone = FindDeep(view.transform, "Head");
            var tailBone = FindDeep(view.transform, "Tail_01");
            var footBone = FindDeep(view.transform, "Foot_R");
            Assert.That(headBone, Is.Not.Null, "Head bone present");
            Assert.That(tailBone, Is.Not.Null, "Tail_01 bone present");
            Assert.That(footBone, Is.Not.Null, "Foot_R bone present");

            // Walk: the Moving-driven Walk state plays while advancing, a limb
            // bone swings relative to the root, and the head leads velocity.
            Vector3 rootStart = view.transform.position;
            float minFootDist = float.MaxValue, maxFootDist = 0f;
            bool sawWalk = false;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == Animator.StringToHash("Walk"))
                    sawWalk = true;
                float d = Vector3.Distance(footBone.position, view.transform.position);
                minFootDist = Mathf.Min(minFootDist, d);
                maxFootDist = Mathf.Max(maxFootDist, d);
            }
            Assert.That(sawWalk, Is.True, "Walk state plays while the turtle advances");
            Assert.That(maxFootDist - minFootDist, Is.GreaterThan(0.02f),
                $"Foot_R swings relative to the root while walking (range {maxFootDist - minFootDist:F3}m)");

            Vector3 vel = view.transform.position - rootStart; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.05f), "Giant Turtle moves across the arena");
            Vector3 bodyAxis = headBone.position - tailBone.position; bodyAxis.y = 0f;
            Assert.That(Vector3.Dot(bodyAxis.normalized, vel.normalized), Is.GreaterThan(0.5f),
                "head leads walk velocity direction");

            SaveCamShot(
                view.transform.position + new Vector3(-2.2f, 1.6f, 2.2f),
                view.transform.position + Vector3.up * 0.35f,
                "giant_turtle_walk.png");

            // Bite the nearest enemy gunboat (no intermediary troops involved).
            var gunboat = bc.Sim.Entities.First(e => e.IsShip && e.Side == Side.Enemy && e.Role == UnitRole.Flank);
            Assert.That(gunboat, Is.Not.Null, "enemy gunboat present");
            entity.X = gunboat.X; entity.Z = gunboat.Z + 100f; entity.Cd = 0f;
            float gunboatHp0 = gunboat.Hp;
            bool sawAttack = false;
            for (int i = 0; i < 360; i++)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == Animator.StringToHash("Attack"))
                    sawAttack = true;
                if (sawAttack && gunboat.Hp < gunboatHp0) break;
            }
            Assert.That(sawAttack, Is.True, "Attack state plays when the turtle bites");
            Assert.That(gunboat.Hp, Is.LessThan(gunboatHp0), "Giant Turtle bite damages the gunboat it walked to");

            bc.ExitToHub();
        }
    }
}
