using System.Collections.Generic;
using System.IO;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.View;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Terrain = PirateRoyale.Data.Terrain;

namespace PirateRoyale.EditorTools
{
    /// <summary>Creates materials, ring mesh and one prefab per unit (primitives only).</summary>
    public static class PrefabFactory
    {
        public const string MatDir = "Assets/PirateRoyale/Materials";
        public const string PrefabDir = "Assets/PirateRoyale/Prefabs";
        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        public static Material Mat(string name)
        {
            if (Mats.TryGetValue(name, out var m) && m != null) return m;
            m = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");
            Mats[name] = m;
            return m;
        }

        private static Material GetOrCreateMat(string name, Color color, bool transparent = false, bool unlit = false)
{
            string path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var wantedShader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(wantedShader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (wantedShader != null && mat.shader != wantedShader) mat.shader = wantedShader;
            // URP Lit/Unlit use _BaseColor (not _Color) — set both so colors actually land.
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (!transparent && color.a >= 1f)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                mat.renderQueue = -1;
                if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 1);
            }
            if (color.a < 1f || transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
                mat.SetInt("_ZWrite", 0);
                if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }
            EditorUtility.SetDirty(mat);
            Mats[name] = mat;
            return mat;
        }

        /// <summary>The ocean material MUST use the PirateRoyale/Water shader:
        /// WaterSurfaceController pushes wave/wake uniforms via property block
        /// and the shader displaces vertices. Binding it to plain URP Lit (the
        /// old naive water) made the surface flat while hulls bobbed on
        /// invisible CPU waves. Rebinds water.mat to the water shader.</summary>
        private static void FixWaterMaterial()
        {
            string path = $"{MatDir}/water.mat";
            var shader = Shader.Find("PirateRoyale/Water");
            if (shader == null)
            {
                Debug.LogError("[PirateRoyale] PirateRoyale/Water shader not found; water material left unchanged.");
                return;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = "water" };
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.shader != shader) mat.shader = shader;
            var deep = new Color(0.03f, 0.30f, 0.42f, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", deep);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", deep);
            if (mat.HasProperty("_Opacity")) mat.SetFloat("_Opacity", 0.64f);
            EditorUtility.SetDirty(mat);
            Mats["water"] = mat;
        }

        public static void BuildMaterials()
        {
            Mats.Clear();
            FixWaterMaterial();
            GetOrCreateMat("sand", new Color(0.93f, 0.8f, 0.52f), false, true);
            GetOrCreateMat("wood", new Color(0.52f, 0.34f, 0.17f));
            GetOrCreateMat("iron", new Color(0.22f, 0.23f, 0.26f));
            GetOrCreateMat("rock", new Color(0.47f, 0.5f, 0.55f));
            GetOrCreateMat("rock_dark", new Color(0.36f, 0.38f, 0.42f));
            GetOrCreateMat("foam", new Color(0.95f, 0.99f, 1f, 0.5f), true, true);
            GetOrCreateMat("trunk", new Color(0.42f, 0.28f, 0.16f));
            GetOrCreateMat("leaf", new Color(0.16f, 0.55f, 0.28f));
            GetOrCreateMat("gold", new Color(0.98f, 0.8f, 0.08f));
            GetOrCreateMat("sail", new Color(0.97f, 0.98f, 0.99f));
            GetOrCreateMat("unit_tint", Color.white);
            GetOrCreateMat("team_player", new Color(0.22f, 0.74f, 0.97f));
            GetOrCreateMat("team_enemy", new Color(0.97f, 0.44f, 0.44f));
            GetOrCreateMat("ring_player", new Color(0.22f, 0.74f, 0.97f, 0.9f), true, true);
            GetOrCreateMat("ring_enemy", new Color(0.97f, 0.44f, 0.44f, 0.9f), true, true);
            GetOrCreateMat("placement_ok", new Color(0.29f, 0.87f, 0.5f, 0.35f), true, true);
            GetOrCreateMat("placement_bad", new Color(0.97f, 0.44f, 0.44f, 0.35f), true, true);
            GetOrCreateMat("shadow", new Color(0, 0, 0, 0.22f), true, true);
            GetOrCreateMat("bar_bg", new Color(0.42f, 0.44f, 0.47f, 1f), false, true);
            GetOrCreateMat("bar_border", new Color(0.04f, 0.04f, 0.05f, 1f), false, true);
            GetOrCreateMat("bar_fg", new Color(0.2f, 0.85f, 0.32f), false, true);
            GetOrCreateMat("fx_white", new Color(1f, 1f, 1f, 0.85f), true, true);
            GetOrCreateMat("wave", new Color(0.22f, 0.74f, 0.97f, 0.45f), true, true);
            GetOrCreateMat("wave_foam", new Color(0.88f, 0.95f, 1f, 0.7f), true, true);
            GetOrCreateMat("beacon_gold", new Color(0.98f, 0.8f, 0.08f));
            GetOrCreateMat("deploy_line", new Color(0.55f, 0.78f, 0.88f, 0.18f), true, true);
            foreach (var bn in new[] { "bar_bg", "bar_fg", "bar_border" })
            {
                var bm = Mat(bn);
                if (bm != null && bm.HasProperty("_Cull")) bm.SetInt("_Cull", 0);
            }
            AssetDatabase.SaveAssets();
        }

        public static Mesh BuildRingMesh()
        {
            string path = $"{PrefabDir}/Fx/RingMesh.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);
            const int seg = 48;
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>(); var uvs = new List<Vector2>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts.Add(new Vector3(c * 0.82f, 0f, s * 0.82f)); norms.Add(Vector3.up); uvs.Add(new Vector2(c, s));
                verts.Add(new Vector3(c, 0f, s)); norms.Add(Vector3.up); uvs.Add(new Vector2(c, s));
            }
            for (int i = 0; i < seg; i++)
            {
                int b = i * 2;
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
            }
            var mesh = new Mesh { name = "RingMesh", vertices = verts.ToArray(), normals = norms.ToArray(), triangles = tris.ToArray(), uv = uvs.ToArray() };
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 rot = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(rot);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            return go;
        }

        private static Mesh GetConeMesh()
        {
            string path = $"{PrefabDir}/Fx/ConeMesh.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            const int seg = 20;
            var verts = new List<Vector3>(); var tris = new List<int>();
            verts.Add(new Vector3(0, 0.5f, 0));
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, -0.5f, Mathf.Sin(a) * 0.5f));
            }
            int baseCenter = verts.Count; verts.Add(new Vector3(0, -0.5f, 0));
            for (int i = 0; i < seg; i++)
            {
                tris.Add(0); tris.Add(1 + i + 1); tris.Add(1 + i);
                tris.Add(baseCenter); tris.Add(baseCenter + 0); tris.Add(1 + i); // replaced below
            }
            // rebuild base fan correctly (first cap triangles overwritten)
            tris = new List<int>();
            for (int i = 0; i < seg; i++)
            {
                tris.Add(0); tris.Add(1 + i + 1); tris.Add(1 + i);
                tris.Add(baseCenter); tris.Add(1 + i); tris.Add(1 + i + 1);
            }
            var mesh = new Mesh { name = "ConeMesh", vertices = verts.ToArray(), triangles = tris.ToArray() };
            mesh.RecalculateNormals();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static GameObject ConePart(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Vector3 rot = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(rot);
            go.transform.localScale = scale;
            var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = GetConeMesh();
            var mr = go.AddComponent<MeshRenderer>(); if (mat != null) mr.sharedMaterial = mat;
            return go;
        }

        /// <summary>White skull emblem (head + jaw + dark eyes) on the front (+Z) of a sail, like the reference ships.</summary>
        private static void AddSkullEmblem(Transform parent, float x, float y, float z, float s)
        {
            Part(parent, "FixedPart_SkullHead", PrimitiveType.Sphere, new Vector3(x, y + 0.04f * s, z), new Vector3(0.2f * s, 0.18f * s, 0.05f * s), Mat("sail"));
            Part(parent, "FixedPart_SkullJaw", PrimitiveType.Cube, new Vector3(x, y - 0.09f * s, z), new Vector3(0.13f * s, 0.09f * s, 0.05f * s), Mat("sail"));
            Part(parent, "FixedPart_SkullEyeL", PrimitiveType.Sphere, new Vector3(x - 0.05f * s, y + 0.05f * s, z + 0.02f * s), Vector3.one * 0.045f * s, Mat("iron"));
            Part(parent, "FixedPart_SkullEyeR", PrimitiveType.Sphere, new Vector3(x + 0.05f * s, y + 0.05f * s, z + 0.02f * s), Vector3.one * 0.045f * s, Mat("iron"));
        }

        private static void AddBarAndLabel(GameObject root, float barY, TMP_FontAsset font, float barW = 0.58f)
        {
            var bar = new GameObject("BarGroup");
            bar.transform.SetParent(root.transform, false);
            bar.transform.localPosition = new Vector3(0f, barY, 0f);
            // no border: gray track + coloured fill — thin boxes (visible from any angle), sized for battle distance
            Part(bar.transform, "Bg", PrimitiveType.Cube, new Vector3(0f, 0f, 0.002f), new Vector3(barW, 0.13f, 0.045f), Mat("bar_bg"));
            Part(bar.transform, "Fg", PrimitiveType.Cube, new Vector3(0f, 0f, 0.004f), new Vector3(barW - 0.05f, 0.085f, 0.05f), Mat("bar_fg"));

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, barY + 0.3f, 0f);
            labelGo.transform.localScale = Vector3.one * 0.005f;
            var tmp = labelGo.AddComponent<TextMeshPro>();
            if (font != null) tmp.font = font;
            tmp.text = "??";
            tmp.fontSize = 48f;
            tmp.enableAutoSizing = true; tmp.fontSizeMax = 64f; tmp.fontSizeMin = 12f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.rectTransform.sizeDelta = new Vector2(180f, 50f);
            tmp.color = Color.white;
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = new Color(0, 0, 0, 0.9f);
        }

        private static GameObject NewUnitRoot(string id, float shadowW, float shadowL, float ringR, Mesh ringMesh)
        {
            var root = new GameObject(id);
            root.AddComponent<UnitView>();
            var shadow = Part(root.transform, "Shadow", PrimitiveType.Quad, new Vector3(0f, 0.02f, 0f), new Vector3(shadowW * 0.8f, shadowL * 0.8f, 1f), Mat("shadow"), new Vector3(90f, 0f, 0f));
            shadow.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var ringGo = new GameObject("Ring");
            ringGo.transform.SetParent(root.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            ringGo.transform.localScale = new Vector3(ringR, 1f, ringR);
            var mf = ringGo.AddComponent<MeshFilter>(); mf.sharedMesh = ringMesh;
            var mr = ringGo.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat("fx_white");
            return root;
        }

        private static void SavePrefab(GameObject root, string key)
        {
            string path = $"{PrefabDir}/Units/{key}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) AssetDatabase.DeleteAsset(path);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        public static string BuildUnitPrefab(CardData def, Mesh ringMesh, TMP_FontAsset font)
        {
            bool isShipCard = def.Role == UnitRole.Ship;
            float ringR = isShipCard ? 0.58f : def.Role == UnitRole.Tank ? 0.42f : 0.34f;
            var root = NewUnitRoot(def.Id, isShipCard ? 0.9f : 0.5f, isShipCard ? 1.4f : 0.5f, ringR, ringMesh);
            var tint = Mat("unit_tint");
            var t = root.transform;

            if (isShipCard)
            {
                Part(t, "FixedPart_Hull", PrimitiveType.Cube, new Vector3(0, 0.18f, 0), new Vector3(0.46f, 0.24f, 1.0f), Mat("wood"));
                ConePart(t, "FixedPart_Bow", new Vector3(0, 0.2f, 0.62f), new Vector3(0.34f, 0.3f, 0.34f), Mat("wood"), new Vector3(90f, 0, 0));
                Part(t, "FixedPart_Trim", PrimitiveType.Cube, new Vector3(0, 0.32f, 0.1f), new Vector3(0.5f, 0.05f, 0.9f), Mat("gold"));
                Part(t, "FixedPart_Mast", PrimitiveType.Cylinder, new Vector3(0, 0.65f, -0.05f), new Vector3(0.05f, 0.7f, 0.05f), Mat("trunk"));
                Part(t, "BodyPart_Sail", PrimitiveType.Cube, new Vector3(0, 0.72f, -0.02f), new Vector3(0.44f, 0.52f, 0.02f), tint);
                AddSkullEmblem(t, 0f, 0.72f, 0.005f, 1f);
                Part(t, "FixedPart_CannonL", PrimitiveType.Sphere, new Vector3(-0.28f, 0.22f, 0.1f), Vector3.one * 0.11f, Mat("iron"));
                Part(t, "FixedPart_CannonR", PrimitiveType.Sphere, new Vector3(0.28f, 0.22f, 0.1f), Vector3.one * 0.11f, Mat("iron"));
            }
            else if (def.Role == UnitRole.Building)
            {
                Part(t, "BodyPart_Base", PrimitiveType.Cylinder, new Vector3(0, 0.22f, 0), new Vector3(0.55f, 0.45f, 0.55f), tint);
                Part(t, "BodyPart_Top", PrimitiveType.Cylinder, new Vector3(0, 0.55f, 0), new Vector3(0.4f, 0.25f, 0.4f), tint);
                Part(t, "BodyPart_Barrel", PrimitiveType.Cylinder, new Vector3(0, 0.62f, 0.3f), new Vector3(0.09f, 0.45f, 0.09f), tint, new Vector3(90f, 0, 0));
                Part(t, "BodyPart_Ammo", PrimitiveType.Sphere, new Vector3(0.22f, 0.5f, -0.15f), Vector3.one * 0.14f, tint);
            }
            else if (def.Id == "bomber_parrots" && TryAddBomberParrotModel(root))
            {
                // Optimized skeletal parrot FBX (Assets/Models/BomberParrot.fbx):
                // decimated meshes, merged hat/eyepatch, in-place Fly/Attack clips.
                // Animator is driven by UnitView (Fly loop, Attack on fire).
            }
            else if (def.Id == "shark_dragon" && TryAddSharkDragonModel(root))
            {
                // Skeletal shark-dragon FBX (Assets/Models/SharkDragon.fbx, from
                // shark_dragon_rigged.blend): FK rig, decimated body/teeth/eyes,
                // authored Swim loop + Attack bite clips. Animator is driven by
                // UnitView (Swim loop, Attack on fire edge); buoyancy owns Y.
            }
            else if (def.Id == "megalodon" && TryAddMegalodonModel(root))
            {
                // Megalodon Blender source: imported armature with Swim and
                // Attack clips. The root capsule is the coarse Unity physics
                // hull; MatchSim supplies deterministic HTML-space separation.
            }
            else if (def.Id == "dragon_turtle" && TryAddDragonTurtleModel(root))
            {
                // Skeletal Dragon Turtle FBX (Assets/Models/DragonTurtle.fbx):
                // normalized rig with MouthTip bone, Swim loop + fire-breath
                // Attack clips, coarse root CapsuleCollider (no child overlap).
            }
            else if (def.Id == "giant_turtle" && TryAddGiantTurtleModel(root))
            {
                // Skeletal Giant Turtle FBX (Assets/Models/GiantTurtle.fbx):
                // Idle/Walk/Attack clips; TargetsKingGunboats in sim, so it
                // walks straight past intermediary troops to the gunboats/King.
            }
            else if (def.Id == "dolphin_rider" && TryAddDolphinRiderModel(root))
            {
                // Skeletal dolphin-rider FBX (Assets/Models/DolphinRider.fbx,
                // from dolphin_rider_rigged.blend): merged 28-bone rig, authored
                // dolphin vertical-fluke Swim loop + face-ram Attack lunge.
                // Animator driven by UnitView (Swim loop, Attack on fire edge).
            }
            else if (def.Id == "pirate_archer" && TryAddPirateArcherModel(root))
            {
                // Skeletal pirate-archer FBX (Assets/Models/PirateArcher.fbx):
                // authored Idle/Attack clips (no walk cycle — she idles on
                // the raft and turns to face her target), crossbow + raft
                // ride along. Animator driven by UnitView (Attack on fire
                // edge); buoyancy owns Y.
            }
            else if (def.Id == "duck_musketeer" && TryAddDuckMusketeerModel(root))
            {
                // Skeletal duck FBX (Assets/Models/DuckMusketeer.fbx): rig
                // reconstructed from vertex weights, original Idle clip +
                // authored Attack recoil; musket/muzzle skinned to Arm.R.
                // Animator driven by UnitView (Idle loop, Attack on fire).
            }
            else if (def.Id == "sea_mines" && TryAddSeaMineModel(root))
            {
                // Static spiky naval-mine FBX (Assets/Models/SeaMine.fbx).
                // No animator: the sim owns fuse/blast; buoyancy bob comes
                // from UnitView's water float body.
            }
            else if (def.Terrain == Terrain.Air)
            {
                Part(t, "BodyPart_Body", PrimitiveType.Sphere, Vector3.zero + new Vector3(0, 0.1f, 0), new Vector3(0.34f, 0.26f, 0.55f), tint);
                Part(t, "BodyPart_WingL", PrimitiveType.Cube, new Vector3(-0.38f, 0.16f, -0.05f), new Vector3(0.55f, 0.04f, 0.22f), tint, new Vector3(0, 0, 18f));
                Part(t, "BodyPart_WingR", PrimitiveType.Cube, new Vector3(0.38f, 0.16f, -0.05f), new Vector3(0.55f, 0.04f, 0.22f), tint, new Vector3(0, 0, -18f));
                ConePart(t, "BodyPart_Beak", new Vector3(0, 0.12f, 0.34f), new Vector3(0.12f, 0.2f, 0.12f), Mat("gold"), new Vector3(90f, 0, 0));
            }
            else if (def.Role == UnitRole.Tank)
            {
                Part(t, "BodyPart_Body", PrimitiveType.Capsule, new Vector3(0, 0.32f, 0), new Vector3(0.55f, 0.55f, 0.6f), tint);
                Part(t, "BodyPart_Dome", PrimitiveType.Sphere, new Vector3(0, 0.62f, 0), new Vector3(0.45f, 0.35f, 0.45f), tint);
                ConePart(t, "BodyPart_Spike", new Vector3(0, 0.88f, 0), new Vector3(0.18f, 0.3f, 0.18f), tint);
            }
            else
            {
                // water/humanoid/swarm/melee/ranged generic
                float s = def.Role == UnitRole.Swarm ? 0.75f : 1f;
                Part(t, "BodyPart_Body", PrimitiveType.Capsule, new Vector3(0, 0.3f * s, 0), new Vector3(0.34f * s, 0.4f * s, 0.34f * s), tint);
                Part(t, "BodyPart_Head", PrimitiveType.Sphere, new Vector3(0, 0.62f * s, 0), Vector3.one * 0.24f * s, tint);
                Part(t, "FixedPart_Hat", PrimitiveType.Cylinder, new Vector3(0, 0.74f * s, 0), new Vector3(0.3f * s, 0.06f, 0.3f * s), Mat("trunk"));
                if (def.Proj == ProjKind.Bullet)
                    Part(t, "BodyPart_Gun", PrimitiveType.Cylinder, new Vector3(0.16f, 0.42f, 0.3f), new Vector3(0.05f, 0.35f, 0.05f), tint, new Vector3(90f, 0, 0));
                if (def.Proj == ProjKind.Orb)
                    Part(t, "BodyPart_Orb", PrimitiveType.Sphere, new Vector3(0, 0.85f, 0), Vector3.one * 0.16f, Mat("gold"));
            }

            float barY = isShipCard ? 1.35f : def.Role == UnitRole.Building ? 1.05f : def.Role == UnitRole.Tank ? 1.25f : 1.0f;
            AddBarAndLabel(root, barY, font);
            root.transform.localScale = Vector3.one * Mathf.Max(0.6f, def.VisualScale);
            SavePrefab(root, def.Id);
            return $"{PrefabDir}/Units/{def.Id}.prefab";
        }

        public const string BomberParrotFbxPath = "Assets/Models/BomberParrotV2.fbx";
        // Yaw applied to the FBX model child so the parrot faces +Z (UnitView
        // forward) in Unity. Verified visually after import; flip to 180 if needed.
        private const float BomberParrotModelYaw = 0f;
        private const float BomberParrotWingspan = 1.1f;

        private static bool TryAddBomberParrotModel(GameObject root)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(BomberParrotFbxPath);
            if (fbx == null) return false;
            var inst = Object.Instantiate(fbx);
            inst.name = "BodyPart_BomberParrot";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            // Fit wingspan (bounds X) to the air-unit scale of the other troops.
            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float span = found ? Mathf.Max(0.01f, bounds.size.x) : 1f;
            inst.transform.localScale = Vector3.one * (BomberParrotWingspan / span);
            inst.transform.localRotation = Quaternion.Euler(0f, BomberParrotModelYaw, 0f);
            // Fly altitude: model origin is at the feet; drop it so the body
            // rides at the same bob height as the other air troops (not on the ground).
            inst.transform.localPosition = new Vector3(0f, -0.22f, 0f);
            foreach (var c in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
            ApplyBomberTextures(inst);
            // Never frustum-cull the skinned parrot on stale bounds.
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var anim = inst.GetComponentInChildren<Animator>(true);
            if (anim == null)
            {
                // FBX root has no Animator in this import setup: add one and
                // bind the importer's Avatar so the rig still poses.
                anim = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(BomberParrotFbxPath))
                {
                    if (sub is Avatar av) { anim.avatar = av; break; }
                }
            }
            if (anim != null)
            {
                var ctrl = LoadOrCreateBomberParrotController();
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }
            return true;
        }

        // Blender FBX embeds textures in a .fbm style Unity's material-description
        // importer does not read, so the downscaled PNGs exported next to the FBX
        // (Assets/Models/Textures) are assigned here to cloned materials.
        private static readonly Dictionary<string, string> BomberTextureMap = new Dictionary<string, string>
        {
            { "Body", "3duToonParrotBody_Scarlet_DF" },
            { "TailFeathers", "3duToonParrotBody_Scarlet_DF" },
            { "Wings", "3duToonParrotWings_Scarlet_DF" },
            { "Hat", "3duToonParrot_PirateHat_DF" },
            { "Head", "3duToonParrotHead_Scarlet_DF" },
            { "Face", "3duToonParrotHead_Scarlet_DF" },
            { "Beak", "3duToonParrotHead_Scarlet_DF" },
            { "Claws", "3duToonParrotHead_Scarlet_DF" },
            { "Feet", "3duToonParrotHead_Scarlet_DF" },
            { "EyeWhite", "3duToonParrotHead_Scarlet_DF" },
            { "EyeIris", "3duToonParrotHead_Scarlet_DF" },
            { "EyePupil", "3duToonParrotHead_Scarlet_DF" },
            { "EyeEdge", "3duToonParrotHead_Scarlet_DF" },
            { "Eyelash", "3duToonParrotHead_Scarlet_DF" },
            { "InnerMouth", "3duToonParrotHead_Scarlet_DF" },
            { "Teeth", "3duToonParrotHead_Scarlet_DF" },
            { "Tongue", "3duToonParrotHead_Scarlet_DF" },
        };

        private static void ApplyBomberTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/BomberParrot";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "BomberParrot");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null || !BomberTextureMap.TryGetValue(src.name, out var texName)) continue;
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Models/Textures/{texName}.jpg");
                    if (tex == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    if (mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != tex)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        dirty = true;
                    }
                    // Source FBX materials carry metallic=1 (Blender import quirk):
                    // force matte-toon values or the parrot renders black.
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    {
                        mat.SetFloat("_Metallic", 0f);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") != 0.6f)
                    {
                        mat.SetFloat("_Smoothness", 0.6f);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindBomberClip(string suffix)
        {
            AnimationClip fallback = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(BomberParrotFbxPath))
            {
                if (a is AnimationClip clip)
                {
                    if (clip.name == suffix) return clip;
                    if (fallback == null && clip.name.EndsWith(suffix) &&
                        !clip.name.Contains("__preview__"))
                        fallback = clip;
                }
            }
            return fallback;
        }

        private static AnimatorController LoadOrCreateBomberParrotController()
        {
            string path = $"{PrefabDir}/Units/bomber_parrots.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0 &&
                existing.layers[0].stateMachine.states.Length > 0)
            {
                // Reuse only if the Fly motion actually resolves: after an FBX
                // swap (e.g. BomberParrot.fbx -> V2) the old clip references
                // break (motion == null) and the Animator plays bind pose.
                bool flyOk = false;
                foreach (var st in existing.layers[0].stateMachine.states)
                    if (st.state.name == "Fly" && st.state.motion != null) flyOk = true;
                if (flyOk)
                {
                    foreach (var st in existing.layers[0].stateMachine.states)
                        if (st.state.name == "Fly" && st.state.speed != 1.35f)
                        {
                            st.state.speed = 1.35f;
                            EditorUtility.SetDirty(existing);
                        }
                    return existing;
                }
            }
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var flyClip = FindBomberClip("Fly");
            var atkClip = FindBomberClip("Attack");
            if (flyClip == null) return null;
            flyClip.wrapMode = WrapMode.Loop;
            EditorUtility.SetDirty(flyClip);
            if (atkClip != null)
            {
                atkClip.wrapMode = WrapMode.Default;
                EditorUtility.SetDirty(atkClip);
            }
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var flyState = sm.AddState("Fly");
            flyState.motion = flyClip;
            flyState.speed = 1.35f; // real parrot wingbeat tempo (clip authored 1.5 Hz -> ~2 Hz)
            sm.defaultState = flyState;
            if (atkClip != null)
            {
                var atkState = sm.AddState("Attack");
                atkState.motion = atkClip;
                atkState.speed = 2.2f; // 5 s swoop clip -> ~2.3 s drop manoeuvre
                ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                var toAtk = flyState.AddTransition(atkState);
                toAtk.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAtk.hasExitTime = false;
                toAtk.duration = 0.05f;
                var toFly = atkState.AddTransition(flyState);
                toFly.hasExitTime = true;
                toFly.exitTime = 0.92f;
                toFly.duration = 0.12f;
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        public const string SharkDragonFbxPath = "Assets/Models/SharkDragon.fbx";
        // Yaw applied to the FBX model child so the shark dragon faces +Z
        // (UnitView forward). Verified by the PlayMode heading assertion
        // (head bone leads the swim velocity at yaw 0; 180 measured dot -0.99).
        private const float SharkDragonModelYaw = 0f;
        private const float SharkDragonLength = 1.9f;

        private static bool TryAddSharkDragonModel(GameObject root)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(SharkDragonFbxPath);
            if (fbx == null) return false;
            var inst = Object.Instantiate(fbx);
            inst.name = "BodyPart_SharkDragon";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            // Fit head-to-tail length (bounds Z after the FBX axis conversion)
            // to a hero-troop size, and centre the hull on the root so yaw
            // steering pivots mid-body.
            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float len = found ? Mathf.Max(0.01f, bounds.size.z) : 1f;
            float s = SharkDragonLength / len;
            inst.transform.localScale = Vector3.one * s;
            inst.transform.localRotation = Quaternion.Euler(0f, SharkDragonModelYaw, 0f);
            // Centre horizontally on the root; drop slightly so the belly
            // rides at the waterline (dorsal fin + folded wings stay above,
            // legs trail submerged). Buoyancy (UnitView) owns fine Y.
            Vector3 c = found ? bounds.center : Vector3.zero;
            inst.transform.localPosition = new Vector3(-c.x * s, -0.06f - c.y * s, -c.z * s);
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
            ApplySharkDragonTextures(inst);
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var anim = inst.GetComponentInChildren<Animator>(true);
            if (anim == null)
            {
                anim = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(SharkDragonFbxPath))
                {
                    if (sub is Avatar av) { anim.avatar = av; break; }
                }
            }
            if (anim != null)
            {
                var ctrl = LoadOrCreateSharkDragonController();
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }
            Debug.Log($"[PirateRoyale] SharkDragon fitted: rawLenZ={len:F2} scale={s:F4} centre={c}");
            return true;
        }

        // Blender packed textures saved next to the FBX by the export script
        // (Assets/Models/Textures): Scales colour+normal, Eyes colour. The
        // FBX "material_0" (teeth) is plain white; source materials carry
        // metallic quirks, so cloned materials are forced matte.
        private static void ApplySharkDragonTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/SharkDragon";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "SharkDragon");
            var scalesTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/SharkDragon_Scales.png");
            var scalesNrm = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/SharkDragon_Scales_Normal.png");
            var eyesTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/SharkDragon_Eyes.png");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    Texture2D baseTex = src.name == "Scales" ? scalesTex :
                                        src.name == "Eyes" ? eyesTex : null;
                    if (baseTex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != baseTex)
                    {
                        mat.SetTexture("_BaseMap", baseTex);
                        dirty = true;
                    }
                    if (src.name == "Scales" && scalesNrm != null && mat.HasProperty("_BumpMap") &&
                        mat.GetTexture("_BumpMap") != scalesNrm)
                    {
                        mat.SetTexture("_BumpMap", scalesNrm);
                        if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.6f);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    {
                        mat.SetFloat("_Metallic", 0f);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") != 0.45f)
                    {
                        mat.SetFloat("_Smoothness", src.name == "Eyes" ? 0.85f : 0.45f);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindSharkDragonClip(string suffix)
        {
            AnimationClip fallback = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(SharkDragonFbxPath))
            {
                if (a is AnimationClip clip)
                {
                    if (clip.name == suffix) return clip;
                    if (fallback == null && clip.name.EndsWith(suffix) &&
                        !clip.name.Contains("__preview__"))
                        fallback = clip;
                }
            }
            return fallback;
        }

        private static AnimatorController LoadOrCreateSharkDragonController()
        {
            string path = $"{PrefabDir}/Units/shark_dragon.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0 &&
                existing.layers[0].stateMachine.states.Length > 0)
            {
                // Reuse only if the Swim motion resolves (same stale-clip
                // guard as the Bomber Parrots controller).
                bool swimOk = false;
                foreach (var st in existing.layers[0].stateMachine.states)
                    if (st.state.name == "Swim" && st.state.motion != null) swimOk = true;
                if (swimOk) return existing;
            }
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var swimClip = FindSharkDragonClip("Swim");
            var atkClip = FindSharkDragonClip("Attack");
            if (swimClip == null) return null;
            swimClip.wrapMode = WrapMode.Loop;
            EditorUtility.SetDirty(swimClip);
            if (atkClip != null)
            {
                atkClip.wrapMode = WrapMode.Default;
                EditorUtility.SetDirty(atkClip);
            }
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var swimState = sm.AddState("Swim");
            swimState.motion = swimClip;
            sm.defaultState = swimState;
            if (atkClip != null)
            {
                var atkState = sm.AddState("Attack");
                atkState.motion = atkClip;
                atkState.speed = 1.3f; // 1.5 s authored bite -> ~1.15 s (= attack cd)
                ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                var toAtk = swimState.AddTransition(atkState);
                toAtk.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAtk.hasExitTime = false;
                toAtk.duration = 0.05f;
                var toSwim = atkState.AddTransition(swimState);
                toSwim.hasExitTime = true;
                toSwim.exitTime = 0.92f;
                toSwim.duration = 0.12f;
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        public const string PirateArcherFbxPath = "Assets/Models/PirateArcher.fbx";
        // Yaw applied to the FBX model child so the archer faces +Z
        // (UnitView forward). Blender export faces -Y -> FBX +Z like the
        // shark dragon; the PlayMode heading check verifies at yaw 0.
        private const float PirateArcherModelYaw = 0f;
        private const float PirateArcherHeight = 0.92f;

        private static bool TryAddPirateArcherModel(GameObject root)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(PirateArcherFbxPath);
            if (fbx == null) return false;
            var inst = Object.Instantiate(fbx);
            inst.name = "BodyPart_PirateArcher";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            // Fit total height (raft bottom to hat top, bounds Y) to the
            // humanoid troop scale of the other ranged units and centre
            // horizontally on the root; the raft bottom rides just below
            // the waterline (buoyancy owns fine Y).
            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float h = found ? Mathf.Max(0.01f, bounds.size.y) : 1f;
            float s = PirateArcherHeight / h;
            inst.transform.localScale = Vector3.one * s;
            inst.transform.localRotation = Quaternion.Euler(0f, PirateArcherModelYaw, 0f);
            Vector3 c = found ? bounds.center : Vector3.zero;
            float minY = found ? bounds.min.y : 0f;
            inst.transform.localPosition = new Vector3(-c.x * s, -minY * s - 0.06f, -c.z * s);
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
            // Unity's FBX importer flattens Blender bone-parented meshes to
            // the model root (Crossbow/Bolt/Quiver were static children of
            // BodyPart_PirateArcher — "bow not moving, arrow not seen").
            // Reparent them under their bones, preserving world transforms
            // at bind pose, so they follow the animation.
            ReparentArcherProp(inst, "Crossbow", "hand.R");
            ReparentArcherProp(inst, "Arrow", "hand.R");
            ReparentArcherProp(inst, "Muzzle", "hand.R");
            ReparentArcherProp(inst, "Quiver", "chest");
            // The Muzzle node is a spawn marker, not a visible prop: hide its
            // mesh (UnitView.FindMuzzle still parents the FX marker under it).
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Muzzle") continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                    r.enabled = false;
            }
            ApplyPirateArcherTextures(inst);
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var anim = inst.GetComponentInChildren<Animator>(true);
            if (anim == null)
            {
                anim = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(PirateArcherFbxPath))
                {
                    if (sub is Avatar av) { anim.avatar = av; break; }
                }
            }
            if (anim != null)
            {
                var ctrl = LoadOrCreatePirateArcherController();
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }
            Debug.Log($"[PirateRoyale] PirateArcher fitted: rawH={h:F2} scale={s:F4} centre={c} minY={minY:F2}");
            return true;
        }

        // Move a prop node under its bone transform, preserving its world
        // transform at bind pose so it tracks the animated bone exactly.
        private static void ReparentArcherProp(GameObject inst, string propName, string boneName)
        {
            Transform prop = null, bone = null;
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == propName && prop == null) prop = t;
                if (t.name == boneName && bone == null) bone = t;
            }
            if (prop == null || bone == null || prop == bone)
            {
                Debug.LogWarning($"[PirateRoyale] Archer prop reparent skipped: prop={propName} bone={boneName} found={prop != null}/{bone != null}");
                return;
            }
            prop.SetParent(bone, true);
        }

        // Single-atlas stylized materials: one character texture for
        // body/crossbow/bolt/quiver, one for the raft. Cloned materials are
        // forced matte (FBX source materials carry metallic quirks).
        private static void ApplyPirateArcherTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/PirateArcher";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "PirateArcher");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/PirateArcher_Texture.png");
            var raftTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/PirateArcher_Raft.png");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    var baseTex = src.name == "Raft" ? raftTex : tex;
                    if (baseTex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != baseTex)
                    {
                        mat.SetTexture("_BaseMap", baseTex);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    {
                        mat.SetFloat("_Metallic", 0f);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") != 0.35f)
                    {
                        mat.SetFloat("_Smoothness", 0.35f);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindPirateArcherClip(string suffix)
        {
            AnimationClip fallback = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(PirateArcherFbxPath))
            {
                if (a is AnimationClip clip)
                {
                    if (clip.name == suffix) return clip;
                    if (fallback == null && clip.name.EndsWith(suffix) &&
                        !clip.name.Contains("__preview__"))
                        fallback = clip;
                }
            }
            return fallback;
        }

        private static AnimatorController LoadOrCreatePirateArcherController()
        {
            string path = $"{PrefabDir}/Units/pirate_archer.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0 &&
                existing.layers[0].stateMachine.states.Length > 0)
            {
                // Reuse only if the Idle motion resolves AND the controller
                // matches the raft-turret scheme (no Run locomotion: she
                // idles on the raft, glides, turns to target, fires).
                bool idleOk = false, hasRun = false;
                foreach (var st in existing.layers[0].stateMachine.states)
                {
                    if (st.state.name == "Idle" && st.state.motion != null) idleOk = true;
                    if (st.state.name == "Run") hasRun = true;
                }
                if (idleOk && !hasRun) return existing;
            }
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var idleClip = FindPirateArcherClip("Idle");
            var atkClip = FindPirateArcherClip("Attack");
            if (idleClip == null) return null;
            idleClip.wrapMode = WrapMode.Loop;
            EditorUtility.SetDirty(idleClip);
            if (atkClip != null)
            {
                atkClip.wrapMode = WrapMode.Default;
                EditorUtility.SetDirty(atkClip);
            }
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;
            var idleState = sm.AddState("Idle");
            idleState.motion = idleClip;
            sm.defaultState = idleState;
            if (atkClip != null)
            {
                var atkState = sm.AddState("Attack");
                atkState.motion = atkClip;
                atkState.speed = 2.2f; // 3 s authored aim/fire -> ~1.36 s (= attack cd)
                var toAtk = idleState.AddTransition(atkState);
                toAtk.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAtk.hasExitTime = false;
                toAtk.duration = 0.05f;
                var toIdle2 = atkState.AddTransition(idleState);
                toIdle2.hasExitTime = true;
                toIdle2.exitTime = 0.92f;
                toIdle2.duration = 0.12f;
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        public const string SeaMineFbxPath = "Assets/Models/SeaMine.fbx";
        private const float SeaMineDiameter = 0.55f;

        private static bool TryAddSeaMineModel(GameObject root)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(SeaMineFbxPath);
            if (fbx == null) return false;
            var inst = Object.Instantiate(fbx);
            inst.name = "BodyPart_SeaMine";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            // Fit the widest horizontal extent to troop scale, centre the
            // ball on the root and float it mid-body at the waterline
            // (top horns above, bottom spike submerged).
            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float wide = found ? Mathf.Max(bounds.size.x, bounds.size.z) : 1f;
            float s = SeaMineDiameter / Mathf.Max(0.01f, wide);
            inst.transform.localScale = Vector3.one * s;
            Vector3 c = found ? bounds.center : Vector3.zero;
            inst.transform.localPosition = new Vector3(-c.x * s, -c.y * s, -c.z * s);
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
            ApplySeaMineTextures(inst);
            Debug.Log($"[PirateRoyale] SeaMine fitted: rawWide={wide:F2} scale={s:F4} centre={c}");
            return true;
        }

        private static void ApplySeaMineTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/SeaMine";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "SeaMine");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/SeaMine_Texture.png");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    if (tex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != tex)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0.05f)
                    {
                        mat.SetFloat("_Metallic", 0.05f); // painted steel shell (keep bright)
                        dirty = true;
                    }
                    if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") != 0.45f)
                    {
                        mat.SetFloat("_Smoothness", 0.45f);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        /// <summary>Menu PirateRoyale/Build Sea Mines Card — builds the
        /// sea_mines prefab from the static mine FBX, writes the
        /// CardDefinition asset and registers it in UnitPrefabLibrary
        /// together with the prefab. Idempotent.</summary>
        [MenuItem("PirateRoyale/Build Sea Mines Card")]
        public static void BuildSeaMinesCard()
        {
            AssetDatabase.ImportAsset(SeaMineFbxPath, ImportAssetOptions.ForceSynchronousImport);
            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("sea_mines");
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/sea_mines.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.mine = def.Mine; asset.muzzleOffset = def.MuzzleOffset;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.75f, 0.15f, 0.1f);
            EditorUtility.SetDirty(asset);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("sea_mines");
                if (idx < 0) { keys.Add("sea_mines"); prefabs.Add(prefab); }
                else if (idx < prefabs.Count) prefabs[idx] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Sea Mines card built: prefab={prefabPath}, card asset={cardPath}.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Build Broadside Battery Card — writes
        /// the Broadside Battery spell CardDefinition asset (no prefab: the
        /// King's own side cannons fire; spells have no library entry).</summary>
        [MenuItem("PirateRoyale/Build Broadside Battery Card")]
        public static void BuildBroadsideBatteryCard()
        {
            var def = CardDatabase.Get("broadside_battery");
            string cardPath = "Assets/PirateRoyale/Data/Cards/broadside_battery.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.mine = def.Mine; asset.muzzleOffset = def.MuzzleOffset;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.45f, 0.3f, 0.15f);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Broadside Battery card built: card asset={cardPath}.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public const string DuckMusketeerFbxPath = "Assets/Models/DuckMusketeer.fbx";
        // Duck faces +X in Blender (beak/musket); yaw +90 deg faces it
        // Unity +Z (UnitView forward). Verified by the PlayMode heading
        // test (muzzle leads velocity at +90; -90 measured dot -0.97).
        private const float DuckMusketeerModelYaw = 90f;
        private const float DuckMusketeerHeight = 0.85f;

        private static bool TryAddDuckMusketeerModel(GameObject root)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(DuckMusketeerFbxPath);
            if (fbx == null) return false;
            var inst = Object.Instantiate(fbx);
            inst.name = "BodyPart_DuckMusketeer";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            // Fit total height to humanoid troop scale, centre horizontally,
            // feet just under the waterline (buoyancy owns fine Y).
            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float h = found ? Mathf.Max(0.01f, bounds.size.y) : 1f;
            float s = DuckMusketeerHeight / h;
            inst.transform.localScale = Vector3.one * s;
            inst.transform.localRotation = Quaternion.Euler(0f, DuckMusketeerModelYaw, 0f);
            Vector3 c = found ? bounds.center : Vector3.zero;
            float minY = found ? bounds.min.y : 0f;
            inst.transform.localPosition = new Vector3(-c.x * s, -minY * s - 0.08f, -c.z * s);
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
            ApplyDuckMusketeerTextures(inst);
            // Muzzle node is a spawn marker, not a visible prop; snap MuzzleTip
            // (parented under Chest) to the exact bind-pose barrel mouth so
            // bullets and muzzle FX track the live animated gun barrel.
            Transform chestNode = null, tipNode = null;
            SkinnedMeshRenderer muskSmr = null;
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Chest") chestNode = t;
                if (t.name == "MuzzleTip") tipNode = t;
                if (t.name == "Musket") muskSmr = t.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (t.name != "muzzle") continue;
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                    r.enabled = false;
            }
            if (muskSmr != null && muskSmr.sharedMesh != null)
            {
                var verts = muskSmr.sharedMesh.vertices;
                var l2w = muskSmr.transform.localToWorldMatrix;
                Vector3 bestTip = default;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 w = l2w.MultiplyPoint(verts[i]);
                    float dist = Vector3.Distance(w, root.transform.position);
                    if (dist < 0.15f || dist > 0.9f) continue;
                    Vector3 loc = root.transform.InverseTransformPoint(w);
                    float sc = loc.z - Mathf.Abs(loc.x) * 0.5f;
                    if (sc > bestScore) { bestScore = sc; bestTip = w; }
                }
                if (bestScore > float.NegativeInfinity)
                {
                    if (tipNode == null && chestNode != null)
                    {
                        var goTip = new GameObject("MuzzleTip");
                        goTip.transform.SetParent(chestNode, false);
                        tipNode = goTip.transform;
                    }
                    if (tipNode != null)
                    {
                        if (chestNode != null && tipNode.parent != chestNode)
                            tipNode.SetParent(chestNode, true);
                        tipNode.position = bestTip;
                    }
                }
            }
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var anim = inst.GetComponentInChildren<Animator>(true);
            if (anim == null)
            {
                anim = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(DuckMusketeerFbxPath))
                {
                    if (sub is Avatar av) { anim.avatar = av; break; }
                }
            }
            if (anim != null)
            {
                var ctrl = LoadOrCreateDuckMusketeerController();
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }
            Debug.Log($"[PirateRoyale] DuckMusketeer fitted: rawH={h:F2} scale={s:F4} centre={c} minY={minY:F2}");
            return true;
        }

        private static void ApplyDuckMusketeerTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/DuckMusketeer";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "DuckMusketeer");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/DuckMusketeer_Texture.png");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    // Body material carries the atlas; musket flat-colour
                    // materials keep their authored colours.
                    if (src.name == "Material.001" && tex != null && mat.HasProperty("_BaseMap") &&
                        mat.GetTexture("_BaseMap") != tex)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    {
                        mat.SetFloat("_Metallic", 0f);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Smoothness") && mat.GetFloat("_Smoothness") != 0.4f)
                    {
                        mat.SetFloat("_Smoothness", 0.4f);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindDuckMusketeerClip(string suffix)
        {
            AnimationClip fallback = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(DuckMusketeerFbxPath))
            {
                if (a is AnimationClip clip)
                {
                    if (clip.name == suffix) return clip;
                    if (fallback == null && clip.name.EndsWith(suffix) &&
                        !clip.name.Contains("__preview__"))
                        fallback = clip;
                }
            }
            return fallback;
        }

        private static void BuildDuckMusketeerClips(out AnimationClip idleOut, out AnimationClip atkOut)
        {
            idleOut = null;
            atkOut = null;
            var fbxIdle = FindDuckMusketeerClip("Idle");
            var fbxAtk = FindDuckMusketeerClip("Attack");
            if (fbxIdle == null) return;

            string idlePath = $"{PrefabDir}/Units/duck_musketeer_idle.anim";
            if (AssetDatabase.LoadAssetAtPath<AnimationClip>(idlePath) != null)
                AssetDatabase.DeleteAsset(idlePath);
            idleOut = Object.Instantiate(fbxIdle);
            idleOut.name = "duck_musketeer_idle";
            idleOut.wrapMode = WrapMode.Loop;
            var idleSettings = AnimationUtility.GetAnimationClipSettings(idleOut);
            idleSettings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(idleOut, idleSettings);
            AssetDatabase.CreateAsset(idleOut, idlePath);

            if (fbxAtk != null)
            {
                string atkPath = $"{PrefabDir}/Units/duck_musketeer_attack.anim";
                if (AssetDatabase.LoadAssetAtPath<AnimationClip>(atkPath) != null)
                    AssetDatabase.DeleteAsset(atkPath);
                atkOut = new AnimationClip { name = "duck_musketeer_attack", frameRate = fbxAtk.frameRate, wrapMode = WrapMode.Default };
                // Remove the pre-shot downward dip (0..0.28s in the FBX take) so the
                // shot fires at t=0 from level aim, kicks immediately into peak recoil
                // (fbx t=0.40s) at t=0.12s, and recovers smoothly to rest by t=0.89s.
                const float recoilSrcT = 0.40f;
                const float recoilDstT = 0.12f;
                const float shift = recoilSrcT - recoilDstT;
                foreach (var binding in AnimationUtility.GetCurveBindings(fbxAtk))
                {
                    var src = AnimationUtility.GetEditorCurve(fbxAtk, binding);
                    if (src == null) continue;
                    var keys = new List<Keyframe>();
                    float v0 = src.Evaluate(0f);
                    float vPeak = src.Evaluate(recoilSrcT);
                    keys.Add(new Keyframe(0f, v0));
                    keys.Add(new Keyframe(recoilDstT, vPeak));
                    foreach (var kf in src.keys)
                    {
                        if (kf.time > recoilSrcT + 0.001f)
                        {
                            var nk = kf;
                            nk.time = kf.time - shift;
                            keys.Add(nk);
                        }
                    }
                    var dst = new AnimationCurve(keys.ToArray());
                    AnimationUtility.SetEditorCurve(atkOut, binding, dst);
                }
                atkOut.EnsureQuaternionContinuity();
                var atkSettings = AnimationUtility.GetAnimationClipSettings(atkOut);
                atkSettings.loopTime = false;
                AnimationUtility.SetAnimationClipSettings(atkOut, atkSettings);
                AssetDatabase.CreateAsset(atkOut, atkPath);
            }
        }

        private static AnimatorController LoadOrCreateDuckMusketeerController()
        {
            string path = $"{PrefabDir}/Units/duck_musketeer.controller";
            string idleClipPath = $"{PrefabDir}/Units/duck_musketeer_idle.anim";
            string atkClipPath = $"{PrefabDir}/Units/duck_musketeer_attack.anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0 &&
                existing.layers[0].stateMachine.states.Length > 0)
            {
                bool idleOk = false, atkOk = false;
                foreach (var st in existing.layers[0].stateMachine.states)
                {
                    if (st.state.name == "Idle" && st.state.motion != null &&
                        AssetDatabase.GetAssetPath(st.state.motion) == idleClipPath) idleOk = true;
                    if (st.state.name == "Attack" && st.state.motion != null &&
                        AssetDatabase.GetAssetPath(st.state.motion) == atkClipPath) atkOk = true;
                }
                if (idleOk && atkOk) return existing;
            }
            if (existing != null) AssetDatabase.DeleteAsset(path);
            BuildDuckMusketeerClips(out var idleClip, out var atkClip);
            if (idleClip == null) return null;
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var idleState = sm.AddState("Idle");
            idleState.motion = idleClip;
            sm.defaultState = idleState;
            if (atkClip != null)
            {
                var atkState = sm.AddState("Attack");
                atkState.motion = atkClip;
                atkState.speed = 1.0f;
                ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                var toAtk = idleState.AddTransition(atkState);
                toAtk.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAtk.hasExitTime = false;
                toAtk.duration = 0.02f;
                var toIdle = atkState.AddTransition(idleState);
                toIdle.hasExitTime = true;
                toIdle.exitTime = 0.92f;
                toIdle.duration = 0.12f;
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        /// <summary>Menu PirateRoyale/Build Duck Musketeer Card — imports
        /// the DuckMusketeer FBX (Idle loops), builds the duck_musketeer
        /// prefab, writes the CardDefinition asset and registers it in
        /// UnitPrefabLibrary together with the prefab. Idempotent.</summary>
        [MenuItem("PirateRoyale/Build Duck Musketeer Card")]
        public static void BuildDuckMusketeerCard()
        {
            AssetDatabase.ImportAsset(DuckMusketeerFbxPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(DuckMusketeerFbxPath) as ModelImporter;
            if (importer != null)
            {
                // Read/Write so UnitView can read the musket's bind-pose
                // vertices to locate the real barrel tip at runtime.
                bool changed = false;
                if (!importer.isReadable) { importer.isReadable = true; changed = true; }
                var clips = new List<ModelImporterClipAnimation>(importer.clipAnimations);
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i];
                    if (c.name.EndsWith("Idle") && !c.loopTime) { c.loopTime = true; clips[i] = c; changed = true; }
                    if (c.name.EndsWith("Attack") && c.loopTime) { c.loopTime = false; clips[i] = c; changed = true; }
                }
                if (changed) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("duck_musketeer");
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/duck_musketeer.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.mine = def.Mine; asset.muzzleOffset = def.MuzzleOffset;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.3f, 0.65f, 0.35f);
            EditorUtility.SetDirty(asset);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("duck_musketeer");
                if (idx < 0) { keys.Add("duck_musketeer"); prefabs.Add(prefab); }
                else if (idx < prefabs.Count) prefabs[idx] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Duck Musketeer card built: prefab={prefabPath}, card asset={cardPath}, controller=(duck_musketeer.controller).");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Build Pirate Archer Card — imports the
        /// PirateArcher FBX (Idle clip loops), builds the pirate_archer
        /// prefab from the skeletal model (see TryAddPirateArcherModel),
        /// writes the CardDefinition asset and registers it in the
        /// UnitPrefabLibrary together with the prefab. Idempotent.</summary>
        [MenuItem("PirateRoyale/Build Pirate Archer Card")]
        public static void BuildPirateArcherCard()
        {
            AssetDatabase.ImportAsset(PirateArcherFbxPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(PirateArcherFbxPath) as ModelImporter;
            if (importer != null)
            {
                var clips = new List<ModelImporterClipAnimation>(importer.clipAnimations);
                bool changed = false;
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i];
                    if ((c.name.EndsWith("Idle") || c.name.EndsWith("Run")) && !c.loopTime) { c.loopTime = true; clips[i] = c; changed = true; }
                    if (c.name.EndsWith("Attack") && c.loopTime) { c.loopTime = false; clips[i] = c; changed = true; }
                }
                if (changed) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("pirate_archer");
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/pirate_archer.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.9f, 0.25f, 0.55f);
            EditorUtility.SetDirty(asset);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("pirate_archer");
                if (idx < 0) { keys.Add("pirate_archer"); prefabs.Add(prefab); }
                else if (idx < prefabs.Count) prefabs[idx] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Pirate Archer card built: prefab={prefabPath}, card asset={cardPath}, controller=(pirate_archer.controller).");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Build Shark Dragon Card — imports the
        /// SharkDragon FBX (Swim clip loops), builds the shark_dragon prefab
        /// from the skeletal model (see TryAddSharkDragonModel), writes the
        /// CardDefinition asset and registers it in UnitPrefabLibrary
        /// together with the prefab (never sync one without the other).
        /// Idempotent.</summary>
        [MenuItem("PirateRoyale/Build Shark Dragon Card")]
        public static void BuildSharkDragonCard()
        {
            AssetDatabase.ImportAsset(SharkDragonFbxPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(SharkDragonFbxPath) as ModelImporter;
            if (importer != null)
            {
                var clips = new List<ModelImporterClipAnimation>(importer.clipAnimations);
                bool changed = false;
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i];
                    if (c.name.EndsWith("Swim") && !c.loopTime) { c.loopTime = true; clips[i] = c; changed = true; }
                    if (c.name.EndsWith("Attack") && c.loopTime) { c.loopTime = false; clips[i] = c; changed = true; }
                }
                if (changed) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            // The scales normal map must import as a normal map, not colour.
            var nrmImporter = AssetImporter.GetAtPath("Assets/Models/Textures/SharkDragon_Scales_Normal.png") as TextureImporter;
            if (nrmImporter != null && nrmImporter.textureType != TextureImporterType.NormalMap)
            {
                nrmImporter.textureType = TextureImporterType.NormalMap;
                nrmImporter.SaveAndReimport();
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("shark_dragon");
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/shark_dragon.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.1f, 0.45f, 0.5f);
            EditorUtility.SetDirty(asset);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("shark_dragon");
                if (idx < 0) { keys.Add("shark_dragon"); prefabs.Add(prefab); }
                else if (idx < prefabs.Count) prefabs[idx] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Shark Dragon card built: prefab={prefabPath}, card asset={cardPath}, controller=(shark_dragon.controller).");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public const string MegalodonFbxPath = "Assets/Models/Megalodon.fbx";
        // Head/jaws sit at Blender -Y and tail at +Y (same convention as
        // SharkDragon.fbx), so yaw 0 faces Unity +Z (UnitView forward).
        private const float MegalodonModelYaw = 0f;
        private const float MegalodonLength = 2.35f;

        private static bool TryAddMegalodonModel(GameObject root)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(MegalodonFbxPath);
            if (source == null)
            {
                Debug.LogError($"[PirateRoyale] Could not load Megalodon FBX at '{MegalodonFbxPath}'.");
                return false;
            }

            var inst = Object.Instantiate(source);
            inst.name = "BodyPart_Megalodon";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float rawLen = found ? Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.z)) : 1f;
            float scale = MegalodonLength / rawLen;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localRotation = Quaternion.Euler(0f, MegalodonModelYaw, 0f);
            Vector3 c = found ? bounds.center : Vector3.zero;
            Quaternion yawRot = Quaternion.Euler(0f, MegalodonModelYaw, 0f);
            Vector3 rc = yawRot * (c * scale);
            inst.transform.localPosition = new Vector3(-rc.x, -0.08f - rc.y, -rc.z);

            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            ApplyMegalodonTextures(inst);

            // Keep a real coarse hull collider on the prefab for Unity-side
            // queries/debugging. MatchSim remains authoritative for gameplay
            // collision and uses BalanceConfig's HTML-space hull radius.
            var hull = root.GetComponent<CapsuleCollider>();
            if (hull == null) hull = root.AddComponent<CapsuleCollider>();
            hull.direction = 2;
            hull.isTrigger = false;
            hull.center = new Vector3(0f, 0.08f, 0f);
            hull.radius = found ? Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * scale * 0.42f, 0.22f, 0.62f) : 0.42f;
            hull.height = found ? Mathf.Max(hull.radius * 2f, rawLen * scale * 0.96f) : MegalodonLength;

            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var animator = inst.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                animator = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(MegalodonFbxPath))
                    if (sub is Avatar avatar) { animator.avatar = avatar; break; }
            }
            if (animator != null)
            {
                var controller = LoadOrCreateMegalodonController();
                if (controller != null) animator.runtimeAnimatorController = controller;
            }
            Debug.Log($"[PirateRoyale] Megalodon fitted: rawLen={rawLen:F2} scale={scale:F4} yaw={MegalodonModelYaw} source={MegalodonFbxPath}");
            return true;
        }

        private static Texture2D LoadMegalodonTexture(string prefix, string suffix, bool isNormal = false, bool isLinear = false)
        {
            string path = $"Assets/Models/Megladon/Textures/{prefix}_{suffix}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                bool dirty = false;
                if (isNormal && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if (isLinear && importer.sRGBTexture)
                {
                    importer.sRGBTexture = false;
                    dirty = true;
                }
                if (dirty) importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void ApplyMegalodonTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/Megalodon";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "Megalodon");

            var texMap = new Dictionary<string, string>
            {
                { "Material.001", "defaultMat.009" },
                { "defaultMat.004", "defaultMat.004" },
                { "defaultMat.008", "defaultMat.008" },
                { "defaultMat.010", "defaultMat.010" },
                { "defaultMat.011", "defaultMat.011" },
            };

            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;

                    if (texMap.TryGetValue(src.name, out string prefix))
                    {
                        var baseTex = LoadMegalodonTexture(prefix, "Base_Color");
                        var nrmTex = LoadMegalodonTexture(prefix, "Normal_OpenGL", isNormal: true);
                        var aoTex = LoadMegalodonTexture(prefix, "Mixed_AO", isLinear: true);
                        if (baseTex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != baseTex)
                        {
                            mat.SetTexture("_BaseMap", baseTex);
                            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                            dirty = true;
                        }
                        if (nrmTex != null && mat.HasProperty("_BumpMap") && mat.GetTexture("_BumpMap") != nrmTex)
                        {
                            mat.SetTexture("_BumpMap", nrmTex);
                            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.7f);
                            mat.EnableKeyword("_NORMALMAP");
                            dirty = true;
                        }
                        if (aoTex != null && mat.HasProperty("_OcclusionMap") && mat.GetTexture("_OcclusionMap") != aoTex)
                        {
                            mat.SetTexture("_OcclusionMap", aoTex);
                            dirty = true;
                        }
                        bool isMetal = src.name == "defaultMat.004" || src.name == "defaultMat.008";
                        float wantMetallic = isMetal ? 0.35f : 0f;
                        float wantSmooth = src.name == "Material.001" ? 0.42f : isMetal ? 0.55f : 0.35f;
                        if (mat.HasProperty("_Metallic") && Mathf.Abs(mat.GetFloat("_Metallic") - wantMetallic) > 0.01f)
                        {
                            mat.SetFloat("_Metallic", wantMetallic);
                            dirty = true;
                        }
                        if (mat.HasProperty("_Smoothness") && Mathf.Abs(mat.GetFloat("_Smoothness") - wantSmooth) > 0.01f)
                        {
                            mat.SetFloat("_Smoothness", wantSmooth);
                            dirty = true;
                        }
                    }
                    else if (src.name == "defaultMat.007")
                    {
                        var eyeCol = new Color(0.05f, 0.05f, 0.06f, 1f);
                        if (mat.HasProperty("_BaseColor") && mat.GetColor("_BaseColor") != eyeCol)
                        {
                            mat.SetColor("_BaseColor", eyeCol);
                            dirty = true;
                        }
                        if (mat.HasProperty("_Smoothness") && Mathf.Abs(mat.GetFloat("_Smoothness") - 0.85f) > 0.01f)
                        {
                            mat.SetFloat("_Smoothness", 0.85f);
                            dirty = true;
                        }
                        if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                        {
                            mat.SetFloat("_Metallic", 0f);
                            dirty = true;
                        }
                    }

                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindMegalodonClip(string suffix, bool secondFallback = false)
        {
            var clips = new List<AnimationClip>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(MegalodonFbxPath))
            {
                if (!(asset is AnimationClip clip) || clip.name.Contains("__preview__")) continue;
                if (clip.name.Equals(suffix, System.StringComparison.OrdinalIgnoreCase) ||
                    clip.name.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase)) return clip;
                clips.Add(clip);
            }
            if (clips.Count == 0) return null;
            return clips[Mathf.Clamp(secondFallback ? 1 : 0, 0, clips.Count - 1)];
        }

        private static AnimatorController LoadOrCreateMegalodonController()
        {
            string path = $"{PrefabDir}/Units/megalodon.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0)
            {
                bool hasValidSwim = false;
                foreach (var state in existing.layers[0].stateMachine.states)
                {
                    if (state.state.name == "Swim" && state.state.motion != null &&
                        AssetDatabase.GetAssetPath(state.state.motion) == MegalodonFbxPath)
                        hasValidSwim = true;
                }
                if (hasValidSwim) return existing;
                AssetDatabase.DeleteAsset(path);
            }

            var swim = FindMegalodonClip("Swim");
            var attack = FindMegalodonClip("Attack", secondFallback: true);
            if (swim == null) return null;
            swim.wrapMode = WrapMode.Loop;
            if (attack != null) attack.wrapMode = WrapMode.Default;

            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = controller.layers[0].stateMachine;
            var swimState = sm.AddState("Swim");
            swimState.motion = swim;
            sm.defaultState = swimState;
            if (attack != null && attack != swim)
            {
                var attackState = sm.AddState("Attack");
                attackState.motion = attack;
                attackState.speed = 1.15f;
                controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                var toAttack = swimState.AddTransition(attackState);
                toAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAttack.hasExitTime = false;
                toAttack.duration = 0.05f;
                var toSwim = attackState.AddTransition(swimState);
                toSwim.hasExitTime = true;
                toSwim.exitTime = 0.92f;
                toSwim.duration = 0.12f;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        /// <summary>Builds the Megalodon from Assets/Models/Megalodon.fbx
        /// (exported from Assets/Models/Megladon/megaladon.blend so Unity does
        /// not need Blender in PATH). Creates the textured prefab, Swim/Attack
        /// controller, coarse hull collider, card asset, and library entry.</summary>
        [MenuItem("PirateRoyale/Build Megalodon Card")]
        public static void BuildMegalodonCard()
        {
            AssetDatabase.ImportAsset(MegalodonFbxPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(MegalodonFbxPath) as ModelImporter;
            if (importer != null)
            {
                var defaults = importer.defaultClipAnimations ?? System.Array.Empty<ModelImporterClipAnimation>();
                var sourceClips = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                    ? importer.clipAnimations
                    : defaults;
                var clips = new List<ModelImporterClipAnimation>(sourceClips);
                bool changed = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
                for (int i = 0; i < clips.Count; i++)
                {
                    var clip = clips[i];
                    foreach (var defClip in defaults)
                    {
                        if (defClip.takeName == clip.takeName &&
                            (Mathf.Abs(clip.firstFrame - defClip.firstFrame) > 0.01f ||
                             Mathf.Abs(clip.lastFrame - defClip.lastFrame) > 0.01f))
                        {
                            clip.firstFrame = defClip.firstFrame;
                            clip.lastFrame = defClip.lastFrame;
                            clips[i] = clip;
                            changed = true;
                            break;
                        }
                    }
                    if (clip.name.EndsWith("Swim", System.StringComparison.OrdinalIgnoreCase) && !clip.loopTime)
                    { clip.loopTime = true; clips[i] = clip; changed = true; }
                    if (clip.name.EndsWith("Attack", System.StringComparison.OrdinalIgnoreCase) && clip.loopTime)
                    { clip.loopTime = false; clips[i] = clip; changed = true; }
                }
                if (changed && clips.Count > 0) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("megalodon");
            if (def == null) { Debug.LogError("[PirateRoyale] Missing megalodon CardData."); return; }
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/megalodon.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed; asset.atkCd = def.AtkCd;
            asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow; asset.burn = def.Burn;
            asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius; asset.tentacles = def.Tentacles;
            asset.pull = def.Pull; asset.dualShot = def.DualShot; asset.shellArmor = def.ShellArmor;
            asset.targetsKingGunboats = def.TargetsKingGunboats; asset.healAura = def.HealAura;
            asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn; asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.16f, 0.28f, 0.34f);
            EditorUtility.SetDirty(asset);

            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>("Assets/PirateRoyale/Data/UnitPrefabLibrary.asset");
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int index = keys.IndexOf(def.Id);
                if (index < 0) { keys.Add(def.Id); prefabs.Add(prefab); }
                else if (index < prefabs.Count) prefabs[index] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray(); library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Megalodon card built: prefab={prefabPath}, source={MegalodonFbxPath}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [InitializeOnLoadMethod]
        private static void AutoBuildMegalodonIfMissing()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || Application.isPlaying) return;
                if (!System.IO.File.Exists(MegalodonFbxPath)) return;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Units/megalodon.prefab");
                var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>("Assets/PirateRoyale/Data/UnitPrefabLibrary.asset");
                int idx = (library != null && library.keys != null) ? System.Array.IndexOf(library.keys, "megalodon") : -1;
                bool inLibrary = idx >= 0 && library.prefabs != null && idx < library.prefabs.Length && library.prefabs[idx] != null;
                if (prefab != null && inLibrary) return;
                BuildMegalodonCard();
            };
        }

        public const string DragonTurtleFbxPath = "Assets/Models/DragonTurtle.fbx";
        private const float DragonTurtleModelYaw = 0f;
        private const float DragonTurtleLength = 1.11f; // 0.6x of 1.85m

        private static bool TryAddDragonTurtleModel(GameObject root)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(DragonTurtleFbxPath);
            if (source == null)
            {
                Debug.LogError($"[PirateRoyale] Could not load Dragon Turtle FBX at '{DragonTurtleFbxPath}'.");
                return false;
            }

            var inst = Object.Instantiate(source);
            inst.name = "BodyPart_DragonTurtle";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var bounds = default(Bounds);
            bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float rawLen = found ? Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.z)) : 1f;
            float scale = DragonTurtleLength / rawLen;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localRotation = Quaternion.Euler(0f, DragonTurtleModelYaw, 0f);
            Vector3 c = found ? bounds.center : Vector3.zero;
            Quaternion yawRot = Quaternion.Euler(0f, DragonTurtleModelYaw, 0f);
            Vector3 rc = yawRot * (c * scale);
            // Seat the turtle so its legs paddle below the waterline and its
            // belly/lower shell rides in the water (floating, not standing on top).
            float sink = found ? bounds.min.y * scale + bounds.size.y * scale * 0.14f + 0.03f : rc.y;
            inst.transform.localPosition = new Vector3(-rc.x, -sink, -rc.z);

            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            ApplyDragonTurtleTextures(inst);

            // Coarse hull collider on root (matches visual shell/head without overlapping children).
            var hull = root.GetComponent<CapsuleCollider>();
            if (hull == null) hull = root.AddComponent<CapsuleCollider>();
            hull.direction = 2;
            hull.isTrigger = false;
            hull.radius = found ? Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * scale * 0.44f, 0.35f, 0.90f) : 0.72f;
            hull.height = found ? Mathf.Max(hull.radius * 2f, rawLen * scale * 0.96f) : DragonTurtleLength;
            hull.center = new Vector3(0f, found ? bounds.size.y * scale * 0.42f : 0.48f, 0f);

            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            var animator = inst.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                animator = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(DragonTurtleFbxPath))
                    if (sub is Avatar avatar) { animator.avatar = avatar; break; }
            }
            if (animator != null)
            {
                var controller = LoadOrCreateDragonTurtleController();
                if (controller != null) animator.runtimeAnimatorController = controller;
            }
            Debug.Log($"[PirateRoyale] DragonTurtle fitted: rawLen={rawLen:F2} scale={scale:F4} yaw={DragonTurtleModelYaw} source={DragonTurtleFbxPath}");
            return true;
        }

        private static void ApplyDragonTurtleTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/DragonTurtle";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "DragonTurtle");
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/DragonTurtle.png");

            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    if (tex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != tex)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        dirty = true;
                    }
                    if (mat.HasProperty("_BaseColor") && mat.GetColor("_BaseColor") != Color.white)
                    {
                        mat.SetColor("_BaseColor", Color.white);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    {
                        mat.SetFloat("_Metallic", 0f);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Smoothness") && Mathf.Abs(mat.GetFloat("_Smoothness") - 0.42f) > 0.01f)
                    {
                        mat.SetFloat("_Smoothness", 0.42f);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindDragonTurtleClip(string suffix, bool secondFallback = false)
        {
            var clips = new List<AnimationClip>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(DragonTurtleFbxPath))
            {
                if (!(asset is AnimationClip clip) || clip.name.Contains("__preview__")) continue;
                if (clip.name.Equals(suffix, System.StringComparison.OrdinalIgnoreCase) ||
                    clip.name.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase)) return clip;
                clips.Add(clip);
            }
            if (clips.Count == 0) return null;
            return clips[Mathf.Clamp(secondFallback ? 1 : 0, 0, clips.Count - 1)];
        }

        private static AnimatorController LoadOrCreateDragonTurtleController()
        {
            string path = $"{PrefabDir}/Units/dragon_turtle.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0)
            {
                bool hasValidSwim = false;
                foreach (var state in existing.layers[0].stateMachine.states)
                {
                    if (state.state.name == "Swim" && state.state.motion != null &&
                        AssetDatabase.GetAssetPath(state.state.motion) == DragonTurtleFbxPath)
                        hasValidSwim = true;
                }
                if (hasValidSwim) return existing;
                AssetDatabase.DeleteAsset(path);
            }

            var swim = FindDragonTurtleClip("Swim");
            var attack = FindDragonTurtleClip("Attack", secondFallback: true);
            if (swim == null) return null;
            swim.wrapMode = WrapMode.Loop;
            if (attack != null) attack.wrapMode = WrapMode.Default;

            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = controller.layers[0].stateMachine;
            var swimState = sm.AddState("Swim");
            swimState.motion = swim;
            sm.defaultState = swimState;
            if (attack != null && attack != swim)
            {
                var attackState = sm.AddState("Attack");
                attackState.motion = attack;
                attackState.speed = 1.2f; // 1.5 s authored fire roar -> 1.25 s (= atkCd)
                controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                var toAttack = swimState.AddTransition(attackState);
                toAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAttack.hasExitTime = false;
                toAttack.duration = 0.05f;
                var toSwim = attackState.AddTransition(swimState);
                toSwim.hasExitTime = true;
                toSwim.exitTime = 0.92f;
                toSwim.duration = 0.12f;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        /// <summary>Imports Assets/Models/DragonTurtle.fbx (normalized rig with
        /// MouthTip bone, Swim loop + fire-breath Attack clips), creates the
        /// textured prefab, controller, coarse hull collider, CardDefinition
        /// asset, BalanceConfig radius, and UnitPrefabLibrary entry.</summary>
        [MenuItem("PirateRoyale/Build Dragon Turtle Card")]
        public static void BuildDragonTurtleCard()
        {
            AssetDatabase.ImportAsset(DragonTurtleFbxPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(DragonTurtleFbxPath) as ModelImporter;
            if (importer != null)
            {
                var defaults = importer.defaultClipAnimations ?? System.Array.Empty<ModelImporterClipAnimation>();
                var sourceClips = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                    ? importer.clipAnimations
                    : defaults;
                var clips = new List<ModelImporterClipAnimation>(sourceClips);
                bool changed = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
                for (int i = 0; i < clips.Count; i++)
                {
                    var clip = clips[i];
                    foreach (var defClip in defaults)
                    {
                        if (defClip.takeName == clip.takeName &&
                            (Mathf.Abs(clip.firstFrame - defClip.firstFrame) > 0.01f ||
                             Mathf.Abs(clip.lastFrame - defClip.lastFrame) > 0.01f))
                        {
                            clip.firstFrame = defClip.firstFrame;
                            clip.lastFrame = defClip.lastFrame;
                            clips[i] = clip;
                            changed = true;
                            break;
                        }
                    }
                    if (clip.name.EndsWith("Swim", System.StringComparison.OrdinalIgnoreCase) && !clip.loopTime)
                    { clip.loopTime = true; clips[i] = clip; changed = true; }
                    if (clip.name.EndsWith("Attack", System.StringComparison.OrdinalIgnoreCase) && clip.loopTime)
                    { clip.loopTime = false; clips[i] = clip; changed = true; }
                }
                if (changed && clips.Count > 0) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("dragon_turtle");
            if (def == null) { Debug.LogError("[PirateRoyale] Missing dragon_turtle CardData."); return; }
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/dragon_turtle.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed; asset.atkCd = def.AtkCd;
            asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow; asset.burn = def.Burn;
            asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius; asset.tentacles = def.Tentacles;
            asset.pull = def.Pull; asset.dualShot = def.DualShot; asset.shellArmor = def.ShellArmor;
            asset.targetsKingGunboats = def.TargetsKingGunboats; asset.mine = def.Mine; asset.muzzleOffset = def.MuzzleOffset;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn; asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.24f, 0.38f, 0.16f);
            EditorUtility.SetDirty(asset);

            var balance = AssetDatabase.LoadAssetAtPath<BalanceConfig>("Assets/PirateRoyale/Data/BalanceConfig.asset");
            if (balance != null && Mathf.Abs(balance.dragonTurtleCollisionRadius - 55f) > 0.01f)
            {
                balance.dragonTurtleCollisionRadius = 55f;
                EditorUtility.SetDirty(balance);
            }

            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>("Assets/PirateRoyale/Data/UnitPrefabLibrary.asset");
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int index = keys.IndexOf(def.Id);
                if (index < 0) { keys.Add(def.Id); prefabs.Add(prefab); }
                else if (index < prefabs.Count) prefabs[index] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray(); library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Dragon Turtle card built: prefab={prefabPath}, source={DragonTurtleFbxPath}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [InitializeOnLoadMethod]
        private static void AutoBuildDragonTurtleIfMissing()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || Application.isPlaying) return;
                if (!System.IO.File.Exists(DragonTurtleFbxPath)) return;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Units/dragon_turtle.prefab");
                var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>("Assets/PirateRoyale/Data/UnitPrefabLibrary.asset");
                int idx = (library != null && library.keys != null) ? System.Array.IndexOf(library.keys, "dragon_turtle") : -1;
                bool inLibrary = idx >= 0 && library.prefabs != null && idx < library.prefabs.Length && library.prefabs[idx] != null;
                if (prefab != null && inLibrary) return;
                BuildDragonTurtleCard();
            };
        }

        public const string GiantTurtleFbxPath = "Assets/Models/GiantTurtle.fbx";
        // Yaw applied to the FBX model child so the turtle faces +Z (UnitView
        // forward). Rechecked against the bounds log / PlayMode heading assert.
        private const float GiantTurtleModelYaw = 0f;
        private const float GiantTurtleLength = 1.7f;

        private static bool TryAddGiantTurtleModel(GameObject root)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(GiantTurtleFbxPath);
            if (source == null)
            {
                Debug.LogError($"[PirateRoyale] Could not load Giant Turtle FBX at '{GiantTurtleFbxPath}'.");
                return false;
            }
            var inst = Object.Instantiate(source);
            inst.name = "BodyPart_GiantTurtle";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var bounds = default(Bounds);
            bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float rawLen = found ? Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.z)) : 1f;
            float scale = GiantTurtleLength / rawLen;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localRotation = Quaternion.Euler(0f, GiantTurtleModelYaw, 0f);
            Vector3 c = found ? bounds.center : Vector3.zero;
            float minY = found ? bounds.min.y : 0f;
            float sizeY = found ? bounds.size.y : 1f;
            Quaternion yawRot = Quaternion.Euler(0f, GiantTurtleModelYaw, 0f);
            Vector3 rc = yawRot * (c * scale);
            // Legs/belly submerged: lowest ~30% of the model sits below the
            // waterline root (buoyancy owns fine Y in View).
            inst.transform.localPosition = new Vector3(-rc.x, -minY * scale - sizeY * scale * 0.30f, -rc.z);

            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            ApplyGiantTurtleTextures(inst);

            var hull = root.GetComponent<CapsuleCollider>();
            if (hull == null) hull = root.AddComponent<CapsuleCollider>();
            hull.direction = 2;
            hull.isTrigger = false;
            hull.radius = found ? Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * scale * 0.44f, 0.35f, 0.90f) : 0.72f;
            hull.height = found ? Mathf.Max(hull.radius * 2f, rawLen * scale * 0.96f) : GiantTurtleLength;
            hull.center = new Vector3(0f, sizeY * scale * 0.42f, 0f);

            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            var animator = inst.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                animator = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(GiantTurtleFbxPath))
                    if (sub is Avatar avatar) { animator.avatar = avatar; break; }
            }
            if (animator != null)
            {
                var controller = LoadOrCreateGiantTurtleController();
                if (controller != null) animator.runtimeAnimatorController = controller;
            }
            Debug.Log($"[PirateRoyale] GiantTurtle fitted: rawLen={rawLen:F2} boundsSize={bounds.size} center={bounds.center} scale={scale:F4} yaw={GiantTurtleModelYaw} source={GiantTurtleFbxPath}");
            return true;
        }

        private static void ApplyGiantTurtleTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/GiantTurtle";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "GiantTurtle");
            var bodyTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/GiantTurtle_Body.png");
            var shellTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/GiantTurtle_Shell.png");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    var tex = src.name.ToLowerInvariant().Contains("shell") ? shellTex : bodyTex;
                    bool dirty = false;
                    if (tex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != tex)
                    { mat.SetTexture("_BaseMap", tex); dirty = true; }
                    if (mat.HasProperty("_BaseColor") && mat.GetColor("_BaseColor") != Color.white)
                    { mat.SetColor("_BaseColor", Color.white); dirty = true; }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    { mat.SetFloat("_Metallic", 0f); dirty = true; }
                    if (mat.HasProperty("_Smoothness") && Mathf.Abs(mat.GetFloat("_Smoothness") - 0.45f) > 0.01f)
                    { mat.SetFloat("_Smoothness", 0.45f); dirty = true; }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindGiantTurtleClip(string want)
        {
            AnimationClip fallback = null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(GiantTurtleFbxPath))
            {
                if (!(asset is AnimationClip clip) || clip.name.Contains("__preview__")) continue;
                string n = clip.name;
                string shortName = n.Contains("|") ? n.Substring(n.LastIndexOf('|') + 1) : n;
                if (string.Equals(shortName, want, System.StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(n, want, System.StringComparison.OrdinalIgnoreCase)) return clip;
                if (fallback == null && shortName.EndsWith(want, System.StringComparison.OrdinalIgnoreCase) &&
                    !shortName.ToLowerInvariant().Contains("01"))
                    fallback = clip;
            }
            if (fallback != null) return fallback;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(GiantTurtleFbxPath))
            {
                if (!(asset is AnimationClip clip) || clip.name.Contains("__preview__")) continue;
                string n = clip.name;
                string shortName = n.Contains("|") ? n.Substring(n.LastIndexOf('|') + 1) : n;
                if (shortName.EndsWith(want, System.StringComparison.OrdinalIgnoreCase)) return clip;
            }
            return null;
        }

        private static AnimatorController LoadOrCreateGiantTurtleController()
        {
            string path = $"{PrefabDir}/Units/giant_turtle.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0)
            {
                bool locomotionOk = false;
                foreach (var state in existing.layers[0].stateMachine.states)
                {
                    if ((state.state.name == "Idle" || state.state.name == "Walk") && state.state.motion != null &&
                        AssetDatabase.GetAssetPath(state.state.motion) == GiantTurtleFbxPath)
                        locomotionOk = true;
                }
                if (locomotionOk) return existing;
                AssetDatabase.DeleteAsset(path);
            }
            var idle = FindGiantTurtleClip("Idle");
            var walk = FindGiantTurtleClip("Walk");
            var attack = FindGiantTurtleClip("Attack");
            if (idle == null && walk == null) return null;
            if (idle != null) { idle.wrapMode = WrapMode.Loop; EditorUtility.SetDirty(idle); }
            if (walk != null) { walk.wrapMode = WrapMode.Loop; EditorUtility.SetDirty(walk); }
            if (attack != null) { attack.wrapMode = WrapMode.Default; EditorUtility.SetDirty(attack); }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Moving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            var sm = controller.layers[0].stateMachine;
            var idleState = sm.AddState("Idle");
            idleState.motion = idle != null ? idle : walk;
            sm.defaultState = idleState;
            AnimatorState walkState = idleState;
            if (walk != null && walk != idle)
            {
                walkState = sm.AddState("Walk");
                walkState.motion = walk;
                var toWalk = idleState.AddTransition(walkState);
                toWalk.AddCondition(AnimatorConditionMode.If, 0f, "Moving");
                toWalk.hasExitTime = false; toWalk.duration = 0.12f;
                var toIdle = walkState.AddTransition(idleState);
                toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Moving");
                toIdle.hasExitTime = false; toIdle.duration = 0.12f;
            }
            if (attack != null)
            {
                var attackState = sm.AddState("Attack");
                attackState.motion = attack;
                attackState.speed = 1.6f;
                foreach (var from in new[] { idleState, walkState })
                {
                    if (from == attackState) continue;
                    var toAtk = from.AddTransition(attackState);
                    toAtk.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                    toAtk.hasExitTime = false; toAtk.duration = 0.05f;
                }
                var toIdle2 = attackState.AddTransition(idleState);
                toIdle2.hasExitTime = true; toIdle2.exitTime = 0.92f; toIdle2.duration = 0.12f;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        /// <summary>Imports Assets/Models/GiantTurtle.fbx (fantasy turtle pack:
        /// Idle/Walk/Attack clips, Body/Shell diffuse textures), creates the
        /// textured prefab, controller, coarse hull collider, CardDefinition
        /// asset, and UnitPrefabLibrary entry. Sim targeting is
        /// TargetsKingGunboats (like Bomber Parrots): gunboats, then King.</summary>
        [MenuItem("PirateRoyale/Build Giant Turtle Card")]
        public static void BuildGiantTurtleCard()
        {
            AssetDatabase.ImportAsset(GiantTurtleFbxPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(GiantTurtleFbxPath) as ModelImporter;
            if (importer != null)
            {
                var src = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                    ? importer.clipAnimations : importer.defaultClipAnimations;
                if (src != null && src.Length > 0)
                {
                    var clips = new List<ModelImporterClipAnimation>(src);
                    bool changed = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
                    for (int i = 0; i < clips.Count; i++)
                    {
                        var clip = clips[i];
                        string n = clip.name ?? "";
                        if ((n.EndsWith("Walk", System.StringComparison.OrdinalIgnoreCase) ||
                             n.EndsWith("Idle", System.StringComparison.OrdinalIgnoreCase)) && !clip.loopTime)
                        { clip.loopTime = true; clips[i] = clip; changed = true; }
                        if (n.EndsWith("Attack", System.StringComparison.OrdinalIgnoreCase) && clip.loopTime)
                        { clip.loopTime = false; clips[i] = clip; changed = true; }
                    }
                    if (changed) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
                }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("giant_turtle");
            if (def == null) { Debug.LogError("[PirateRoyale] Missing giant_turtle CardData."); return; }
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/giant_turtle.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed; asset.atkCd = def.AtkCd;
            asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow; asset.burn = def.Burn;
            asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius; asset.tentacles = def.Tentacles;
            asset.pull = def.Pull; asset.dualShot = def.DualShot; asset.shellArmor = def.ShellArmor;
            asset.targetsKingGunboats = def.TargetsKingGunboats; asset.mine = def.Mine; asset.muzzleOffset = def.MuzzleOffset;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn; asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.20f, 0.38f, 0.30f);
            EditorUtility.SetDirty(asset);

            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>("Assets/PirateRoyale/Data/UnitPrefabLibrary.asset");
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int index = keys.IndexOf(def.Id);
                if (index < 0) { keys.Add(def.Id); prefabs.Add(prefab); }
                else if (index < prefabs.Count) prefabs[index] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray(); library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Giant Turtle card built: prefab={prefabPath}, source={GiantTurtleFbxPath}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [InitializeOnLoadMethod]
        private static void AutoBuildGiantTurtleIfMissing()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || Application.isPlaying) return;
                if (!System.IO.File.Exists(GiantTurtleFbxPath)) return;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Units/giant_turtle.prefab");
                var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>("Assets/PirateRoyale/Data/UnitPrefabLibrary.asset");
                int idx = (library != null && library.keys != null) ? System.Array.IndexOf(library.keys, "giant_turtle") : -1;
                bool inLibrary = idx >= 0 && library.prefabs != null && idx < library.prefabs.Length && library.prefabs[idx] != null;
                if (prefab != null && inLibrary) return;
                BuildGiantTurtleCard();
            };
        }

        public const string DolphinRiderFbxPath = "Assets/Models/DolphinRider.fbx";
        // Dolphin faces +X in Blender; rotating +90 deg around Y maps +X to
        // +Z (UnitView forward), verified by PlayMode heading dot check.
        private const float DolphinRiderModelYaw = 90f;
        private const float DolphinRiderLength = 1.65f;

        private static bool TryAddDolphinRiderModel(GameObject root)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(DolphinRiderFbxPath);
            if (fbx == null) return false;
            var inst = Object.Instantiate(fbx);
            inst.name = "BodyPart_DolphinRider";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            // Fit head-to-tail length of the dolphin (max horizontal axis
            // before yaw) to troop scale, centre horizontally on root, and
            // seat the belly at the waterline (dorsal fin + rider above).
            var bounds = default(Bounds); bool found = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            float rawLen = found ? Mathf.Max(0.01f, Mathf.Max(bounds.size.x, bounds.size.z)) : 1f;
            float s = DolphinRiderLength / rawLen;
            inst.transform.localScale = Vector3.one * s;
            inst.transform.localRotation = Quaternion.Euler(0f, DolphinRiderModelYaw, 0f);
            Vector3 c = found ? bounds.center : Vector3.zero;
            Quaternion yawRot = Quaternion.Euler(0f, DolphinRiderModelYaw, 0f);
            Vector3 rc = yawRot * (c * s);
            inst.transform.localPosition = new Vector3(-rc.x, -0.05f - rc.y + bounds.size.y * s * 0.14f, -rc.z);
            foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);
            ApplyDolphinRiderTextures(inst);
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var anim = inst.GetComponentInChildren<Animator>(true);
            if (anim == null)
            {
                anim = inst.AddComponent<Animator>();
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(DolphinRiderFbxPath))
                {
                    if (sub is Avatar av) { anim.avatar = av; break; }
                }
            }
            if (anim != null)
            {
                var ctrl = LoadOrCreateDolphinRiderController();
                if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            }
            Debug.Log($"[PirateRoyale] DolphinRider fitted: rawLen={rawLen:F2} scale={s:F4} centre={c} yaw={DolphinRiderModelYaw}");
            return true;
        }

        private static void ApplyDolphinRiderTextures(GameObject inst)
        {
            string matDir = "Assets/PirateRoyale/Materials/DolphinRider";
            if (!AssetDatabase.IsValidFolder(matDir))
                AssetDatabase.CreateFolder("Assets/PirateRoyale/Materials", "DolphinRider");
            var dolphinTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/DolphinRider_Dolphin.png");
            var riderTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Models/Textures/DolphinRider_Rider.png");
            foreach (var rend in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null) continue;
                    string matPath = $"{matDir}/{src.name}.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(src) { name = src.name };
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    bool dirty = false;
                    bool isDolphin = rend.name.Contains("Dolphin") || src.name.Contains("Dolphin");
                    var tex = isDolphin ? dolphinTex : riderTex;
                    if (tex != null && mat.HasProperty("_BaseMap") && mat.GetTexture("_BaseMap") != tex)
                    {
                        mat.SetTexture("_BaseMap", tex);
                        dirty = true;
                    }
                    if (mat.HasProperty("_Metallic") && mat.GetFloat("_Metallic") != 0f)
                    {
                        mat.SetFloat("_Metallic", 0f);
                        dirty = true;
                    }
                    float wantSmooth = isDolphin ? 0.55f : 0.30f;
                    if (mat.HasProperty("_Smoothness") && Mathf.Abs(mat.GetFloat("_Smoothness") - wantSmooth) > 0.01f)
                    {
                        mat.SetFloat("_Smoothness", wantSmooth);
                        dirty = true;
                    }
                    if (dirty) EditorUtility.SetDirty(mat);
                    if (mats[i] != mat) { mats[i] = mat; changed = true; }
                }
                if (changed) rend.sharedMaterials = mats;
            }
        }

        private static AnimationClip FindDolphinRiderClip(string suffix)
        {
            AnimationClip fallback = null;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(DolphinRiderFbxPath))
            {
                if (a is AnimationClip clip)
                {
                    if (clip.name == suffix) return clip;
                    if (fallback == null && clip.name.EndsWith(suffix) &&
                        !clip.name.Contains("__preview__"))
                        fallback = clip;
                }
            }
            return fallback;
        }

        private static AnimatorController LoadOrCreateDolphinRiderController()
        {
            string path = $"{PrefabDir}/Units/dolphin_rider.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null && existing.layers.Length > 0 &&
                existing.layers[0].stateMachine.states.Length > 0)
            {
                bool swimOk = false;
                foreach (var st in existing.layers[0].stateMachine.states)
                    if (st.state.name == "Swim" && st.state.motion != null) swimOk = true;
                if (swimOk) return existing;
            }
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var swimClip = FindDolphinRiderClip("Swim");
            var atkClip = FindDolphinRiderClip("Attack");
            if (swimClip == null) return null;
            swimClip.wrapMode = WrapMode.Loop;
            EditorUtility.SetDirty(swimClip);
            if (atkClip != null)
            {
                atkClip.wrapMode = WrapMode.Default;
                EditorUtility.SetDirty(atkClip);
            }
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var swimState = sm.AddState("Swim");
            swimState.motion = swimClip;
            sm.defaultState = swimState;
            if (atkClip != null)
            {
                var atkState = sm.AddState("Attack");
                atkState.motion = atkClip;
                atkState.speed = 1.15f; // 1.17 s authored face-ram -> ~1.02 s (= atk cd)
                ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                var toAtk = swimState.AddTransition(atkState);
                toAtk.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toAtk.hasExitTime = false;
                toAtk.duration = 0.05f;
                var toSwim = atkState.AddTransition(swimState);
                toSwim.hasExitTime = true;
                toSwim.exitTime = 0.92f;
                toSwim.duration = 0.12f;
            }
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        /// <summary>Menu PirateRoyale/Build Dolphin Rider Card — imports
        /// DolphinRider FBX (Swim clip loops, Attack one-shot face-ram),
        /// builds the dolphin_rider prefab, writes the CardDefinition asset
        /// and registers it in UnitPrefabLibrary. Idempotent.</summary>
        [MenuItem("PirateRoyale/Build Dolphin Rider Card")]
        public static void BuildDolphinRiderCard()
        {
            AssetDatabase.ImportAsset(DolphinRiderFbxPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(DolphinRiderFbxPath) as ModelImporter;
            if (importer != null)
            {
                var clips = new List<ModelImporterClipAnimation>(importer.clipAnimations);
                if (clips.Count == 0 && importer.defaultClipAnimations.Length > 0)
                    clips.AddRange(importer.defaultClipAnimations);
                bool changed = false;
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i];
                    if (c.name.EndsWith("Swim") && !c.loopTime) { c.loopTime = true; clips[i] = c; changed = true; }
                    if (c.name.EndsWith("Attack") && c.loopTime) { c.loopTime = false; clips[i] = c; changed = true; }
                }
                if (changed) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            var def = CardDatabase.Get("dolphin_rider");
            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/dolphin_rider.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.mine = def.Mine; asset.muzzleOffset = def.MuzzleOffset;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.28f, 0.45f, 0.65f);
            EditorUtility.SetDirty(asset);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("dolphin_rider");
                if (idx < 0) { keys.Add("dolphin_rider"); prefabs.Add(prefab); }
                else if (idx < prefabs.Count) prefabs[idx] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Dolphin Rider card built: prefab={prefabPath}, card asset={cardPath}, controller=(dolphin_rider.controller).");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Build Bomber Parrots Card — creates the
        /// CardDefinition asset, ensures Fly clip loops on the BomberParrot FBX
        /// importer, builds the bomber_parrots prefab from the optimized FBX
        /// model (see TryAddBomberParrotModel) and registers it in the
        /// UnitPrefabLibrary. Idempotent.</summary>
        [MenuItem("PirateRoyale/Build Bomber Parrots Card")]
        public static void BuildBomberParrotsCard()
        {
            var def = CardDatabase.Get("bomber_parrots");

            // Force the FBX import to finish synchronously so its clips exist
            // when the controller/prefab are built below.
            AssetDatabase.ImportAsset(BomberParrotFbxPath, ImportAssetOptions.ForceSynchronousImport);

            // Fly clip must loop in the importer.
            var importer = AssetImporter.GetAtPath(BomberParrotFbxPath) as ModelImporter;
            if (importer != null)
            {
                var clips = new List<ModelImporterClipAnimation>(importer.clipAnimations);
                bool changed = false;
                for (int i = 0; i < clips.Count; i++)
                {
                    var c = clips[i];
                    if (c.name.EndsWith("Fly") && !c.loopTime) { c.loopTime = true; clips[i] = c; changed = true; }
                    if (c.name.EndsWith("Attack") && c.loopTime) { c.loopTime = false; clips[i] = c; changed = true; }
                }
                if (changed) { importer.clipAnimations = clips.ToArray(); importer.SaveAndReimport(); }
            }

            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));

            string prefabPath = BuildUnitPrefab(def, ring, font);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            string cardPath = "Assets/PirateRoyale/Data/Cards/bomber_parrots.asset";
            var asset = AssetDatabase.LoadAssetAtPath<CardDefinition>(cardPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardDefinition>();
                AssetDatabase.CreateAsset(asset, cardPath);
            }
            asset.cardId = def.Id; asset.cardName = def.Name; asset.shortLabel = def.ShortLabel;
            asset.cost = def.Cost; asset.terrain = def.Terrain; asset.role = def.Role; asset.count = def.Count;
            asset.hp = def.Hp; asset.dmg = def.Dmg; asset.range = def.Range; asset.speed = def.Speed;
            asset.atkCd = def.AtkCd; asset.proj = def.Proj; asset.splash = def.Splash; asset.slow = def.Slow;
            asset.burn = def.Burn; asset.stun = def.Stun; asset.kb = def.Kb; asset.radius = def.Radius;
            asset.tentacles = def.Tentacles; asset.pull = def.Pull; asset.dualShot = def.DualShot;
            asset.shellArmor = def.ShellArmor; asset.targetsKingGunboats = def.TargetsKingGunboats;
            asset.healAura = def.HealAura; asset.lifeT = def.LifeT; asset.deathSpawn = def.DeathSpawn;
            asset.visualScale = def.VisualScale;
            asset.bodyColor = new Color(0.85f, 0.12f, 0.1f);
            EditorUtility.SetDirty(asset);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && prefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("bomber_parrots");
                if (idx < 0) { keys.Add("bomber_parrots"); prefabs.Add(prefab); }
                else if (idx < prefabs.Count) prefabs[idx] = prefab;
                else prefabs.Add(prefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Bomber Parrots card built: prefab={prefabPath}, card asset={cardPath}, controller=(bomber_parrots.controller).");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static string BuildArenaShipPrefab(string key, bool king, Mesh ringMesh, TMP_FontAsset font)
        {
            var root = NewUnitRoot(key, 1.2f, 1.8f, king ? 0.75f : 0.6f, ringMesh);
            var tint = Mat("unit_tint");
            var gold = Mat("gold");
            Part(root.transform, "FixedPart_Hull", PrimitiveType.Cube, new Vector3(0, 0.26f, 0), new Vector3(king ? 0.7f : 0.55f, 0.36f, king ? 1.5f : 1.2f), Mat("wood"));
            ConePart(root.transform, "FixedPart_Bow", new Vector3(0, 0.28f, king ? 0.92f : 0.74f), new Vector3(0.5f, 0.45f, 0.5f), Mat("wood"), new Vector3(90f, 0, 0));
            Part(root.transform, "FixedPart_Trim", PrimitiveType.Cube, new Vector3(0, 0.46f, 0.05f), new Vector3(king ? 0.74f : 0.59f, 0.06f, king ? 1.4f : 1.1f), Mat("gold"));
            Part(root.transform, "FixedPart_Mast", PrimitiveType.Cylinder, new Vector3(0, 1.0f, -0.1f), new Vector3(0.07f, 1.1f, 0.07f), Mat("trunk"));
            Part(root.transform, "BodyPart_Sail", PrimitiveType.Cube, new Vector3(0, 1.1f, -0.05f), new Vector3(0.65f, 0.75f, 0.03f), tint);
            AddSkullEmblem(root.transform, 0f, 1.1f, -0.03f, king ? 1.5f : 1.2f);
            Part(root.transform, "FixedPart_TurretL", PrimitiveType.Sphere, new Vector3(king ? -0.42f : -0.33f, 0.32f, 0.25f), Vector3.one * 0.18f, Mat("iron"));
            Part(root.transform, "FixedPart_TurretR", PrimitiveType.Sphere, new Vector3(king ? 0.42f : 0.33f, 0.32f, 0.25f), Vector3.one * 0.18f, Mat("iron"));
            Part(root.transform, "FixedPart_BowCannon", PrimitiveType.Cylinder, new Vector3(0, 0.42f, 0.55f), new Vector3(0.14f, 0.4f, 0.14f), Mat("iron"), new Vector3(90f, 0, 0));
            if (king)
            {
                // captain figure behind the sail (team-tinted like the reference king ships)
                Part(root.transform, "BodyPart_Captain", PrimitiveType.Capsule, new Vector3(0, 0.78f, -0.38f), new Vector3(0.34f, 0.42f, 0.3f), tint);
                Part(root.transform, "BodyPart_CaptainHead", PrimitiveType.Sphere, new Vector3(0, 1.18f, -0.38f), Vector3.one * 0.24f, tint);
                Part(root.transform, "FixedPart_CaptainHat", PrimitiveType.Cylinder, new Vector3(0, 1.34f, -0.38f), new Vector3(0.34f, 0.08f, 0.34f), Mat("iron"));
                Part(root.transform, "FixedPart_CrownBase", PrimitiveType.Cylinder, new Vector3(0, 1.62f, -0.1f), new Vector3(0.34f, 0.12f, 0.34f), gold);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI / 2f + 0.4f;
                    ConePart(root.transform, "FixedPart_CrownPoint" + i, new Vector3(Mathf.Cos(a) * 0.13f, 1.78f, -0.1f + Mathf.Sin(a) * 0.13f), new Vector3(0.08f, 0.18f, 0.08f), gold);
                }
            }
            else
            {
                Part(root.transform, "FixedPart_AnchorBar", PrimitiveType.Cube, new Vector3(0, 1.6f, -0.1f), new Vector3(0.4f, 0.07f, 0.07f), gold);
                Part(root.transform, "FixedPart_AnchorPost", PrimitiveType.Cube, new Vector3(0, 1.82f, -0.1f), new Vector3(0.07f, 0.5f, 0.07f), gold);
            }
            AddBarAndLabel(root, king ? 2.25f : 2.15f, font, king ? 0.85f : 0.7f);
            SavePrefab(root, key);
            return $"{PrefabDir}/Units/{key}.prefab";
        }

        /// <summary>Small open gunboat used beside the king when sideboats are on.
        /// Fallback visual only — when BattleController.player/enemySideboatTemplate
        /// is assigned (Blue/Red gunboat prefabs), that model is used instead.</summary>
        public static string BuildSideboatPrefab(string key, Mesh ringMesh, TMP_FontAsset font)
        {
            var root = NewUnitRoot(key, 0.65f, 1.05f, 0.42f, ringMesh);
            var tint = Mat("unit_tint");
            Part(root.transform, "FixedPart_Hull", PrimitiveType.Cube, new Vector3(0, 0.18f, 0), new Vector3(0.42f, 0.24f, 0.95f), Mat("wood"));
            ConePart(root.transform, "FixedPart_Bow", new Vector3(0, 0.19f, 0.62f), new Vector3(0.34f, 0.3f, 0.34f), Mat("wood"), new Vector3(90f, 0, 0));
            Part(root.transform, "FixedPart_Trim", PrimitiveType.Cube, new Vector3(0, 0.31f, 0.02f), new Vector3(0.46f, 0.05f, 0.9f), Mat("gold"));
            Part(root.transform, "FixedPart_Gun", PrimitiveType.Sphere, new Vector3(0, 0.3f, 0.18f), Vector3.one * 0.16f, Mat("iron"));
            Part(root.transform, "FixedPart_BowCannon", PrimitiveType.Cylinder, new Vector3(0, 0.33f, 0.42f), new Vector3(0.1f, 0.34f, 0.1f), Mat("iron"), new Vector3(90f, 0, 0));
            Part(root.transform, "FixedPart_Mast", PrimitiveType.Cylinder, new Vector3(0, 0.62f, -0.28f), new Vector3(0.05f, 0.65f, 0.05f), Mat("trunk"));
            Part(root.transform, "BodyPart_Sail", PrimitiveType.Cube, new Vector3(0, 0.68f, -0.24f), new Vector3(0.42f, 0.45f, 0.03f), tint);
            Part(root.transform, "BodyPart_Gunner", PrimitiveType.Sphere, new Vector3(0, 0.36f, -0.18f), Vector3.one * 0.15f, tint);
            AddBarAndLabel(root, 1.45f, font, 0.55f);
            SavePrefab(root, key);
            return $"{PrefabDir}/Units/{key}.prefab";
        }

        /// <summary>Menu PirateRoyale/Build Sideboat Option — builds the fallback
        /// sideboat prefab, registers it in the UnitPrefabLibrary, enables
        /// BalanceConfig.useSideboatsAsFlanks, and assigns the Blue/Red gunboat
        /// prefabs (Assets/Models/BlueGunboat.prefab / RedGunboat.prefab, if
        /// present) to BattleController's sideboat template slots in Main.unity.</summary>
        [MenuItem("PirateRoyale/Build Sideboat Option")]
        public static void BuildSideboatOption()
        {
            BuildMaterials();
            var ring = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
            if (ring == null) ring = BuildRingMesh();
            TMP_FontAsset font = null;
            var fontGuids = AssetDatabase.FindAssets("t:TMP_FontAsset");
            if (fontGuids.Length > 0)
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuids[0]));
            string prefabPath = BuildSideboatPrefab("sideboat", ring, font);
            var sideboatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            var libraryPath = "Assets/PirateRoyale/Data/UnitPrefabLibrary.asset";
            var library = AssetDatabase.LoadAssetAtPath<UnitPrefabLibrary>(libraryPath);
            if (library != null && sideboatPrefab != null)
            {
                var keys = new List<string>(library.keys ?? System.Array.Empty<string>());
                var prefabs = new List<GameObject>(library.prefabs ?? System.Array.Empty<GameObject>());
                int idx = keys.IndexOf("sideboat");
                if (idx < 0) { keys.Add("sideboat"); prefabs.Add(sideboatPrefab); }
                else if (idx < prefabs.Count) prefabs[idx] = sideboatPrefab;
                else prefabs.Add(sideboatPrefab);
                library.keys = keys.ToArray();
                library.prefabs = prefabs.ToArray();
                EditorUtility.SetDirty(library);
            }

            var balancePath = "Assets/PirateRoyale/Data/BalanceConfig.asset";
            var balance = AssetDatabase.LoadAssetAtPath<BalanceConfig>(balancePath);
            if (balance == null && !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(balancePath)))
            {
                // Existing asset has a broken m_Script ref and loads as null:
                // recreate it (builder rewires BattleController.BalanceConfigAsset below).
                AssetDatabase.DeleteAsset(balancePath);
                balance = ScriptableObject.CreateInstance<BalanceConfig>();
                AssetDatabase.CreateAsset(balance, balancePath);
            }
            if (balance != null)
            {
                balance.useSideboatsAsFlanks = true;
                balance.playerSideboatHp = 1100f; balance.playerSideboatDmg = 80f; balance.playerSideboatRange = 200f; balance.playerSideboatCd = 1.25f;
                balance.enemySideboatHp = 1100f; balance.enemySideboatDmg = 75f; balance.enemySideboatRange = 200f; balance.enemySideboatCd = 1.3f;
                balance.sideboatOffsetX = 215f; balance.sideboatForwardOffset = 15f;
                EditorUtility.SetDirty(balance);
            }

            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PirateRoyale/Scenes/Main.unity");
            var bc = Object.FindObjectOfType<BattleController>();
            if (bc != null)
            {
                var blue = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/BlueGunboat.prefab");
                var red = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/RedGunboat.prefab");
                bc.playerSideboatTemplate = blue != null ? blue : sideboatPrefab;
                bc.enemySideboatTemplate = red != null ? red : sideboatPrefab;
                bc.sideboatAutoFitToKing = true;
                bc.sideboatLengthRatioToKing = 0.55f;
                bc.sideboatScale = 1f;
                if (balance != null) bc.BalanceConfigAsset = balance;
                EditorUtility.SetDirty(bc);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                Debug.Log($"[PirateRoyale] Sideboat option built: sideboat prefab={prefabPath}, player template={(blue != null ? blue.name : "(built-in sideboat prefab)")}, enemy template={(red != null ? red.name : "(built-in sideboat prefab)")}.");
            }
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static GameObject DecorRoot(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            return go;
        }

        private static void DecorTreeEditable(Transform parent, string name, float x, float z, float s, System.Random rng)
        {
            var root = DecorRoot(parent, name, new Vector3(x, 0f, z));
            float jx = (float)(rng.NextDouble() - 0.5) * 0.3f;
            Part(root.transform, "Trunk", PrimitiveType.Cylinder, new Vector3(jx, 0.32f * s, 0f), new Vector3(0.09f * s, 0.65f * s, 0.09f * s), Mat("trunk"));
            Part(root.transform, "Canopy", PrimitiveType.Sphere, new Vector3(jx, 0.85f * s, 0f), new Vector3(0.75f * s, 0.65f * s, 0.75f * s), Mat("leaf"));
            Part(root.transform, "CanopyDarkL", PrimitiveType.Sphere, new Vector3(jx - 0.26f * s, 0.7f * s, -0.12f * s), new Vector3(0.48f * s, 0.4f * s, 0.48f * s), Mat("leaf_dark"));
            Part(root.transform, "CanopyDarkR", PrimitiveType.Sphere, new Vector3(jx + 0.28f * s, 0.68f * s, 0.15f * s), new Vector3(0.5f * s, 0.42f * s, 0.5f * s), Mat("leaf_dark"));
        }

        private static void DecorBushEditable(Transform parent, string name, float x, float z, float s, System.Random rng)
        {
            var root = DecorRoot(parent, name, new Vector3(x, 0f, z));
            for (int i = 0; i < 3; i++)
            {
                float bx = (float)(rng.NextDouble() - 0.5f) * 0.5f * s;
                float bz = (float)(rng.NextDouble() - 0.5f) * 0.5f * s;
                float bs = (0.4f + (float)rng.NextDouble() * 0.25f) * s;
                Part(root.transform, "Bush" + i, PrimitiveType.Sphere, new Vector3(bx, bs * 0.35f, bz), new Vector3(bs, bs * 0.65f, bs), i == 1 ? Mat("leaf_dark") : Mat("leaf"));
            }
        }

        /// <summary>Menu PirateRoyale/Build Editable Side Decor — bakes the side
        /// mountains/trees/bushes/rocks (normally generated procedurally by
        /// ArenaView.DecorateSides) into Main.unity as editable scene objects
        /// under Arena/SideDecor with the same seeded layout, and sets
        /// ArenaView.generateSideDecor = false so runtime generation stops.
        /// Re-running regenerates the group (edits made to it are replaced).</summary>
        [MenuItem("PirateRoyale/Build Editable Side Decor")]
        public static void BuildEditableSideDecor()
        {
            BuildMaterials();
            GetOrCreateMat("snow", new Color(0.95f, 0.97f, 1f));
            GetOrCreateMat("leaf_dark", new Color(0.1f, 0.4f, 0.2f));

            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PirateRoyale/Scenes/Main.unity");
            var arena = Object.FindObjectOfType<ArenaView>();
            if (arena == null)
            {
                Debug.LogError("[PirateRoyale] Build Editable Side Decor: no ArenaView in Main.unity.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var existing = arena.transform.Find("SideDecor");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);
            var group = DecorRoot(arena.transform, "SideDecor", Vector3.zero);

            var rng = new System.Random(20261222);
            int mountains = 0, trees = 0;
            for (int s = -1; s <= 1; s += 2)
            {
                string side = s < 0 ? "L" : "R";
                int idx = 0;
                for (float z = -7f; z <= 7f; z += 1.35f, idx++)
                {
                    float zz = z + (float)(rng.NextDouble() - 0.5f) * 0.5f;
                    float xx = s * (4.85f + (float)rng.NextDouble() * 0.5f);
                    int kind = (idx + (s > 0 ? 1 : 0)) % 3;
                    if (kind == 0)
                    {
                        float mw = 1.7f + (float)rng.NextDouble() * 0.9f;
                        float mh = 1.5f + (float)rng.NextDouble() * 1.2f;
                        var root = DecorRoot(group.transform, $"Mountain{side}{idx}", new Vector3(xx, 0f, zz));
                        ConePart(root.transform, "Peak", new Vector3(0f, mh * 0.38f, 0f), new Vector3(mw, mh, mw), idx % 2 == 0 ? Mat("rock") : Mat("rock_dark"), new Vector3(0f, (float)rng.NextDouble() * 180f, 0f));
                        float capH = mh * 0.36f;
                        ConePart(root.transform, "SnowCap", new Vector3(0f, mh * 0.38f + mh * 0.5f - capH * 0.5f + 0.02f, 0f), new Vector3(mw * 0.42f, capH, mw * 0.42f), Mat("snow"), new Vector3(0f, (float)rng.NextDouble() * 180f, 0f));
                        DecorBushEditable(group.transform, $"Bush{side}{idx}a", xx - s * 0.7f, zz + 0.5f, 0.9f, rng);
                        mountains++;
                    }
                    else if (kind == 1)
                    {
                        DecorTreeEditable(group.transform, $"Tree{side}{idx}a", xx, zz, 1.15f, rng);
                        DecorTreeEditable(group.transform, $"Tree{side}{idx}b", xx - s * 0.55f, zz + 0.65f, 0.85f, rng);
                        DecorBushEditable(group.transform, $"Bush{side}{idx}", xx + s * 0.4f, zz - 0.5f, 1f, rng);
                        trees += 2;
                    }
                    else
                    {
                        DecorBushEditable(group.transform, $"Bush{side}{idx}a", xx, zz, 1.2f, rng);
                        DecorBushEditable(group.transform, $"Bush{side}{idx}b", xx - s * 0.6f, zz + 0.55f, 0.9f, rng);
                        float rs = 0.5f + (float)rng.NextDouble() * 0.35f;
                        var rockRoot = DecorRoot(group.transform, $"Rock{side}{idx}", new Vector3(xx + s * 0.35f, 0f, zz - 0.45f));
                        Part(rockRoot.transform, "Rock", PrimitiveType.Sphere, new Vector3(0f, rs * 0.3f, 0f), new Vector3(rs * 1.3f, rs * 0.75f, rs * 1.2f), Mat("rock_dark"));
                    }
                }
            }

            arena.generateSideDecor = false;
            EditorUtility.SetDirty(arena);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Editable side decor built: {mountains} mountains, {trees} trees (+bushes/rocks) under Arena/SideDecor in Main.unity; ArenaView.generateSideDecor=false.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Build Island Collide Area — enables the
        /// ArenaView island-collider inspector sliders (the adjustable bar)
        /// with the mesh-fitted defaults (centre (0.15, 0) m, radii
        /// 2.13 x 1.24 m) and creates the visible IslandCollideArea ellipse
        /// disc + collider prism under Arena. Adjust the sliders on the
        /// Arena object in the Inspector: changes apply live in the editor
        /// and during Play Mode matches. Re-running keeps your slider
        /// adjustments (only re-enables/re-syncs).</summary>
        [MenuItem("PirateRoyale/Build Island Collide Area")]
        public static void BuildIslandCollideArea()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PirateRoyale/Scenes/Main.unity");
            var arena = Object.FindObjectOfType<ArenaView>();
            if (arena == null)
            {
                Debug.LogError("[PirateRoyale] Build Island Collide Area: no ArenaView in Main.unity.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            arena.useIslandColliderSliders = true;
            arena.showIslandCollider = true;
            arena.SyncIslandColliderVisual();
            EditorUtility.SetDirty(arena);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[PirateRoyale] Island collider ready: select the Arena object and use the 'Middle Island Collider' sliders in the Inspector (centre/radii in metres, applied live in Play Mode). Menu 'Fit Island Collider To Island Mesh' refits them to the IslandGroup island mesh after moving/rescaling it.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Fit Island Collider To Island Mesh —
        /// measures the IslandGroup/Island mesh footprint in the shoreline
        /// band (world y in [-0.05, 0.35]) and writes the fitted centre +
        /// radii into the ArenaView collider sliders (radii grown so the
        /// ellipse also covers the mesh's diagonal lobes). Also adds a
        /// MeshCollider to every IslandGroup island mesh (all environments)
        /// so island troops can stand on the mesh surface. Run this after
        /// moving/scaling the island mesh in the scene.</summary>
        [MenuItem("PirateRoyale/Fit Island Collider To Island Mesh")]
        public static void FitIslandColliderToMesh()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PirateRoyale/Scenes/Main.unity");
            var arena = Object.FindObjectOfType<ArenaView>();
            if (arena == null)
            {
                Debug.LogError("[PirateRoyale] Fit Island Collider: no ArenaView in Main.unity.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            MeshFilter islandMf = null;
            MeshCollider firstCollider = null;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var t = mf.transform;
                if (t.name != "Island" || t.parent == null || t.parent.name != "IslandGroup")
                    continue;
                if (t.gameObject.GetComponent<MeshCollider>() == null)
                {
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    EditorUtility.SetDirty(t.gameObject);
                    if (firstCollider == null) firstCollider = mc;
                }
                if (islandMf == null || (islandMf.gameObject.activeInHierarchy == false && t.gameObject.activeInHierarchy))
                    islandMf = mf;
            }
            if (islandMf == null || islandMf.sharedMesh == null)
            {
                Debug.LogError("[PirateRoyale] Fit Island Collider: no IslandGroup/Island mesh found in Main.unity.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            var verts = new System.Collections.Generic.List<Vector3>();
            islandMf.sharedMesh.GetVertices(verts);
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            var band = new System.Collections.Generic.List<Vector3>();
            foreach (var v in verts)
            {
                var w = islandMf.transform.TransformPoint(v);
                if (w.y < -0.05f || w.y > 0.35f) continue;
                band.Add(w);
                minX = Mathf.Min(minX, w.x); maxX = Mathf.Max(maxX, w.x);
                minZ = Mathf.Min(minZ, w.z); maxZ = Mathf.Max(maxZ, w.z);
            }
            if (band.Count == 0)
            {
                Debug.LogError("[PirateRoyale] Fit Island Collider: island mesh has no vertices in the shoreline band.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }

            float cx = (minX + maxX) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            float rx = (maxX - minX) * 0.5f, rz = (maxZ - minZ) * 0.5f;

            // Grow uniformly (same factor on both radii) until EVERY
            // shoreline vertex is inside the ellipse — covers the diagonal
            // lobes without the blow-up a per-axis solve causes for
            // near-axis points. s = max over points of sqrt((dx/rx)^2+(dz/rz)^2).
            float fitScale = 1f;
            foreach (var w in band)
            {
                float dx = (w.x - cx) / rx, dz = (w.z - cz) / rz;
                float v = Mathf.Sqrt(dx * dx + dz * dz);
                if (v > fitScale) fitScale = v;
            }
            // Exact cover only (no extra margin): fitScale already grows
            // the ellipse until every shoreline vertex is inside it. The
            // visible gap in game is each troop's own hull radius, added
            // by the sim on top of these radii.
            rx = rx * fitScale + 0.005f;
            rz = rz * fitScale + 0.005f;

            arena.useIslandColliderSliders = true;
            arena.islandColliderCentre = new Vector2(cx, cz);
            arena.islandColliderRadiusX = rx;
            arena.islandColliderRadiusZ = rz;
            arena.SyncIslandColliderVisual();
            EditorUtility.SetDirty(arena);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PirateRoyale] Island collider fitted to mesh: centre=({cx:F2},{cz:F2}) m radii=({rx:F2},{rz:F2}) m. Adjust anytime with the Arena Inspector sliders.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Menu PirateRoyale/Remove Legacy Water Bands — deletes the
        /// old translucent stripe bands (WaterBands scene objects) for good and
        /// rebinds water.mat to the PirateRoyale/Water shader. The bands were
        /// already disabled at runtime; this removes the objects themselves so
        /// the naive water cannot creep back. Idempotent.</summary>
        [MenuItem("PirateRoyale/Remove Legacy Water Bands")]
        public static void RemoveLegacyWaterBands()
        {
            BuildMaterials();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/PirateRoyale/Scenes/Main.unity");
            // GameObject.Find misses inactive objects; search roots recursively.
            GameObject bands = null;
            foreach (var rootGo in scene.GetRootGameObjects())
            {
                if (rootGo.name == "WaterBands") { bands = rootGo; break; }
                var t = rootGo.transform.Find("WaterBands");
                if (t != null) { bands = t.gameObject; break; }
            }
            if (bands != null)
                Object.DestroyImmediate(bands);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[PirateRoyale] Legacy WaterBands removed; water.mat bound to PirateRoyale/Water shader.");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void BuildFxPrefabs()
        {
            // Projectile
            {
                string path = $"{PrefabDir}/Fx/Projectile.prefab";
                var root = new GameObject("Projectile");
                Part(root.transform, "BodyPart_Ball", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.12f, Mat("unit_tint"));
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) AssetDatabase.DeleteAsset(path);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
            }
            // Wave
            {
                string path = $"{PrefabDir}/Fx/TidalWave.prefab";
                var root = new GameObject("TidalWave");
                Part(root.transform, "FixedPart_Water", PrimitiveType.Cube, Vector3.zero, new Vector3(9f, 0.35f, 0.55f), Mat("wave"));
                Part(root.transform, "FixedPart_Foam", PrimitiveType.Cube, new Vector3(0, 0.22f, 0), new Vector3(9f, 0.12f, 0.3f), Mat("wave_foam"));
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) AssetDatabase.DeleteAsset(path);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
            }
            // Ring FX
            {
                string path = $"{PrefabDir}/Fx/RingFx.prefab";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{PrefabDir}/Fx/RingMesh.asset");
                var root = new GameObject("RingFx");
                var mf = root.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
                var mr = root.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mat("fx_white");
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) AssetDatabase.DeleteAsset(path);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
