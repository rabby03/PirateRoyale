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
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "dolphin_rider", 300f, -350f, -1, out _), Is.True);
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
            float tStart = bc.Sim.Elapsed;
            for (int i = 0; i < 600 && (bc.Sim.Elapsed - tStart) < 1.5f; i++)
            {
                yield return null;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == idleHash) sawIdle = true;
                if (Vector3.Distance(view.transform.position, rootA) > 0.25f && sawIdle) break;
            }
            Assert.That(sawIdle, Is.True, "Idle plays while gliding");
            // Re-capture the muzzle now (it has moved with the duck).
            Assert.That(view.TryGetMuzzleWorld(out muzzlePos), Is.True, "muzzle still resolved after gliding");
            float restMuzzleY = muzzlePos.y;
            var vel = view.transform.position - rootA; vel.y = 0f;
            Assert.That(vel.magnitude, Is.GreaterThan(0.1f), "duck actually advances");
            Vector3 mzAxis = muzzlePos - view.transform.position; mzAxis.y = 0f;
            Debug.Log($"[DuckMusketeerTests] heading vel={vel.normalized} muzzleAxis={mzAxis.normalized} muzzle={muzzlePos}");
            Assert.That(Vector3.Dot(mzAxis.normalized, vel.normalized), Is.GreaterThan(0.2f),
                "musket muzzle leads the travel direction (model faces travel direction)");
            Debug.Log($"[DuckMusketeerTests] muzzle offset from root = {mzAxis.magnitude:F3} m");
            Assert.That(mzAxis.magnitude, Is.InRange(0.25f, 0.75f),
                $"muzzle sits a gun-length ahead of the body centre ({mzAxis.magnitude:F2} m)");

            RenderProof(view);

            // Shoot: park the enemy shark inside musket range; Attack state
            // must play, the head must recoil, and the prey must take damage.
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "dolphin_rider" && e.Side == Side.Enemy);
            Assert.That(prey != null, Is.True);
            // Diag front-side park: the duck must ROTATE from its travel
            // heading to aim at the prey (face/gun/bullet sync during shot).
            prey.X = entity.X + 150f;
            prey.Z = entity.Z - 100f;
            prey.Hp = prey.MaxHp;
            prey.Dmg = 0f;
            prey.Speed = 0f;
            float preyHp = prey.Hp;
            bool sawAttack = false;
            bool renderedAttack = false;
            float maxHeadShift = 0f;
            float bestAimDot = -1f;
            float bestSpawnGap = float.MaxValue;
            float minAttackMuzzleY = float.MaxValue;
            float bestBulletHeightGap = float.MaxValue;
            bool sawBulletAtGunHeight = false;
            for (int i = 0; i < 6000; i++)
            {
                yield return null;
                prey.X = entity.X + 150f;
                prey.Z = entity.Z - 100f;
                prey.Speed = 0f;
                if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == atkHash)
                {
                    sawAttack = true;
                    maxHeadShift = Mathf.Max(maxHeadShift, Vector3.Distance(
                        view.transform.InverseTransformPoint(head.position), headLocalA));
                }
                if (bc.Sim.Projectiles.Count > 0)
                {
                    foreach (var p in bc.Sim.Projectiles)
                    {
                        if (p.Kind == ProjKind.Bullet && p.Side == Side.Player && p.Y > 30f)
                        {
                            sawBulletAtGunHeight = true;
                            bestBulletHeightGap = Mathf.Min(bestBulletHeightGap, Mathf.Abs(p.Y * 0.01f - restMuzzleY));
                        }
                    }
                }
                // Gun direction (root -> muzzle node) vs bullet direction
                // (root -> prey): must converge while firing.
                if (view.TryGetMuzzleWorld(out var mzNow))
                {
                    if (sawAttack) minAttackMuzzleY = Mathf.Min(minAttackMuzzleY, mzNow.y);
                    Vector3 gunAxis = mzNow - view.transform.position; gunAxis.y = 0f;
                    Vector3 toPrey = ArenaView.ToUnity(prey.X, prey.Z) - view.transform.position; toPrey.y = 0f;
                    if (gunAxis.sqrMagnitude > 0.0001f && toPrey.sqrMagnitude > 0.0001f && sawAttack)
                    {
                        float dot = Vector3.Dot(gunAxis.normalized, toPrey.normalized);
                        bestAimDot = Mathf.Max(bestAimDot, dot);
                        if (dot > 0.85f && !renderedAttack)
                        {
                            RenderProof(view, "_attack");
                            renderedAttack = true;
                        }
                        // Bullet spawn sync (deterministic): while aligned,
                        // the visual muzzle's forward/lateral offset from
                        // the root must match the sim muzzle offset the
                        // bullet spawns at (same axis, same distance) - so
                        // bullets leave from the gun mouth along the gun.
                        if (dot > 0.85f)
                        {
                            Vector3 off = mzNow - view.transform.position;
                            float fwdComp = Vector3.Dot(off, toPrey.normalized);
                            Vector3 rightDir = new Vector3(toPrey.normalized.z, 0f, -toPrey.normalized.x);
                            float latComp = Mathf.Abs(Vector3.Dot(off, rightDir));
                            float simOff = CardDatabase.Get("duck_musketeer").MuzzleOffset / 100f;
                            bestSpawnGap = Mathf.Min(bestSpawnGap,
                                Mathf.Abs(fwdComp - simOff) + latComp);
                        }
                    }
                }
                if (sawAttack && prey.Hp < preyHp && maxHeadShift > 0.015f && bestAimDot > 0.8f && sawBulletAtGunHeight) break;
            }
            Assert.That(sawAttack, Is.True, "Attack (recoil) state plays when the duck fires");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "musket fire damages the prey");
            Assert.That(maxHeadShift, Is.GreaterThan(0.015f),
                $"head recoils during the shot (local shift {maxHeadShift:F3} m)");
            Assert.That(bestAimDot, Is.GreaterThan(0.8f),
                $"duck rotates to face the prey while firing - gun direction synced with bullet direction (best dot {bestAimDot:F2})");
            Assert.That(bestSpawnGap, Is.LessThan(0.2f),
                $"visual muzzle offset matches sim bullet spawn (best fwd/lat error {bestSpawnGap:F2} m)");
            Assert.That(minAttackMuzzleY, Is.GreaterThanOrEqualTo(restMuzzleY - 0.025f),
                $"attack animation does not dip barrel into body (minY={minAttackMuzzleY:F3} vs rest={restMuzzleY:F3})");
            Assert.That(sawBulletAtGunHeight, Is.True, "bullet spawns at gun barrel height (not belly height 0.24/0.28)");
            Assert.That(bestBulletHeightGap, Is.LessThan(0.05f),
                $"bullet Y matches gun muzzle Y (gap={bestBulletHeightGap:F3}m)");
            Assert.That(renderedAttack, Is.True, "attack proof rendered");
        }

        private static void RenderProof(UnitView view, string suffix = "")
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
            // Camera relative to the duck's current facing: side profile
            // showing the grip whether gliding or aimed at a side target.
            cam.transform.position = target + view.transform.forward * 1.8f +
                                     view.transform.right * 1.25f + Vector3.up * 0.55f;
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
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "duck_musketeer_proof" + suffix + ".png"));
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
