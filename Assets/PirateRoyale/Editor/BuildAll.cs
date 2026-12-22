using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.Services;
using PirateRoyale.UI;
using PirateRoyale.View;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Terrain = PirateRoyale.Data.Terrain;

namespace PirateRoyale.EditorTools
{
    /// <summary>Menu PirateRoyale/Build All — creates data assets, prefabs, materials, scene and build settings. Idempotent.</summary>
    public static class BuildAll
    {
        private const string Root = "Assets/PirateRoyale";
        private const string DataDir = Root + "/Data";
        private const string ScenePath = Root + "/Scenes/Main.unity";

        [MenuItem("PirateRoyale/Build All")]
        public static void BuildAllNow()
        {
            EnsureFolders();
            EnsureFbxMaterialImport();
            var font = EnsureTmpFont();
            PrefabFactory.BuildMaterials();
            var ringMesh = PrefabFactory.BuildRingMesh();
            var balanceCfg = BuildBalanceConfig();
            BuildCardAssets();
            BuildPresetAssets();
            BuildAiTierAssets(balanceCfg);
            BuildUnitPrefabs(ringMesh, font);
            PrefabFactory.BuildFxPrefabs();
            var library = BuildLibrary();
            EnsureUrp();
            BuildScene(balanceCfg, library, font);
            ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PirateRoyale] Build All complete.");
        }

        private static void EnsureFolders()
        {
            foreach (var d in new[] { Root, DataDir, DataDir + "/Cards", DataDir + "/Presets", DataDir + "/AiTiers",
                Root + "/Prefabs/Units", Root + "/Prefabs/Fx", Root + "/Materials", Root + "/Scenes", Root + "/Fonts" })
                if (!AssetDatabase.IsValidFolder(d)) AssetDatabase.CreateFolder(Path.GetDirectoryName(d)?.Replace('\\', '/'), Path.GetFileName(d));
        }

