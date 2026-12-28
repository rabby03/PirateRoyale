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
    public class DolphinRiderTests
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
        public IEnumerator DolphinRider_SwimsDolphinStyleAndRamsWithFace()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "dolphin_rider", -240f, 220f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "pirate_archer", -240f, -200f, -1, out _), Is.True);
            for (int i = 0; i < 30; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith("dolphin_rider")) { view = v; break; }
            }
            Assert.That(view, Is.Not.Null, "dolphin_rider view spawned from the library prefab");
            var entity = bc.Sim.Entities.Find(x => x.Id == view.EntityId);
            Assert.That(entity, Is.Not.Null);
            Assert.That(entity.TerrainType, Is.EqualTo(PirateRoyale.Data.Terrain.Water));

            var animator = view.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, "dolphin_rider prefab carries an Animator");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null, "animator has a controller");
            Assert.That(animator.HasState(0, Animator.StringToHash("Swim")), Is.True, "controller has Swim state");
            Assert.That(animator.HasState(0, Animator.StringToHash("Attack")), Is.True, "controller has Attack state");

            var fluke = FindDeep(view.transform, "fluke");
            var headBone = FindDeep(view.transform, "head");
            var riderHead = FindDeep(view.transform, "rider_head");
            Assert.That(fluke, Is.Not.Null, "fluke bone present in merged FBX rig");
            Assert.That(headBone, Is.Not.Null, "head bone present in merged FBX rig");
            Assert.That(riderHead, Is.Not.Null, "rider_head bone present in merged FBX rig");

            Vector3 rootA = view.transform.position;
            float minFlukeLocalY = float.PositiveInfinity, maxFlukeLocalY = float.NegativeInfinity;
            float minFlukeLocalX = float.PositiveInfinity, maxFlukeLocalX = float.NegativeInfinity;
            for (int i = 0; i < 120; i++)
            {
                yield return null;
                Vector3 lp = view.transform.InverseTransformPoint(fluke.position);
                minFlukeLocalY = Mathf.Min(minFlukeLocalY, lp.y);
                maxFlukeLocalY = Mathf.Max(maxFlukeLocalY, lp.y);
                minFlukeLocalX = Mathf.Min(minFlukeLocalX, lp.x);
                maxFlukeLocalX = Mathf.Max(maxFlukeLocalX, lp.x);
            }
            float spanY = maxFlukeLocalY - minFlukeLocalY;
            float spanX = maxFlukeLocalX - minFlukeLocalX;
            Debug.Log($"[DolphinRiderTests] Swim fluke spanY={spanY:F3} spanX={spanX:F3}");
            Assert.That(spanY, Is.GreaterThan(0.08f),
                $"dolphin fluke moves strongly UP/DOWN while swimming (spanY={spanY:F3} m)");
            Assert.That(spanY, Is.GreaterThan(spanX * 2f),
                $"dolphin swims vertically (spanY={spanY:F3} >> spanX={spanX:F3})");

            // Heading: the dolphin's head/face must lead along the swim velocity.
            var vel = view.transform.position - rootA; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "dolphin swims forward");
            Vector3 axis = headBone.position - fluke.position; axis.y = 0f;
            float dot = Vector3.Dot(axis.normalized, vel.normalized);
            Debug.Log($"[DolphinRiderTests] heading dot={dot:F3} vel={vel.normalized} axis={axis.normalized}");
            Assert.That(dot, Is.GreaterThan(0.6f),
                $"dolphin head leads the swim velocity (dot={dot:F2})");

            // Swim proof render (side-profile relative to facing).
            RenderProof(view, "swim");

            // Face-ram attack against a side-parked water enemy.
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "pirate_archer" && e.Side == Side.Enemy);
            Assert.That(prey, Is.Not.Null);
            prey.Speed = 0f;
            prey.Dmg = 0f;
            prey.Hp = prey.MaxHp;
            float preyHp = prey.Hp;
            prey.X = entity.X + 42f;
            prey.Z = entity.Z;
            bool sawAttack = false;
            bool capturedAtk = false;
            float bestDot = -1f;
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                prey.X = entity.X + 42f;
                prey.Z = entity.Z;
                prey.Speed = 0f;
                var st = animator.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == Animator.StringToHash("Attack"))
                {
                    sawAttack = true;
                    if (!capturedAtk && st.normalizedTime >= 0.35f)
                    {
                        capturedAtk = true;
                        RenderProof(view, "attack");
                    }
                }
                Vector3 axis2 = headBone.position - fluke.position; axis2.y = 0f;
                Vector3 toPrey = ArenaView.ToUnity(prey.X, prey.Z) - view.transform.position; toPrey.y = 0f;
                if (axis2.sqrMagnitude > 0.0001f && toPrey.sqrMagnitude > 0.0001f)
                    bestDot = Mathf.Max(bestDot, Vector3.Dot(axis2.normalized, toPrey.normalized));
                if (sawAttack && capturedAtk && prey.Hp < preyHp && bestDot > 0.6f) break;
            }
            Assert.That(sawAttack, Is.True, "Attack (face-ram) state plays on fire edge");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "face-ram damages the water prey");
            Assert.That(bestDot, Is.GreaterThan(0.6f),
                $"dolphin turns its face toward side target when attacking (best dot={bestDot:F2})");
        }

        private static void RenderProof(UnitView view, string tag)
        {
            var camGo = new GameObject("DolphinProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 35f;
            cam.backgroundColor = new Color(0.18f, 0.38f, 0.55f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            Vector3 p = view.transform.position + Vector3.up * 0.3f;
            Vector3 right = view.transform.right;
            camGo.transform.position = p + right * 2.8f + Vector3.up * 0.55f;
            camGo.transform.LookAt(p);
            var rt = new RenderTexture(640, 480, 24);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", $"dolphin_rider_proof_{tag}.png"));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(rt);
        }
    }
}
