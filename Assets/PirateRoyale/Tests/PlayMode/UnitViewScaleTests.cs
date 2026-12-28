using System.Collections;
using NUnit.Framework;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.UI;
using TMPro;
using UnityEngine.TestTools;
using PirateRoyale.Data;
using PirateRoyale.View;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Terrain = PirateRoyale.Data.Terrain;

namespace PirateRoyale.PlayTests
{
    /// <summary>Ship-visual-scale bookkeeping across Bind / pooled reuse:
    /// ships get ShipVisualScale folded into the captured base scale, troops
    /// don't, and re-binding must never compound the factor. (PlayMode
    /// because Bind destroys colliders, which EditMode tests flag.)</summary>
    public class UnitViewScaleTests
    {
        private static Entity King(Side side) => new Entity
        {
            Id = 1, CardId = "king_ship", Side = side, Role = UnitRole.King,
            TerrainType = Terrain.Water, IsShip = true,
            Hp = 100f, MaxHp = 100f, Z = side == Side.Player ? 420f : -420f,
        };

        private static Entity Troop() => new Entity
        {
            Id = 2, CardId = "dolphin_rider", Side = Side.Player, Role = UnitRole.Melee,
            TerrainType = Terrain.Water, IsShip = false, Hp = 100f, MaxHp = 100f, Z = 420f,
        };

        [Test] public void Bind_ShipScaledTroopNot_AndPooledReuseDoesNotCompound()
        {
            var go = new GameObject("ScaleTestView");
            var camGo = new GameObject("ScaleTestCam");
            try
            {
                var view = go.AddComponent<UnitView>();
                go.transform.localScale = Vector3.one * 2f; // raw prefab scale
                var cam = camGo.AddComponent<Camera>();
                camGo.transform.position = new Vector3(0f, 13f, -11.5f); // tilt pose
                camGo.transform.LookAt(Vector3.zero);

                // King (enemy side): raw x ShipVisualScale.
                var king = King(Side.Enemy);
                view.Bind(king, null, "king_ship");
                Assert.That(view.BaseScale.x,
                    Is.EqualTo(2f * UnitView.ShipVisualScale).Within(1e-5f),
                    "ship base scale includes the ship visual factor");
                Assert.That(go.transform.localScale.x,
                    Is.EqualTo(view.BaseScale.x).Within(1e-5f),
                    "root scale reset to base on bind (depth comp cleared)");

                // Sync from the tilt camera applies enemy depth comp
                // (smoothed, so loop until it converges).
                for (int i = 0; i < 300; i++) view.Sync(king, 0f, cam);
                Assert.That(go.transform.localScale.x,
                    Is.EqualTo(view.BaseScale.x * UnitView.DepthCompensation(
                        camGo.transform.position, new Vector3(0f, 0f, 4.2f))).Within(0.01f),
                    "sync scales root by base x depth compensation");

                // Pooled reuse for another ship: factor must not compound.
                view.Bind(King(Side.Enemy), null, "king_ship");
                Assert.That(view.BaseScale.x,
                    Is.EqualTo(2f * UnitView.ShipVisualScale).Within(1e-4f),
                    "rebinding a ship recovers the same base scale");

                // Reuse for a troop: no ship factor.
                view.Bind(Troop(), CardDatabase.Get("dolphin_rider"), "dolphin_rider");
                Assert.That(view.BaseScale.x, Is.EqualTo(2f).Within(1e-4f),
                    "troop base scale is the raw prefab scale");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(go);
            }
        }

