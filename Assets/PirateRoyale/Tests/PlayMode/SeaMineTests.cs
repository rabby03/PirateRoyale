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
    public class SeaMineTests
    {
        [UnityTest]
        public IEnumerator SeaMines_DeployAsGroupAndDetonateWithFx()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;

            bc.Sim.PlayerElixir = 10f;
            bc.Sim.EnemyElixir = 10f;
            Assert.That(bc.Sim.TryDeploy(Side.Player, "sea_mines", -100f, 180f, -1, out _), Is.True);
            Assert.That(bc.Sim.TryDeploy(Side.Enemy, "pirate_archer", 200f, -250f, -1, out _), Is.True);
            for (int i = 0; i < 30; i++) yield return null;

            var mineEntities = bc.Sim.Entities.Where(e => e.CardId == "sea_mines").ToList();
            Assert.That(mineEntities.Count, Is.EqualTo(3), "group of 3 mines deployed");

            UnitView mineView = null;
            int mineViews = 0;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (!v.gameObject.activeInHierarchy || v.PrefabKey == null) continue;
                if (!v.PrefabKey.StartsWith("sea_mines")) continue;
                mineViews++;
                if (mineView == null) mineView = v;
            }
            Assert.That(mineViews, Is.EqualTo(3), "3 mine views spawned");
            Assert.That(mineView, Is.Not.Null, "mine view found");

            RenderProof(mineView);

            // Park the enemy archer on the centre mine: fuse -> blast (+chain).
            var prey = bc.Sim.Entities.FirstOrDefault(e => e.CardId == "pirate_archer" && e.Side == Side.Enemy);
            Assert.That(prey, Is.Not.Null);
            var centre = mineEntities[1];
            prey.X = centre.X; prey.Z = centre.Z - 40f;
            prey.Dmg = 0f; prey.Speed = 0f;
            float preyHp = prey.Hp;

            bool sawFx = false;
            for (int i = 0; i < 6000; i++)
            {
                yield return null;
                if (bc.Arena.ActiveEffectsCount > 0) sawFx = true;
                if (sawFx && prey.Hp < preyHp) break;
            }
            Assert.That(sawFx, Is.True, "detonation produces visible flash/spark/smoke FX");
            Assert.That(prey.Hp, Is.LessThan(preyHp), "blast damages the enemy");

            // Chain reaction consumes the remaining mines shortly after.
            bool allGone = false;
            for (int i = 0; i < 6000 && !allGone; i++)
            {
                yield return null;
                allGone = !bc.Sim.Entities.Any(e => e.CardId == "sea_mines" && e.Alive);
            }
            Assert.That(allGone, Is.True, "neighbouring mines chain-detonate");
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

            var camGo = new GameObject("MineProofCam");
            var cam = camGo.AddComponent<Camera>();
            cam.backgroundColor = new Color(0.35f, 0.55f, 0.65f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 35f;
            cam.transform.position = target + new Vector3(1.1f, 0.75f, 1.3f);
            cam.transform.LookAt(target + Vector3.up * 0.1f);
            var rt = new RenderTexture(640, 480, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(640, 480, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 640, 480), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "sea_mine_proof.png"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
            Debug.Log($"[SeaMineTests] proof render -> {path}");
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            foreach (var r in hidden) if (r != null) r.enabled = true;
            if (bar != null) bar.gameObject.SetActive(barWas);
        }
    }
}
