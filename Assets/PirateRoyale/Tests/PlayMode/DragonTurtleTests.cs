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
    public class DragonTurtleTests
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
            var camGo = new GameObject("DragonTurtleProofCam");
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
            Debug.Log($"[DragonTurtleTests] proof -> {path}");

            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        [UnityTest]
        public IEnumerator DragonTurtle_SwimsAnimatesAndBreathesSynchronizedFireWithProperCollider()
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
            Assert.That(bc.Sim.TryDeploy(Side.Player, "dragon_turtle", -150f, 220f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "dolphin_rider", -150f, -220f, -1, out _), Is.True);
            bc.Sim.EnemyElixir = 0f;
            for (int i = 0; i < 25; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (v.PrefabKey.StartsWith("dragon_turtle")) { view = v; break; }
            }
            Assert.That(view, Is.Not.Null, "dragon_turtle view spawned from UnitPrefabLibrary");
            var entity = bc.Sim.Entities.Find(x => x.Id == view.EntityId);
            Assert.That(entity, Is.Not.Null);

            // Scale (0.6x -> ~1.11 m length) & floating on water assertions
            Assert.That(view.OnWaterNow, Is.True, "Dragon Turtle floats on water");
            Assert.That(view.transform.position.y, Is.InRange(-0.12f, 0.14f),
                $"Dragon Turtle rides the water surface (y={view.transform.position.y:F3}m)");
            var bodyRenderer = view.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.That(bodyRenderer, Is.Not.Null);
            float bodyLen = Mathf.Max(bodyRenderer.bounds.size.x, bodyRenderer.bounds.size.z);
            Assert.That(bodyLen, Is.InRange(0.75f, 1.35f),
                $"Dragon Turtle reduced to 0.6x scale (~1.11m, measured {bodyLen:F2}m)");

            // Collider check: single coarse CapsuleCollider on root, no overlapping child colliders
            var colliders = view.GetComponentsInChildren<Collider>(true);
            Assert.That(colliders.Length, Is.EqualTo(1), "only the root coarse hull collider exists (no overlapping colliders)");
            Assert.That(colliders[0], Is.InstanceOf<CapsuleCollider>());
            Assert.That(colliders[0].gameObject, Is.EqualTo(view.gameObject));

            // Animator check
            var animator = view.GetComponentInChildren<Animator>(true);
            Assert.That(animator, Is.Not.Null, "Animator attached to Dragon Turtle");
            Assert.That(animator.runtimeAnimatorController, Is.Not.Null);
            Assert.That(animator.HasState(0, Animator.StringToHash("Swim")), Is.True, "Swim state exists");
            Assert.That(animator.HasState(0, Animator.StringToHash("Attack")), Is.True, "Attack state exists");

            // Swim animation excursion + forward heading check
            var tailBone = FindDeep(view.transform, "Bone06");
            var headBone = FindDeep(view.transform, "Bone02");
            var jawBone = FindDeep(view.transform, "Bone22");
            var mouthTip = FindDeep(view.transform, "MouthTip");
            Assert.That(tailBone, Is.Not.Null, "tail bone Bone06 present");
            Assert.That(headBone, Is.Not.Null, "head bone Bone02 present");
            Assert.That(jawBone, Is.Not.Null, "jaw bone Bone22 present");
            Assert.That(mouthTip, Is.Not.Null, "MouthTip bone present");

            Vector3 tailStart = tailBone.position;
            Vector3 rootStart = view.transform.position;
            float maxTailExcursion = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                maxTailExcursion = Mathf.Max(maxTailExcursion, Vector3.Distance(tailBone.position, tailStart));
            }
            Assert.That(maxTailExcursion, Is.GreaterThan(0.01f),
                $"Dragon Turtle tail animates while swimming (excursion {maxTailExcursion:F3}m)");

            Vector3 vel = view.transform.position - rootStart; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "Dragon Turtle moves across the arena");
            Vector3 bodyAxis = headBone.position - tailBone.position; bodyAxis.y = 0f;
            Assert.That(Vector3.Dot(bodyAxis.normalized, vel.normalized), Is.GreaterThan(0.5f),
                "head leads swim velocity direction");

            SaveCamShot(
                view.transform.position + new Vector3(1.8f, 0.9f, -1.6f),
                view.transform.position + Vector3.up * 0.45f,
                "dragon_turtle_swim.png");

            // Park prey diagonally to the side so Dragon Turtle must turn, breathe fire,
            // open its jaw, and synchronize fire origin + direction with its mouth.
            var prey = bc.Sim.Entities.First(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy);
            prey.Speed = 0f;
            prey.Dmg = 0f;
            prey.Hp = prey.MaxHp;
            prey.X = entity.X + 120f;
            prey.Z = entity.Z - 40f;
            entity.Cd = 0f;
            float preyHp0 = prey.Hp;

            bool sawAttackState = false;
            bool sawFireJet = false;
            bool sawFireTail = false;
            bool sawFireGlow = false;
            float bestMouthFireDot = -1f;
            float minOriginOffset = float.MaxValue;
            Vector3 jawRestLocal = jawBone.localPosition;
            Quaternion jawRestRot = jawBone.localRotation;
            float maxJawRotDeg = 0f;
            bool renderedFireProof = false;

            for (int i = 0; i < 360; i++)
            {
                yield return null;
                bc.Sim.EnemyElixir = 0f;
                prey.Speed = 0f;
                prey.Dmg = 0f;
                if (prey.Hp > 0f)
                {
                    prey.X = entity.X + 120f;
                    prey.Z = entity.Z - 40f;
                }

                var st = animator.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == Animator.StringToHash("Attack"))
                    sawAttackState = true;
                maxJawRotDeg = Mathf.Max(maxJawRotDeg, Quaternion.Angle(jawRestRot, jawBone.localRotation));

                if (bc.Arena.ActiveFireBreathCount > 0 &&
                    bc.Arena.TryGetActiveFireBreathTransform(out var jetOrigin, out var jetFwd) &&
                    view.TryGetMouthWorld(out var mouthPos, out var mouthFwd))
                {
                    sawFireJet = true;
                    Vector3 jetXZ = new Vector3(jetFwd.x, 0f, jetFwd.z).normalized;
                    Vector3 mouthXZ = new Vector3(mouthFwd.x, 0f, mouthFwd.z).normalized;
                    float dot = Vector3.Dot(jetXZ, mouthXZ);
                    float dist = Vector3.Distance(jetOrigin, mouthPos);
                    bestMouthFireDot = Mathf.Max(bestMouthFireDot, dot);
                    minOriginOffset = Mathf.Min(minOriginOffset, dist);

                    if (!renderedFireProof && i > 4)
                    {
                        renderedFireProof = true;
                        Vector3 mid = Vector3.Lerp(mouthPos, ArenaView.ToUnity(prey.X, prey.Z), 0.45f);
                        Vector3 perp = Vector3.Cross(Vector3.up, mouthXZ).normalized;
                        SaveCamShot(mid + perp * 2.1f + Vector3.up * 1.15f - mouthXZ * 0.4f, mid + Vector3.up * 0.35f, "dragon_turtle_fire_attack.png");
                    }
                }
                if (bc.Arena.ActiveFireTailCount > 0) sawFireTail = true;
                if (bc.Arena.ActiveFireGlowCount > 0) sawFireGlow = true;

                if (sawAttackState && sawFireJet && sawFireTail && sawFireGlow && prey.Hp < preyHp0 && renderedFireProof)
                    break;
            }

            Assert.That(sawAttackState, Is.True, "Attack state plays when Dragon Turtle breathes fire");
            Assert.That(maxJawRotDeg, Is.GreaterThan(5f), $"Jaw rotates open during fire breath ({maxJawRotDeg:F1} deg)");
            Assert.That(sawFireJet, Is.True, "Mouth-anchored fire breath jet is active");
            Assert.That(sawFireGlow, Is.True, "Fire glow is active");
            Assert.That(sawFireTail, Is.True, "FireBreath projectile renders sculpted fire tail");
            Assert.That(bestMouthFireDot, Is.GreaterThan(0.92f),
                $"Fire direction is synchronized with mouth direction (dot={bestMouthFireDot:F3})");
            Assert.That(minOriginOffset, Is.LessThan(0.08f),
                $"Fire origin anchors cleanly to live MouthTip (offset={minOriginOffset:F3}m)");
            Assert.That(prey.Hp, Is.LessThan(preyHp0), "Fire breath damages the enemy target");

            bc.ExitToHub();
        }
    }
}