        /// <summary>Forces FBX material import (Material Description) on Assets/Models so embedded
        /// textures (sails/flags) import like in Blender instead of plain-white materials.</summary>
        private static void EnsureFbxMaterialImport()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:ModelImporter", new[] { "Assets/Models" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;
                if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                    importer.SaveAndReimport();
                }
                int texCount = 0;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is Texture2D) texCount++;
                Debug.Log($"[PirateRoyale] FBX import: {path} materialMode={importer.materialImportMode} embeddedTextures={texCount}");
            }
        }

        // ---------- TMP font ----------
        private static TMP_FontAsset EnsureTmpFont()
        {
            var guids = AssetDatabase.FindAssets("LiberationSans SDF t:TMP_FontAsset");
            foreach (var g in guids)
            {
                var a = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(g));
                if (a != null && a.name == "LiberationSans SDF") return a;
            }
            if (guids.Length > 0) return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guids[0]));
            Debug.Log("[PirateRoyale] Importing TMP Essential Resources for LiberationSans SDF...");
            // The menu opens an importer window (unreliable in batchmode); import the package directly.
            string pkg = null;
            if (Directory.Exists("Library/PackageCache"))
                foreach (var f in Directory.GetFiles("Library/PackageCache", "TMP Essential Resources.unitypackage", SearchOption.AllDirectories)) { pkg = f; break; }
            if (pkg != null) ExtractUnityPackage(Path.GetFullPath(pkg));
            else EditorApplication.ExecuteMenuItem("Window/TextMeshPro/Import TMP Essential Resources");
            AssetDatabase.Refresh();
            guids = AssetDatabase.FindAssets("LiberationSans SDF t:TMP_FontAsset");
            foreach (var g in guids)
            {
                var a = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(g));
                if (a != null && a.name == "LiberationSans SDF") return a;
            }
            if (guids.Length > 0) return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guids[0]));

            // Fallback: create a font asset from a system TTF via reflection (TMP API varies by version).
            string[] candidates = Directory.GetFiles("Library/PackageCache", "LiberationSans-Regular.ttf", SearchOption.AllDirectories);
            if (candidates.Length == 0 && Directory.Exists("/usr/share/fonts"))
                candidates = Directory.GetFiles("/usr/share/fonts", "DejaVuSans.ttf", SearchOption.AllDirectories);
            if (candidates.Length == 0) { Debug.LogWarning("[PirateRoyale] No TMP font found; texts will use TMP default."); return null; }
            string dest = Root + "/Fonts/ImportedFont.ttf";
            File.Copy(candidates[0], dest, true);
            AssetDatabase.ImportAsset(dest);
            var font = AssetDatabase.LoadAssetAtPath<Font>(dest);
            if (font == null) { Debug.LogWarning("[PirateRoyale] Imported TTF did not load as Font."); return null; }
            // TMP_FontAsset.CreateFontAsset needs a TMP Settings asset in Resources; create a minimal one if absent.
            try
            {
                if (TMP_Settings.instance == null)
                {
                    if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) AssetDatabase.CreateFolder("Assets", "TextMesh Pro");
                    if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro/Resources")) AssetDatabase.CreateFolder("Assets/TextMesh Pro", "Resources");
                    string settingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
                    if (AssetDatabase.LoadAssetAtPath<TMP_Settings>(settingsPath) == null)
                    {
                        var settings = ScriptableObject.CreateInstance<TMP_Settings>();
                        AssetDatabase.CreateAsset(settings, settingsPath);
                        AssetDatabase.Refresh();
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[PirateRoyale] TMP Settings creation skipped: " + ex.Message); }
            foreach (var m in typeof(TMP_FontAsset).GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (m.Name != "CreateFontAsset") continue;
                var ps = m.GetParameters();
                if (ps.Length == 1 && ps[0].ParameterType == typeof(Font))
                {
                    TMP_FontAsset asset = null;
                    try { asset = m.Invoke(null, new object[] { font }) as TMP_FontAsset; }
                    catch (Exception ex) { Debug.LogWarning("[PirateRoyale] CreateFontAsset failed: " + (ex.InnerException?.ToString() ?? ex.ToString())); }
                    if (asset != null)
                    {
                        string p = Root + "/Fonts/ImportedFont SDF.asset";
                        if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(p) != null) AssetDatabase.DeleteAsset(p);
                        AssetDatabase.CreateAsset(asset, p);
                        return asset;
                    }
                }
            }
            Debug.LogWarning("[PirateRoyale] Could not create TMP font asset from TTF.");
            return null;
        }

        /// <summary>Minimal .unitypackage (gzipped tar) extractor: writes asset+meta files from the package into the project.</summary>
        private static void ExtractUnityPackage(string packagePath)
        {
            try
            {
                byte[] raw;
                using (var fs = File.OpenRead(packagePath))
                using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
                using (var ms = new MemoryStream()) { gz.CopyTo(ms); raw = ms.ToArray(); }
                var byGuid = new Dictionary<string, Dictionary<string, byte[]>>();
                int pos = 0;
                while (pos + 512 <= raw.Length)
                {
                    string name = System.Text.Encoding.UTF8.GetString(raw, pos, 100).TrimEnd('\0', ' ');
                    if (string.IsNullOrWhiteSpace(name)) break;
                    string sizeStr = System.Text.Encoding.UTF8.GetString(raw, pos + 124, 12).TrimEnd('\0', ' ');
                    long size = 0;
                    foreach (char ch in sizeStr) { if (ch >= '0' && ch <= '7') size = size * 8 + (ch - '0'); else if (ch == ' ' || ch == '\0') continue; }
                    string type = ((char)raw[pos + 156]).ToString();
                    var data = new byte[size];
                    if (size > 0) Array.Copy(raw, pos + 512, data, 0, size);
                    if (type == "0" || type == "\0" || type == "")
                    {
                        var parts = name.Split('/');
                        if (parts.Length >= 2)
                        {
                            string guid = parts[parts.Length - 2];
                            string file = parts[parts.Length - 1];
                            if (!byGuid.TryGetValue(guid, out var entry)) { entry = new Dictionary<string, byte[]>(); byGuid[guid] = entry; }
                            entry[file] = data;
                        }
                    }
                    pos += 512 + (int)((size + 511) / 512) * 512;
                }
                int written = 0;
                foreach (var kv in byGuid)
                {
                    if (!kv.Value.TryGetValue("pathname", out var pathBytes)) continue;
                    string dest = System.Text.Encoding.UTF8.GetString(pathBytes).Split('\n')[0].Trim().TrimEnd('/', '\\');
                    if (string.IsNullOrEmpty(dest) || dest.Contains("..")) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (kv.Value.TryGetValue("asset", out var assetBytes)) { File.WriteAllBytes(dest, assetBytes); written++; }
                    if (kv.Value.TryGetValue("asset.meta", out var metaBytes)) File.WriteAllBytes(dest + ".meta", metaBytes);
                }
                Debug.Log($"[PirateRoyale] Extracted {written} TMP Essential Resources assets.");
            }
            catch (Exception ex) { Debug.LogWarning("[PirateRoyale] TMP package extraction failed: " + ex.Message); }
        }

        // ---------- data assets ----------
        private static T GetOrCreate<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static BalanceConfig BuildBalanceConfig()
        {
            var cfg = GetOrCreate<BalanceConfig>($"{DataDir}/BalanceConfig.asset");
            var b = BalanceData.Default;
            cfg.matchDuration = b.MatchDuration; cfg.suddenDeathDuration = b.SuddenDeathDuration;
            cfg.startElixir = b.StartElixir; cfg.maxElixir = b.MaxElixir;
            cfg.playerRegen = b.PlayerRegen; cfg.playerOvertimeRegen = b.PlayerOvertimeRegen; cfg.beaconBonusElixir = b.BeaconBonusElixir;
            cfg.aiRegenSailor = b.AiRegenSailor; cfg.aiRegenCorsair = b.AiRegenCorsair; cfg.aiRegenAdmiral = b.AiRegenAdmiral;
            cfg.aiOvertimeMultiplier = b.AiOvertimeMultiplier; cfg.aiFirstThinkDelay = b.AiFirstThinkDelay;
            cfg.aiThinkSailor = b.AiThinkSailor; cfg.aiThinkCorsair = b.AiThinkCorsair; cfg.aiThinkAdmiral = b.AiThinkAdmiral;
            cfg.playerDeployMinZ = b.PlayerDeployMinZ; cfg.enemyDeployMaxZ = b.EnemyDeployMaxZ;
            cfg.islandDeployRx = b.IslandDeployRx; cfg.islandDeployRz = b.IslandDeployRz; cfg.islandDeployRadius = b.IslandDeployRadius;
            cfg.deployBoundX = b.DeployBoundX; cfg.deployBoundZ = b.DeployBoundZ; cfg.groupOffsetX = b.GroupOffsetX; cfg.groupOffsetAltZ = b.GroupOffsetAltZ;
            cfg.firstAttackDelay = b.FirstAttackDelay; cfg.levelScalePerLevel = b.LevelScalePerLevel;
            cfg.projectileSpeed = b.ProjectileSpeed; cfg.projectileHitSlack = b.ProjectileHitSlack; cfg.defaultProjectileSplash = b.DefaultProjectileSplash;
            cfg.meleeSplashFactor = b.MeleeSplashFactor; cfg.slowDuration = b.SlowDuration; cfg.slowSpeedFactor = b.SlowSpeedFactor; cfg.burnDps = b.BurnDps;
            cfg.tankStunDamageFactor = b.TankStunDamageFactor; cfg.healAuraRadius = b.HealAuraRadius;
            cfg.goalZPlayer = b.GoalZPlayer; cfg.goalZEnemy = b.GoalZEnemy; cfg.laneX = b.LaneX; cfg.aiLaneJitter = b.AiLaneJitter;
            cfg.aiDeployZ = b.AiDeployZ; cfg.aiIslandZ = b.AiIslandZ; cfg.aiSpellZ = b.AiSpellZ;
            cfg.playerKingHp = b.PlayerKingHp; cfg.playerKingDmg = b.PlayerKingDmg; cfg.playerKingRange = b.PlayerKingRange; cfg.playerKingCd = b.PlayerKingCd;
            cfg.playerFlankHp = b.PlayerFlankHp; cfg.playerFlankDmg = b.PlayerFlankDmg; cfg.playerFlankRange = b.PlayerFlankRange; cfg.playerFlankCd = b.PlayerFlankCd;
            cfg.enemyKingHp = b.EnemyKingHp; cfg.enemyKingDmg = b.EnemyKingDmg; cfg.enemyKingRange = b.EnemyKingRange; cfg.enemyKingCd = b.EnemyKingCd;
            cfg.enemyFlankHp = b.EnemyFlankHp; cfg.enemyFlankDmg = b.EnemyFlankDmg; cfg.enemyFlankRange = b.EnemyFlankRange; cfg.enemyFlankCd = b.EnemyFlankCd;
            cfg.flankX = b.FlankX; cfg.flankZ = b.FlankZ; cfg.kingZ = b.KingZ;
            cfg.beaconProgressRate = b.BeaconProgressRate; cfg.beaconCaptureThreshold = b.BeaconCaptureThreshold;
            cfg.beaconCountRx = b.BeaconCountRx; cfg.beaconCountRz = b.BeaconCountRz; cfg.beaconCountRadius = b.BeaconCountRadius;
            cfg.tidalSpeed = b.TidalSpeed; cfg.tidalHitHalfWidth = b.TidalHitHalfWidth; cfg.tidalLifeOriginal = b.TidalLifeOriginal;
            cfg.tidalLifeFullArena = b.TidalLifeFullArena; cfg.tidalRemovalZ = b.TidalRemovalZ;
            cfg.krakenRingFactor = b.KrakenRingFactor; cfg.krakenDamageFactor = b.KrakenDamageFactor; cfg.krakenHitRadius = b.KrakenHitRadius;
            cfg.krakenProjectileSpeed = b.KrakenProjectileSpeed; cfg.spellFallDelay = b.SpellFallDelay;
            cfg.fixTidalWaveFullArena = b.FixTidalWaveFullArena; cfg.fixCodexCountComputed = b.FixCodexCountComputed; cfg.fixSpellFallDelay = b.FixSpellFallDelay;
            cfg.beaconSiegeEnabled = b.BeaconSiegeEnabled; cfg.beaconSiegeBonusElixir = b.BeaconSiegeBonusElixir; cfg.beaconSiegeHoldSeconds = b.BeaconSiegeHoldSeconds;
            cfg.beaconBonusAppliesToAi = b.BeaconBonusAppliesToAi;
            cfg.dualShotEnabled = b.DualShotEnabled; cfg.dualShotDamageFactor = b.DualShotDamageFactor;
            cfg.shellArmorEnabled = b.ShellArmorEnabled; cfg.shellArmorReduction = b.ShellArmorReduction;
            cfg.krakenPullEnabled = b.KrakenPullEnabled; cfg.krakenPullDistance = b.KrakenPullDistance;
            cfg.explodeOnFirstAttackEnabled = b.ExplodeOnFirstAttackEnabled;
            cfg.questsReset24h = b.QuestsReset24h; cfg.questResetHours = b.QuestResetHours;
            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static void BuildCardAssets()
        {
            foreach (var c in CardDatabase.All)
            {
                var a = GetOrCreate<CardDefinition>($"{DataDir}/Cards/{c.Id}.asset");
                a.cardId = c.Id; a.cardName = c.Name; a.cost = c.Cost; a.terrain = c.Terrain; a.role = c.Role;
                a.count = c.Count; a.hp = c.Hp; a.dmg = c.Dmg; a.range = c.Range; a.speed = c.Speed; a.atkCd = c.AtkCd;
                a.proj = c.Proj; a.splash = c.Splash; a.slow = c.Slow; a.burn = c.Burn; a.stun = c.Stun; a.kb = c.Kb;
                a.radius = c.Radius; a.tentacles = c.Tentacles; a.pull = c.Pull; a.dualShot = c.DualShot; a.shellArmor = c.ShellArmor;
                a.healAura = c.HealAura; a.lifeT = c.LifeT; a.deathSpawn = c.DeathSpawn; a.visualScale = c.VisualScale; a.shortLabel = c.ShortLabel;
                a.bodyColor = c.Terrain == Terrain.Air ? new Color(0.7f, 0.85f, 1f) : c.Terrain == Terrain.Island ? new Color(0.85f, 0.7f, 0.45f) : c.Terrain == Terrain.Spell ? new Color(0.9f, 0.6f, 1f) : Color.white;
                EditorUtility.SetDirty(a);
            }
        }

        private static void BuildPresetAssets()
        {
            foreach (var p in CardDatabase.Presets)
            {
                var a = GetOrCreate<DeckPreset>($"{DataDir}/Presets/{p.Id}.asset");
                a.presetId = p.Id; a.presetName = p.Name; a.cardIds = p.Cards;
                EditorUtility.SetDirty(a);
            }
        }

        private static void BuildAiTierAssets(BalanceConfig cfg)
        {
            var b = BalanceData.FromConfig(cfg);
            foreach (var t in new[] { AiTierId.Sailor, AiTierId.Corsair, AiTierId.Admiral })
            {
                var d = AiTierData.Of(t, b);
                var a = GetOrCreate<AiTier>($"{DataDir}/AiTiers/{t}.asset");
                a.tier = t; a.tierName = d.TierName; a.regen = d.Regen; a.thinkInterval = d.ThinkInterval; a.firstThinkDelay = d.FirstDelay;
                EditorUtility.SetDirty(a);
            }
        }

        private static void BuildUnitPrefabs(Mesh ringMesh, TMP_FontAsset font)
        {
            // Ships are built as primitives here. To use your own models, edit the ShipTemplates
            // group in the generated scene (visual, per-ship) — see README. No filename conventions.
            foreach (var c in CardDatabase.All)
            {
                if (c.Terrain == Terrain.Spell) continue;
                PrefabFactory.BuildUnitPrefab(c, ringMesh, font);
            }
            PrefabFactory.BuildArenaShipPrefab("king_ship", true, ringMesh, font);
            PrefabFactory.BuildArenaShipPrefab("flank_ship", false, ringMesh, font);
            AssetDatabase.SaveAssets();
        }

        private static UnitPrefabLibrary BuildLibrary()
        {
            var lib = GetOrCreate<UnitPrefabLibrary>($"{DataDir}/UnitPrefabLibrary.asset");
            var keys = new List<string>(); var prefs = new List<GameObject>();
            foreach (var c in CardDatabase.All)
            {
                if (c.Terrain == Terrain.Spell) continue;
                var p = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/Units/{c.Id}.prefab");
                if (p != null) { keys.Add(c.Id); prefs.Add(p); }
            }
            foreach (var k in new[] { "king_ship", "flank_ship" })
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/Units/{k}.prefab");
                if (p != null) { keys.Add(k); prefs.Add(p); }
            }
            lib.keys = keys.ToArray(); lib.prefabs = prefs.ToArray();
            lib.projectilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/Fx/Projectile.prefab");
            lib.wavePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/Fx/TidalWave.prefab");
            lib.ringFxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/Fx/RingFx.prefab");
            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static void EnsureUrp()
        {
            try
            {
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) return;
                var rendererType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRendererData, Unity.RenderPipelines.Universal.Runtime");
                var pipeType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
                if (rendererType == null || pipeType == null) { Debug.LogWarning("[PirateRoyale] URP types not found; skipping URP asset creation."); return; }
                string rdPath = Root + "/URP_RendererData.asset";
                var rd = AssetDatabase.LoadAssetAtPath<ScriptableObject>(rdPath);
                if (rd == null) { rd = ScriptableObject.CreateInstance(rendererType); AssetDatabase.CreateAsset(rd, rdPath); }
                string pipePath = Root + "/URP_PipelineAsset.asset";
                var pipe = AssetDatabase.LoadAssetAtPath<ScriptableObject>(pipePath);
                if (pipe == null)
                {
                    pipe = ScriptableObject.CreateInstance(pipeType);
                    // set m_RendererDataList via serialized object if present
                    var so = new SerializedObject(pipe);
                    var prop = so.FindProperty("m_RendererDataList");
                    if (prop != null)
                    {
                        prop.arraySize = 1;
                        prop.GetArrayElementAtIndex(0).objectReferenceValue = rd;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    AssetDatabase.CreateAsset(pipe, pipePath);
                }
                UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline = pipe as UnityEngine.Rendering.RenderPipelineAsset;
#if UNITY_EDITOR
                var gs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
                var p = gs.FindProperty("m_CustomRenderPipeline");
                if (p != null) { p.objectReferenceValue = pipe; gs.ApplyModifiedPropertiesWithoutUndo(); }
#endif
                AssetDatabase.SaveAssets();
            }
            catch (Exception ex) { Debug.LogWarning($"[PirateRoyale] URP setup skipped: {ex.Message}"); }
        }

        // ---------- scene ----------
        private static GameObject Prim(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Transform parent, Vector3 rot = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(rot);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private static Transform MakePalm(string name, Vector3 pos, Material trunk, Material leaf, Transform parent)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            Prim("Trunk", PrimitiveType.Cylinder, new Vector3(0, 0.45f, 0), new Vector3(0.09f, 0.9f, 0.09f), trunk, g.transform, new Vector3(0, 0, 12f));
            for (int i = 0; i < 5; i++)
            {
                float a = i / 5f * 360f;
                var leafGo = Prim("Leaf" + i, PrimitiveType.Cube, new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * 0.3f, 0.95f, Mathf.Sin(a * Mathf.Deg2Rad) * 0.3f),
                    new Vector3(0.65f, 0.03f, 0.16f), leaf, g.transform);
                leafGo.transform.localRotation = Quaternion.Euler(0f, -a, 25f);
            }
            return g.transform;
        }

        /// <summary>Creates an editable ship template in the scene: unpacked ship prefab body parts only
        /// (no shadow/ring/bar/label/UnitView), placed/rotated at its spawn point, root inactive for editing.</summary>
        private static Material SailTextureMaterial(string texPrefix, string kind)
        {
            // Optional real textures dropped in Assets/Models/Textures (e.g. unpacked from Blender):
            // first file matching "{prefix}*{kind}*" (png/jpg/tga) becomes the sail/flag material map.
            string dir = "Assets/Models/Textures";
            if (!AssetDatabase.IsValidFolder(dir)) return null;
            foreach (string f in Directory.GetFiles(dir, texPrefix + "*" + kind + "*.*"))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant().Replace("\\", "/");
                if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".tga") continue;
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(f.Replace("\\", "/"));
                if (tex == null) continue;
                string matPath = $"Assets/Models/Materials/{texPrefix}{kind}Mat.mat";
                if (!AssetDatabase.IsValidFolder("Assets/Models/Materials")) AssetDatabase.CreateFolder("Assets/Models", "Materials");
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, matPath); }
                else if (mat.shader != sh) mat.shader = sh;
                if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                EditorUtility.SetDirty(mat);
                return mat;
            }
            return null;
        }

        private static Transform MakeShipTemplate(string name, string prefabPath, Vector3 pos, float yawDeg, Transform parent, string modelPath = null, float targetLen = 1.9f, string texPrefix = null)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            var model = !string.IsNullOrEmpty(modelPath) ? AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) : null;
            if (model != null)
            {
                // Seed the template with the user's model (fitted by bounds); fully editable in the scene afterwards.
                var holder = new GameObject("ShipModel");
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, holder.transform);
                // Apply the model's real sail/flag textures when unpacked texture files are present in the project.
                if (!string.IsNullOrEmpty(texPrefix))
                {
                    var sailMat = SailTextureMaterial(texPrefix, "Sail");
                    var flagMat = SailTextureMaterial(texPrefix, "Flag");
                    if (sailMat != null || flagMat != null)
                    {
                        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                        {
                            string n = r.transform.name;
                            bool isSail = n.IndexOf("Sail", System.StringComparison.OrdinalIgnoreCase) >= 0;
                            bool isFlag = n.IndexOf("Pennant", System.StringComparison.OrdinalIgnoreCase) >= 0
                                || (n.IndexOf("Flag", System.StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Flagship", System.StringComparison.OrdinalIgnoreCase) < 0);
                            if (isSail && sailMat != null) r.sharedMaterial = sailMat;
                            else if (isFlag && flagMat != null) r.sharedMaterial = flagMat;
                        }
                    }
                }
                var bounds = default(Bounds); bool has = false;
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    if (!has) { bounds = r.bounds; has = true; } else bounds.Encapsulate(r.bounds);
                }
                if (has)
                {
                    float len = Mathf.Max(bounds.size.x, bounds.size.z);
                    float sc = len > 0.001f ? targetLen / len : 1f;
                    inst.transform.localScale = Vector3.one * sc;
                    inst.transform.localPosition = new Vector3(-bounds.center.x * sc, -bounds.min.y * sc, -bounds.center.z * sc);
                }
                // FBX bows import facing backward — flip 180° so the Front_Cannon bow faces the enemy
                holder.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                holder.transform.SetParent(root.transform, false);
                root.SetActive(false);
                return root.transform;
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                var uv = inst.GetComponent<PirateRoyale.View.UnitView>();
                if (uv != null) UnityEngine.Object.DestroyImmediate(uv);
                foreach (string strip in new[] { "Shadow", "Ring", "BarGroup", "Label" })
                {
                    var c = inst.transform.Find(strip);
                    if (c != null) UnityEngine.Object.DestroyImmediate(c.gameObject);
                }
            }
            root.SetActive(false); // visible/editable in Scene view, hidden in Play (runtime clones appear instead)
            return root.transform;
        }

        private static void BuildScene(BalanceConfig balanceCfg, UnitPrefabLibrary library, TMP_FontAsset font)
{
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera + light
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.016f, 0.08f, 0.13f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f; cam.fieldOfView = 55f;
            var rig = camGo.AddComponent<CameraRig>(); rig.Cam = cam;
            camGo.transform.position = new Vector3(0f, 12f, -10.5f);
            camGo.transform.LookAt(new Vector3(0f, 0f, 1.8f));

            var lightGo = new GameObject("Sun");
            lightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.15f; light.color = new Color(1f, 0.96f, 0.88f);

            // Arena
            var arenaGo = new GameObject("Arena");
            var arena = arenaGo.AddComponent<ArenaView>();
            var water = PrefabFactory.Mat("water");
            Prim("Water", PrimitiveType.Plane, Vector3.zero, new Vector3(13f, 1f, 19f), water, arenaGo.transform);
            var bands = new GameObject("WaterBands"); bands.transform.SetParent(arenaGo.transform, false);
            for (int i = 0; i < 12; i++)
            {
                var b = Prim("Band" + i, PrimitiveType.Plane, new Vector3(0, 0.02f, -6.5f + i * 1.05f), new Vector3(9f, 1f, 0.16f), PrefabFactory.Mat("water_band"), bands.transform);
                b.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            arena.waterBandsRoot = bands.transform;

            Prim("Island", PrimitiveType.Cylinder, new Vector3(0, 0.045f, 0), new Vector3(2.7f, 0.09f, 1.5f), PrefabFactory.Mat("sand"), arenaGo.transform);
            // rocks ringing the island + barrels + grass tufts (visual dressing like the reference)
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2f + 0.25f;
                var rp = new Vector3(Mathf.Cos(a) * 1.25f, 0.08f, Mathf.Sin(a) * 0.68f);
                float rs = 0.22f + (i % 3) * 0.09f;
                Prim("IslandRock" + i, PrimitiveType.Sphere, rp, new Vector3(rs * 1.5f, rs * 0.9f, rs * 1.3f), PrefabFactory.Mat(i % 2 == 0 ? "rock" : "rock_dark"), arenaGo.transform);
            }
            Prim("IslandBarrel1", PrimitiveType.Cylinder, new Vector3(-0.55f, 0.2f, 0.28f), new Vector3(0.2f, 0.35f, 0.2f), PrefabFactory.Mat("wood"), arenaGo.transform);
            Prim("IslandBarrel2", PrimitiveType.Cylinder, new Vector3(0.72f, 0.2f, -0.3f), new Vector3(0.2f, 0.35f, 0.2f), PrefabFactory.Mat("wood"), arenaGo.transform);
            for (int i = 0; i < 6; i++)
            {
                float gx = -1.0f + i * 0.42f;
                Prim("Grass" + i, PrimitiveType.Sphere, new Vector3(gx, 0.15f, (i % 2 == 0 ? 0.42f : -0.42f)), new Vector3(0.18f, 0.3f, 0.18f), PrefabFactory.Mat("leaf"), arenaGo.transform);
            }
            var ringMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Root}/Prefabs/Fx/RingMesh.asset");
            var foam = new GameObject("IslandFoam"); foam.transform.SetParent(arenaGo.transform, false);
            foam.transform.localPosition = new Vector3(0, 0.05f, 0); foam.transform.localScale = new Vector3(1.18f, 1f, 0.66f);
            var foamMf = foam.AddComponent<MeshFilter>(); foamMf.sharedMesh = ringMesh;
            var foamMr = foam.AddComponent<MeshRenderer>(); foamMr.sharedMaterial = PrefabFactory.Mat("foam");

            // deploy boundary lines (unity z: player html -120 => +1.2; enemy html 120 => -1.2)
            Prim("PlayerDeployLine", PrimitiveType.Cube, new Vector3(0, 0.015f, 1.2f), new Vector3(8f, 0.02f, 0.07f), PrefabFactory.Mat("deploy_line"), arenaGo.transform);
            Prim("EnemyDeployLine", PrimitiveType.Cube, new Vector3(0, 0.015f, -1.2f), new Vector3(8f, 0.02f, 0.07f), PrefabFactory.Mat("deploy_line"), arenaGo.transform);

            // beacon
            Prim("BeaconPole", PrimitiveType.Cylinder, new Vector3(0, 0.32f, 0), new Vector3(0.06f, 0.65f, 0.06f), PrefabFactory.Mat("trunk"), arenaGo.transform);
            var crystal = Prim("BeaconCrystal", PrimitiveType.Sphere, new Vector3(0, 0.55f, 0), new Vector3(0.3f, 0.42f, 0.3f), PrefabFactory.Mat("beacon_gold"), arenaGo.transform);
            arena.beaconCrystal = crystal.transform;
            arena.beaconCrystalRenderer = crystal.GetComponent<Renderer>();
            var bring = new GameObject("BeaconRing"); bring.transform.SetParent(arenaGo.transform, false);
            bring.transform.localPosition = new Vector3(0, 0.09f, 0); bring.transform.localScale = new Vector3(0.68f, 1f, 0.68f);
            var bringMf = bring.AddComponent<MeshFilter>(); bringMf.sharedMesh = ringMesh;
            var bringMr = bring.AddComponent<MeshRenderer>(); bringMr.sharedMaterial = PrefabFactory.Mat("beacon_gold");
            arena.beaconRingRenderer = bringMr;

            arena.palmLeft = MakePalm("PalmLeft", new Vector3(-0.68f, 0.06f, 0.05f), PrefabFactory.Mat("trunk"), PrefabFactory.Mat("leaf"), arenaGo.transform);
            arena.palmRight = MakePalm("PalmRight", new Vector3(0.68f, 0.06f, -0.05f), PrefabFactory.Mat("trunk"), PrefabFactory.Mat("leaf"), arenaGo.transform);
            MakePalm("PalmIsland3", new Vector3(-1.15f, 0.06f, -0.3f), PrefabFactory.Mat("trunk"), PrefabFactory.Mat("leaf"), arenaGo.transform);
            MakePalm("PalmIsland4", new Vector3(1.15f, 0.06f, 0.3f), PrefabFactory.Mat("trunk"), PrefabFactory.Mat("leaf"), arenaGo.transform);

            // side scenery (mountains/bushes/trees) is built at runtime by ArenaView.DecorateSides
            for (int s = -1; s <= 1; s += 2)
            {
                // wooden dock planks near each corner
                var dock1 = Prim($"Dock{s}A", PrimitiveType.Cube, new Vector3(s * 3.5f, 0.12f, -6.1f), new Vector3(1.7f, 0.1f, 0.8f), PrefabFactory.Mat("wood"), arenaGo.transform);
                dock1.transform.localRotation = Quaternion.Euler(0f, s * 12f, 0f);
                var dock2 = Prim($"Dock{s}B", PrimitiveType.Cube, new Vector3(s * 3.5f, 0.12f, 6.1f), new Vector3(1.7f, 0.1f, 0.8f), PrefabFactory.Mat("wood"), arenaGo.transform);
                dock2.transform.localRotation = Quaternion.Euler(0f, -s * 12f, 0f);
            }

            var placement = new GameObject("PlacementRing"); placement.transform.SetParent(arenaGo.transform, false);
            var pmf = placement.AddComponent<MeshFilter>(); pmf.sharedMesh = ringMesh;
            var pmr = placement.AddComponent<MeshRenderer>(); pmr.sharedMaterial = PrefabFactory.Mat("placement_ok");
            placement.SetActive(false);
            arena.placementRing = placement;

            // Ship templates: editable ship visuals placed at their real spawn points (inactive in Play;
            // battle views clone these children at runtime). Edit these in the Scene view to swap models.
            var templatesRoot = new GameObject("ShipTemplates");
            templatesRoot.transform.SetParent(arenaGo.transform, false);
            var playerKingT = MakeShipTemplate("PlayerKing", $"{Root}/Prefabs/Units/king_ship.prefab", new Vector3(0f, 0.05f, -5.4f), 0f, templatesRoot.transform, "Assets/Models/BlueKing.fbx", 2.2f, "Blue");
            var enemyKingT = MakeShipTemplate("EnemyKing", $"{Root}/Prefabs/Units/king_ship.prefab", new Vector3(0f, 0.05f, 5.4f), 180f, templatesRoot.transform, "Assets/Models/RedKing.fbx", 2.2f, "Red");
            var playerFlankLT = MakeShipTemplate("PlayerFlankL", $"{Root}/Prefabs/Units/flank_ship.prefab", new Vector3(-2.45f, 0.05f, -4.55f), 0f, templatesRoot.transform);
            var playerFlankRT = MakeShipTemplate("PlayerFlankR", $"{Root}/Prefabs/Units/flank_ship.prefab", new Vector3(2.45f, 0.05f, -4.55f), 0f, templatesRoot.transform);
            var enemyFlankLT = MakeShipTemplate("EnemyFlankL", $"{Root}/Prefabs/Units/flank_ship.prefab", new Vector3(-2.45f, 0.05f, 4.55f), 180f, templatesRoot.transform);
            var enemyFlankRT = MakeShipTemplate("EnemyFlankR", $"{Root}/Prefabs/Units/flank_ship.prefab", new Vector3(2.45f, 0.05f, 4.55f), 180f, templatesRoot.transform);

            // Battle controller
            var bcGo = new GameObject("BattleController");
            var audio = bcGo.AddComponent<AudioService>();
            var bc = bcGo.AddComponent<BattleController>();
            bc.Arena = arena; bc.CameraRigComp = rig; bc.Library = library; bc.BalanceConfigAsset = balanceCfg; bc.Audio = audio;
            bc.playerMat = PrefabFactory.Mat("team_player"); bc.enemyMat = PrefabFactory.Mat("team_enemy");
            bc.ringPlayerMat = PrefabFactory.Mat("ring_player"); bc.ringEnemyMat = PrefabFactory.Mat("ring_enemy");
            bc.placementOkMat = PrefabFactory.Mat("placement_ok"); bc.placementBadMat = PrefabFactory.Mat("placement_bad");
            bc.playerKingTemplate = playerKingT; bc.enemyKingTemplate = enemyKingT;
            bc.playerFlankLTemplate = playerFlankLT; bc.playerFlankRTemplate = playerFlankRT;
            bc.enemyFlankLTemplate = enemyFlankLT; bc.enemyFlankRTemplate = enemyFlankRT;

            // Canvas + UI roots
            var canvasGo = new GameObject("Canvas");
            var canvas = canvasGo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var hubGo = new GameObject("HubRoot", typeof(RectTransform)); hubGo.transform.SetParent(canvasGo.transform, false);
            var hub = hubGo.AddComponent<HubUI>();
            var hudGo = new GameObject("BattleHudRoot", typeof(RectTransform)); hudGo.transform.SetParent(canvasGo.transform, false);
            var hud = hudGo.AddComponent<BattleHUD>();

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();

            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            gm.BalanceConfigAsset = balanceCfg; gm.TmpFont = font; gm.Controller = bc; gm.Audio = audio; gm.Hub = hub; gm.Hud = hud;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            SceneManager.SetActiveScene(scene);
        }

        private static void ConfigurePlayerSettings()
        {
            try
            {
                PlayerSettings.companyName = "PirateRoyale";
                PlayerSettings.productName = "Pirate Royale";
                PlayerSettings.defaultScreenWidth = 1080;
                PlayerSettings.defaultScreenHeight = 1920;
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                PlayerSettings.allowedAutorotateToPortrait = true;
                PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
                PlayerSettings.allowedAutorotateToLandscapeLeft = false;
                PlayerSettings.allowedAutorotateToLandscapeRight = false;
                try
                {
                    foreach (var obj in AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset"))
                    {
                        if (obj == null || obj.GetType().Name != "PlayerSettings") continue;
                        var so = new SerializedObject(obj);
                        var prop = so.FindProperty("activeInputHandler");
                        if (prop != null) { prop.intValue = 2; so.ApplyModifiedPropertiesWithoutUndo(); }
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[PirateRoyale] activeInputHandler: " + ex.Message); }
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.pirateroyale.game");
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.All;
            }
            catch (Exception ex) { Debug.LogWarning($"[PirateRoyale] PlayerSettings partly skipped: {ex.Message}"); }
        }
    }
}
