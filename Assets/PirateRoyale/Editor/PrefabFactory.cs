using System.Collections.Generic;
using System.IO;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.View;
using TMPro;
using UnityEditor;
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

        public static void BuildMaterials()
        {
            Mats.Clear();
            GetOrCreateMat("water", new Color(0.02f, 0.55f, 0.74f), false, true);
            GetOrCreateMat("water_band", new Color(0.75f, 0.95f, 1f, 0.18f), true, true);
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
            GetOrCreateMat("deploy_line", new Color(0.73f, 0.9f, 0.99f, 0.35f), true, true);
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
                if (def.Id == "powder_barge")
                    Part(t, "BodyPart_Barrels", PrimitiveType.Cylinder, new Vector3(0, 0.38f, -0.2f), new Vector3(0.3f, 0.25f, 0.3f), Mat("gold"));
            }
            else if (def.Role == UnitRole.Building)
            {
                Part(t, "BodyPart_Base", PrimitiveType.Cylinder, new Vector3(0, 0.22f, 0), new Vector3(0.55f, 0.45f, 0.55f), tint);
                Part(t, "BodyPart_Top", PrimitiveType.Cylinder, new Vector3(0, 0.55f, 0), new Vector3(0.4f, 0.25f, 0.4f), tint);
                if (def.Id == "wooden_dock")
                {
                    Part(t, "FixedPart_Planks", PrimitiveType.Cube, new Vector3(0, 0.72f, 0), new Vector3(0.6f, 0.06f, 0.6f), Mat("trunk"));
                    Part(t, "FixedPart_Cross", PrimitiveType.Cube, new Vector3(0, 0.85f, 0), new Vector3(0.12f, 0.25f, 0.12f), Mat("leaf"), new Vector3(0, 0, 45f));
                }
                else
                {
                    Part(t, "BodyPart_Barrel", PrimitiveType.Cylinder, new Vector3(0, 0.62f, 0.3f), new Vector3(0.09f, 0.45f, 0.09f), tint, new Vector3(90f, 0, 0));
                    Part(t, "BodyPart_Ammo", PrimitiveType.Sphere, new Vector3(0.22f, 0.5f, -0.15f), Vector3.one * 0.14f, tint);
                }
            }
            else if (def.Terrain == Terrain.Air)
            {
                Part(t, "BodyPart_Body", PrimitiveType.Sphere, Vector3.zero + new Vector3(0, 0.1f, 0), new Vector3(0.34f, 0.26f, 0.55f), tint);
                Part(t, "BodyPart_WingL", PrimitiveType.Cube, new Vector3(-0.38f, 0.16f, -0.05f), new Vector3(0.55f, 0.04f, 0.22f), tint, new Vector3(0, 0, 18f));
                Part(t, "BodyPart_WingR", PrimitiveType.Cube, new Vector3(0.38f, 0.16f, -0.05f), new Vector3(0.55f, 0.04f, 0.22f), tint, new Vector3(0, 0, -18f));
                ConePart(t, "BodyPart_Beak", new Vector3(0, 0.12f, 0.34f), new Vector3(0.12f, 0.2f, 0.12f), Mat("gold"), new Vector3(90f, 0, 0));
                if (def.Id == "parrot_bomb")
                    Part(t, "BodyPart_Bomb", PrimitiveType.Sphere, new Vector3(0, -0.05f, 0.05f), Vector3.one * 0.22f, Mat("gold"));
                if (def.Id == "pelican_drop")
                    Part(t, "BodyPart_Pouch", PrimitiveType.Sphere, new Vector3(0, -0.02f, 0.3f), new Vector3(0.26f, 0.2f, 0.3f), tint);
            }
            else if (def.Role == UnitRole.Tank)
            {
                Part(t, "BodyPart_Body", PrimitiveType.Capsule, new Vector3(0, 0.32f, 0), new Vector3(0.55f, 0.55f, 0.6f), tint);
                Part(t, "BodyPart_Dome", PrimitiveType.Sphere, new Vector3(0, 0.62f, 0), new Vector3(0.45f, 0.35f, 0.45f), tint);
                ConePart(t, "BodyPart_Spike", new Vector3(0, 0.88f, 0), new Vector3(0.18f, 0.3f, 0.18f), tint);
                if (def.Id == "turtle_shield")
                    Part(t, "FixedPart_Shell", PrimitiveType.Sphere, new Vector3(0, 0.45f, -0.22f), new Vector3(0.5f, 0.45f, 0.25f), Mat("leaf"));
            }
            else
            {
                // water/humanoid/swarm/melee/ranged generic
                float s = def.Role == UnitRole.Swarm ? 0.75f : 1f;
                Part(t, "BodyPart_Body", PrimitiveType.Capsule, new Vector3(0, 0.3f * s, 0), new Vector3(0.34f * s, 0.4f * s, 0.34f * s), tint);
                Part(t, "BodyPart_Head", PrimitiveType.Sphere, new Vector3(0, 0.62f * s, 0), Vector3.one * 0.24f * s, tint);
                Part(t, "FixedPart_Hat", PrimitiveType.Cylinder, new Vector3(0, 0.74f * s, 0), new Vector3(0.3f * s, 0.06f, 0.3f * s), Mat("trunk"));
                if (def.Id == "trained_shark")
                {
                    ConePart(t, "BodyPart_Snout", new Vector3(0, 0.3f, 0.45f), new Vector3(0.3f, 0.5f, 0.3f), tint, new Vector3(90f, 0, 0));
                    Part(t, "BodyPart_Fin", PrimitiveType.Cube, new Vector3(0, 0.62f, -0.1f), new Vector3(0.04f, 0.3f, 0.25f), tint);
                }
                if (def.Id == "surf_goblin")
                    Part(t, "FixedPart_Board", PrimitiveType.Cube, new Vector3(0, 0.03f, 0.1f), new Vector3(0.2f, 0.03f, 0.55f), Mat("gold"));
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

        /// <summary>Yaw correction for imported FBX ships (bow direction). 0 = as imported; flip to 180 if bows face backwards.</summary>
        public const float ShipModelYawDeg = 0f;

        /// <summary>Drop-in ship models (manual replacement): place FBX files in Assets/Models/Resources named
        /// PlayerPirateShip/EnemyPirateShip (king, middle) and PlayerFlankShip/EnemyFlankShip (flanks),
        /// then run Build All — or just press Play (runtime loads them from Resources).</summary>
        public static GameObject LoadShipModel(bool playerSide, string kind = "King")
        {
            string file = kind == "Flank"
                ? (playerSide ? "PlayerFlankShip" : "EnemyFlankShip")
                : (playerSide ? "PlayerPirateShip" : "EnemyPirateShip");
            return AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Resources/{file}.fbx");
        }

        /// <summary>Instantiates an FBX ship under root, scaled/centred by its renderer bounds; returns fitted height.</summary>
        public static float AddShipModel(Transform root, GameObject model, float targetLen)
        {
            var holder = new GameObject("Model");
            holder.transform.SetParent(root, false);
            holder.transform.localRotation = Quaternion.Euler(0f, ShipModelYawDeg, 0f);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, holder.transform);
            if (inst == null) return 1.5f;
            inst.name = "ShipModel";
            var bounds = default(Bounds); bool has = false;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { bounds = r.bounds; has = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!has) return 1.5f;
            float len = Mathf.Max(bounds.size.x, bounds.size.z);
            float sc = len > 0.001f ? targetLen / len : 1f;
            inst.transform.localScale = Vector3.one * sc;
            inst.transform.localPosition = new Vector3(-bounds.center.x * sc, -bounds.min.y * sc, -bounds.center.z * sc);
            return bounds.size.y * sc;
        }

        public static string BuildShipModelPrefab(string key, GameObject model, float targetLen, float ringR, Mesh ringMesh, TMP_FontAsset font, float barW)
        {
            var root = NewUnitRoot(key, targetLen * 0.62f, targetLen * 0.95f, ringR, ringMesh);
            float h = AddShipModel(root.transform, model, targetLen);
            AddBarAndLabel(root, h + 0.28f, font, barW);
            SavePrefab(root, key);
            return $"{PrefabDir}/Units/{key}.prefab";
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