        // UnityTest: label-less TMP defers glyph generation to the next
        // rendered frame, so yield before asserting generated glyphs.
        [UnityTest]
        public IEnumerator Bind_HpTextOnBar_BlackWhiteOutlineSameHeightAsBar()
        {
            var go = new GameObject("HpBarTestView");
            var camGo = new GameObject("HpBarTestCam");
            try
            {
                // Model renderer outside the bar group (bounds drive the anchor).
                var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                model.name = "Model";
                model.transform.SetParent(go.transform, false);

                var view = go.AddComponent<UnitView>();
                var cam = camGo.AddComponent<Camera>();
                camGo.transform.position = new Vector3(0f, 13f, -11.5f);
                camGo.transform.LookAt(Vector3.zero);

                var king = King(Side.Player);
                king.Hp = 100f; king.MaxHp = 100f;
                view.Bind(king, null, "king_ship");
                for (int i = 0; i < 5; i++) view.Sync(king, 0f, cam);
                yield return null; yield return null;

                var barGroup = go.transform.Find("BarGroup");
                Assert.That(barGroup, Is.Not.Null, "health bar group built");
                var hpGo = barGroup.Find("HpText");
                Assert.That(hpGo, Is.Not.Null, "HP text sits on the health bar");
                var tmp = hpGo.GetComponent<TextMeshPro>();
                Assert.That(tmp, Is.Not.Null);
                Assert.That(tmp.text, Is.EqualTo("100"), "shows current HP");
                Assert.That(tmp.color.r + tmp.color.g + tmp.color.b, Is.LessThan(0.1f),
                    "HP text fill is black");
                Assert.That(tmp.outlineWidth, Is.GreaterThan(0f), "HP text has an outline");
                Assert.That(tmp.outlineColor.r + tmp.outlineColor.g + tmp.outlineColor.b,
                    Is.GreaterThan(2.5f), "HP text outline is white");
                Assert.That(tmp.fontStyle & FontStyles.Bold, Is.Not.EqualTo(FontStyles.Normal),
                    "HP text is bold");

                // Actual glyph height (mesh bounds in world) matches the bar
                // (Bg cube) height — this is what was ~7% before the fix.
                float textWorldH = tmp.mesh.bounds.size.y * hpGo.lossyScale.y;
                var bg = barGroup.Find("Bg");
                Assert.That(bg, Is.Not.Null);
                float barWorldH = bg.lossyScale.y; // unit cube scaled to bar height
                Assert.That(textWorldH / barWorldH, Is.InRange(0.85f, 1.15f),
                    "HP glyph height equals health bar height");

                // HP text follows damage.
                king.Hp = 37f;
                view.Sync(king, 0f, cam);
                yield return null;
                Assert.That(tmp.text, Is.EqualTo("37"));

                // Front-facing: TMP glyphs face local -Z, so under the bar's
                // camera rotation -forward must point at the camera, +right
                // must point screen-right, and glyphs must be generated.
                var toCam = (camGo.transform.position - hpGo.position).normalized;
                Assert.That(Vector3.Dot(-hpGo.forward, toCam), Is.GreaterThan(0.9f),
                    "HP text glyphs face the camera");
                Assert.That(Vector3.Dot(hpGo.right, camGo.transform.right), Is.GreaterThan(0.9f),
                    "HP text reads left-to-right (not mirrored)");
                Assert.That(tmp.textInfo, Is.Not.Null);
                Assert.That(tmp.textInfo.characterCount, Is.GreaterThan(0),
                    "HP text generated glyphs (font resolved)");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>Manually selected island collision: a scene object assigned
        /// to ArenaView.islandCollideArea overrides the balance ellipse at
        /// match start (scale = diameter metres, position = centre).</summary>
        [UnityTest]
        public IEnumerator IslandCollideArea_SceneObjectOverridesBalance()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            Assert.That(gm, Is.Not.Null);
            var bc = gm.Controller;

            var areaGo = new GameObject("IslandCollideArea");
            areaGo.transform.position = new Vector3(1f, 0f, -0.5f);
            areaGo.transform.localScale = new Vector3(4f, 1f, 2f);
            bc.Arena.useIslandColliderSliders = false;
            bc.Arena.islandCollideArea = areaGo.transform;

            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;

            Assert.That(bc.Sim.Bal.IslandCollideRx, Is.EqualTo(200f).Within(0.01f), "scale.x 4m -> rx 200 html");
            Assert.That(bc.Sim.Bal.IslandCollideRz, Is.EqualTo(100f).Within(0.01f), "scale.z 2m -> rz 100 html");
            Assert.That(bc.Sim.Bal.IslandCollideCx, Is.EqualTo(100f).Within(0.01f), "centre x from position");
            Assert.That(bc.Sim.Bal.IslandCollideCz, Is.EqualTo(50f).Within(0.01f), "centre z from position (html flip)");

            bc.ExitToHub();
            Object.DestroyImmediate(areaGo);
        }

        /// <summary>The ArenaView island-collider sliders are the live
        /// adjustable bar: changing them in the editor (Play Mode) updates
        /// the running match's balance ellipse and the visible disc.</summary>
        [UnityTest]
        public IEnumerator IslandColliderSliders_LiveOverrideInPlay()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            Assert.That(gm, Is.Not.Null);
            var bc = gm.Controller;

            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;

            Assert.That(bc.Arena.useIslandColliderSliders, Is.True, "sliders enabled by default");
            Assert.That(bc.Sim.Bal.IslandCollideRx, Is.EqualTo(bc.Arena.islandColliderRadiusX * 100f).Within(0.01f),
                "match-start balance takes the slider radii");

            bc.Arena.islandColliderRadiusX = 3.0f;
            bc.Arena.islandColliderRadiusZ = 1.8f;
            bc.Arena.islandColliderCentre = new Vector2(0.5f, -0.25f);
            yield return null; yield return null; yield return null;

            Assert.That(bc.Sim.Bal.IslandCollideRx, Is.EqualTo(300f).Within(0.01f), "live slider rx applied without restart");
            Assert.That(bc.Sim.Bal.IslandCollideRz, Is.EqualTo(180f).Within(0.01f), "live slider rz applied");
            Assert.That(bc.Sim.Bal.IslandCollideCx, Is.EqualTo(50f).Within(0.01f), "live centre x applied");
            Assert.That(bc.Sim.Bal.IslandCollideCz, Is.EqualTo(25f).Within(0.01f), "centre z is world z flipped to html");

            var visual = bc.Arena.transform.Find("IslandCollideArea");
            Assert.That(visual, Is.Not.Null, "visible collider disc exists under Arena");
            Assert.That(visual.localScale.x, Is.EqualTo(6f).Within(0.01f), "disc diameter follows slider rx");

            bc.ExitToHub();
        }

        /// <summary>Island troops stand ON the island mesh surface instead
        /// of being buried in it (mesh rises ~0.6 m at the centre; the old
        /// view placed island units at y=0, inside the mesh).</summary>
        [UnityTest]
        public IEnumerator IslandTroop_StandsOnIslandMeshSurface()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            Assert.That(gm, Is.Not.Null);
            var bc = gm.Controller;
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;

            Assert.That(bc.Arena.TryGetIslandHeight(0.15f, 0f, out var surfaceY), Is.True,
                "island mesh raycast hits at the island centre");
            Assert.That(surfaceY, Is.GreaterThan(0.35f), "island surface is well above the water plane");

            // No island-terrain cards remain in the roster; inject a manual
            // island-terrain entity (sea_mines prefab key) to exercise the
            // UnitView island-surface sampling path.
            var entity = new Entity
            {
                Id = 91001, CardId = "sea_mines", Side = Side.Player, Role = UnitRole.Building,
                TerrainType = Terrain.Island, X = 15f, Z = 0f,
                Hp = 100f, MaxHp = 100f, Dmg = 0f, Range = 0f, Speed = 0f, AtkCd = 1f, LifeT = 9999f
            };
            bc.Sim.Entities.Add(entity);
            for (int i = 0; i < 30; i++) yield return null;

            UnitView view = null;
            foreach (var v in Object.FindObjectsOfType<UnitView>())
            {
                if (v.EntityId == entity.Id) { view = v; break; }
            }
            Assert.That(view, Is.Not.Null, "island fixture view spawned");
            Assert.That(view.transform.position.y, Is.GreaterThan(0.3f),
                "island troop root sits on the mesh surface, not buried at y=0");
            Assert.That(view.transform.position.y, Is.EqualTo(surfaceY).Within(0.2f),
                "troop height matches the raycast island surface");

            bc.ExitToHub();
        }

        /// <summary>Invalid (locked pocket) deploy shows the "Deploy on
        /// valid zone!" toast and blinks the non-accessible area red ~2s.</summary>
        [UnityTest]
        public IEnumerator InvalidDeploy_BlinksLockedAreaFor2Sec()
        {
            yield return SceneManager.LoadSceneAsync("Main");
            yield return null; yield return null;

            var gm = Object.FindObjectOfType<GameManager>();
            Assert.That(gm, Is.Not.Null);
            gm.StartBattle(MatchMode.Standard);
            yield return null; yield return null;
            var bc = gm.Controller;
            Assert.That(bc.InBattle, Is.True);
            Assert.That(bc.Arena.LockedAreaBlinking, Is.False, "no blink before any invalid attempt");

            bc.Sim.PlayerElixir = 10f;
            bc.SelectSlot(0);
            Assert.That(bc.SelectedSlot, Is.EqualTo(0));

            // Beyond the middle line with both enemy gunboats alive: rejected,
            // with a "valid zone" toast AND the locked pockets blinking.
            string toast = null;
            bc.OnToast = s => toast = s;
            Assert.That(bc.TryDeploySelected(0f, -300f), Is.False);
            Assert.That(toast, Is.EqualTo("Deploy on valid zone!"));
            Assert.That(bc.Arena.LockedAreaBlinking, Is.True, "locked area starts blinking");
            Assert.That(bc.Arena.ActiveLockedBlinkCount, Is.EqualTo(2),
                "both locked lanes marked while both gunboats live");
            var blinkBox = bc.Arena.transform.Find("LockedAreaBlink");
            Assert.That(blinkBox, Is.Not.Null);
            Assert.That(blinkBox.position.y, Is.GreaterThan(0.1f),
                "overlay raised above the wave swell");
            Assert.That(blinkBox.lossyScale.y, Is.GreaterThan(0.1f),
                "overlay thick enough to read at tilt angle");

            float deadline = Time.realtimeSinceStartup + 2.5f;
            bool sawBlinkOffPhase = false;
            while (bc.Arena.LockedAreaBlinking && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                // During the 2s window the overlay must blink off sometimes:
                // pool objects deactivate while LockedAreaBlinking stays true.
                if (!bc.Arena.transform.Find("LockedAreaBlink").gameObject.activeSelf)
                    sawBlinkOffPhase = true;
            }
            Assert.That(bc.Arena.LockedAreaBlinking, Is.False, "blink stops after ~2s");
            Assert.That(sawBlinkOffPhase, Is.True, "overlay actually blinks off during the window");
            bc.ExitToHub();
        }

        /// <summary>Regression: unit prefabs carry a baked BarGroup+Label.
        /// Bind must rebuild THAT group (not create a second one), otherwise
        /// Sync drives the baked group while HpText sits orphaned and
        /// back-facing in the duplicate — invisible in the real game.</summary>
        [Test] public void Bind_WithPrefabBakedBarGroup_HpTextOnActiveBarAndFacingCamera()
        {
            var go = new GameObject("BakedBarView");
            var camGo = new GameObject("BakedBarCam");
            try
            {
                // Simulate a built unit prefab: direct BarGroup with Bg/Fg + a Label.
                var baked = new GameObject("BarGroup");
                baked.transform.SetParent(go.transform, false);
                foreach (var n in new[] { "Bg", "Fg" })
                {
                    var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    box.name = n;
                    box.transform.SetParent(baked.transform, false);
                }
                var labelGo = new GameObject("Label");
                labelGo.transform.SetParent(go.transform, false);
                labelGo.AddComponent<TextMeshPro>();

                var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                model.name = "Model";
                model.transform.SetParent(go.transform, false);

                var view = go.AddComponent<UnitView>();
                var cam = camGo.AddComponent<Camera>();
                camGo.transform.position = new Vector3(0f, 13f, -11.5f);
                camGo.transform.LookAt(Vector3.zero);

                var king = King(Side.Enemy);
                view.Bind(king, null, "king_ship");
                for (int i = 0; i < 5; i++) view.Sync(king, 0f, cam);

                int barGroups = 0;
                Transform activeBar = null, hpGo = null;
                for (int i = 0; i < go.transform.childCount; i++)
                {
                    var child = go.transform.GetChild(i);
                    if (child.name != "BarGroup") continue;
                    barGroups++;
                    var hp = child.Find("HpText");
                    if (hp != null) { activeBar = child; hpGo = hp; }
                }
                Assert.That(barGroups, Is.EqualTo(1),
                    "no duplicate BarGroup created alongside the baked one");
                Assert.That(hpGo, Is.Not.Null, "HpText lives under the (single) bar group");
                Assert.That(Quaternion.Angle(activeBar.rotation, camGo.transform.rotation),
                    Is.LessThan(0.5f), "Sync billboards the bar group containing HpText");

                var tmp = hpGo.GetComponent<TextMeshPro>();
                Assert.That(tmp.text, Is.EqualTo("100"));
                var toCam = (camGo.transform.position - hpGo.position).normalized;
                Assert.That(Vector3.Dot(-hpGo.forward, toCam), Is.GreaterThan(0.9f),
                    "HP text glyphs front-face the camera");
                Assert.That(Vector3.Dot(hpGo.right, camGo.transform.right), Is.GreaterThan(0.9f),
                    "HP text reads left-to-right (not mirrored)");
                // In front of the fill from the viewer's side: closer to the
                // camera than the Fg box centre.
                var fg = activeBar.Find("Fg");
                Assert.That(fg, Is.Not.Null);
                Assert.That(
                    Vector3.Distance(camGo.transform.position, hpGo.position),
                    Is.LessThan(Vector3.Distance(camGo.transform.position, fg.position)),
                    "HP text sits on the camera side of the fill");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(go);
            }
        }
    }
}
