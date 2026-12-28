
using System.Collections.Generic;
using PirateRoyale.Core;
using PirateRoyale.Data;
using UnityEngine;

namespace PirateRoyale.View
{
    /// <summary>
    /// Renders arena dressing, pooled projectiles/waves/effect rings,
    /// beacon state and the placement ring.
    /// </summary>
    public class ArenaView : MonoBehaviour
    {
        public static Vector3 ToUnity(float htmlX, float htmlZ)
        {
            return new Vector3(htmlX * 0.01f, 0f, -htmlZ * 0.01f);
        }

        public static void ToHtml(Vector3 u, out float x, out float z)
        {
            x = u.x * 100f;
            z = -u.z * 100f;
        }

        [Header("Scene refs (wired by Editor builder)")]
        public Transform beaconCrystal;
        public Renderer beaconRingRenderer;
        public Renderer beaconCrystalRenderer;
        public Transform palmLeft, palmRight;
        public GameObject placementRing;
        public GameObject projectilePrefab;
        public GameObject wavePrefab;
        public GameObject ringFxPrefab;
        [Tooltip("Generate side mountains/trees/bushes procedurally at runtime (DecorateSides). Turn OFF after running PirateRoyale > Build Editable Side Decor, which bakes them into the scene as editable objects under Arena/SideDecor.")]
        public bool generateSideDecor = true;
        [Tooltip("Optional manually-selected middle-island collision area: assign any scene object (e.g. the IslandCollideArea empty from PirateRoyale > Build Island Collide Area). Its world position = ellipse centre, its world scale = ellipse diameter in metres. When assigned, troops steer/stay out of it and cannot be placed on it (overrides BalanceConfig islandCollide* at match start). Leave empty to use the BalanceConfig values.")]
        public Transform islandCollideArea;

        [Header("Middle Island Collider — adjustable bar (live in editor + Play Mode)")]
        [Tooltip("Use the sliders below as the middle-island collision ellipse. Applied at match start AND refreshed every frame during a match, so tweaking while the game runs in the editor takes effect immediately. When OFF, BattleController falls back to islandCollideArea (if assigned) then BalanceConfig.")]
        public bool useIslandColliderSliders = true;
        [Range(0.5f, 4f)]
        [Tooltip("Island collider radius along world X, in metres. Default 2.13 fitted to the IslandGroup island mesh waterline footprint; use menu PirateRoyale > Fit Island Collider To Island Mesh after moving/rescaling the mesh.")]
        public float islandColliderRadiusX = 2.13f;
        [Range(0.3f, 3f)]
        [Tooltip("Island collider radius along world Z, in metres (default 1.24, fitted to the island mesh).")]
        public float islandColliderRadiusZ = 1.24f;
        [Tooltip("Island collider centre in world metres (x, z). Default (0.15, 0) = island mesh footprint centre.")]
        public Vector2 islandColliderCentre = new Vector2(0.15f, -0.07f);
        [Range(0f, 1f)]
        [Tooltip("Extra steering margin (metres) outside the collider radii where troops start deflecting around the island.")]
        public float islandAvoidMarginM = 0.18f;
        [Tooltip("Show the translucent ellipse disc + gizmo (overrides the gizmo/collider visual only, collision always applies).")]
        public bool showIslandCollider = true;

        /// <summary>Effective collider ellipse centre/radii in HTML units
        /// from the inspector sliders.</summary>
        public float IslandColliderCxHtml => islandColliderCentre.x * 100f;
        public float IslandColliderCzHtml => -islandColliderCentre.y * 100f;
        public float IslandColliderRxHtml => islandColliderRadiusX * 100f;
        public float IslandColliderRzHtml => islandColliderRadiusZ * 100f;

        /// <summary>Writes the slider ellipse into a balance (no-op when
        /// the sliders are disabled). Called at match start and every
        /// frame in Play Mode so editor tweaks apply live.</summary>
        public void ApplyIslandColliderSliders(BalanceData bal)
        {
            if (bal == null || !useIslandColliderSliders) return;
            bal.IslandCollideCx = IslandColliderCxHtml;
            bal.IslandCollideCz = IslandColliderCzHtml;
            bal.IslandCollideRx = IslandColliderRxHtml;
            bal.IslandCollideRz = IslandColliderRzHtml;
            bal.IslandAvoidMargin = islandAvoidMarginM * 100f;
            SetIslandCollideForGizmo(bal);
        }

        // Effective collide ellipse (HTML units) for the editor gizmo,
        // refreshed from the active balance at match start / slider edits.
        private float _gizmoCx = 15f, _gizmoCz = 7f, _gizmoRx = 213f, _gizmoRz = 124f, _gizmoMargin = 18f;

        // Visual child (ellipse disc + prism MeshCollider) synced from the
        // sliders, plus the last-applied slider tuple for live-change checks.
        private Transform _islandColliderVisual;
        private float _appliedRx = -1f, _appliedRz = -1f, _appliedCx, _appliedCz, _appliedMargin = -1f;
        private bool _appliedShow = true;
        private static Mesh s_islandPrismMesh;

        private void OnValidate()
        {
            islandColliderRadiusX = Mathf.Clamp(islandColliderRadiusX, 0.1f, 10f);
            islandColliderRadiusZ = Mathf.Clamp(islandColliderRadiusZ, 0.1f, 10f);
            islandAvoidMarginM = Mathf.Clamp01(islandAvoidMarginM);
            _gizmoCx = IslandColliderCxHtml;
            _gizmoCz = IslandColliderCzHtml;
            _gizmoRx = IslandColliderRxHtml;
            _gizmoRz = IslandColliderRzHtml;
            _gizmoMargin = islandAvoidMarginM * 100f;
            // Sync an existing visual only: creating objects inside
            // OnValidate is unsafe on scene load (Awake / the editor menu
            // create it; the gizmo above always tracks the sliders).
            if (_islandColliderVisual == null)
                _islandColliderVisual = transform.Find("IslandCollideArea");
            if (_islandColliderVisual != null)
                SyncIslandColliderVisual();
        }

        /// <summary>Creates/updates the island ellipse footprint object
        /// (MeshFilter + MeshCollider prism, no renderer/material) from the
        /// slider values. Safe to call in the editor and at runtime.</summary>
        public void SyncIslandColliderVisual()
        {
            if (_islandColliderVisual == null)
            {
                var existing = transform.Find("IslandCollideArea");
                if (existing != null) _islandColliderVisual = existing;
            }
            if (_islandColliderVisual == null)
            {
                var go = new GameObject("IslandCollideArea");
                go.transform.SetParent(transform, false);
                // No renderer and no material on purpose: the footprint is
                // invisible in game; the Scene-view gizmo is the only visual.
                go.AddComponent<MeshFilter>().sharedMesh = IslandPrismMesh();
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = IslandPrismMesh();
                _islandColliderVisual = go.transform;
            }

            // No material/renderer on the footprint (older scenes may have
            // one baked in): strip it so nothing renders and no material
            // is included in the scene.
            var visRend = _islandColliderVisual.GetComponent<MeshRenderer>();
            if (visRend != null)
            {
                if (Application.isPlaying) Destroy(visRend);
                else DestroyImmediate(visRend);
            }

            _islandColliderVisual.position = new Vector3(
                islandColliderCentre.x, 0.02f, islandColliderCentre.y);
            _islandColliderVisual.rotation = Quaternion.identity;
            _islandColliderVisual.localScale = new Vector3(
                Mathf.Max(0.01f, islandColliderRadiusX * 2f), 0.06f,
                Mathf.Max(0.01f, islandColliderRadiusZ * 2f));
            _islandColliderVisual.gameObject.SetActive(showIslandCollider);

            _appliedRx = islandColliderRadiusX;
            _appliedRz = islandColliderRadiusZ;
            _appliedCx = islandColliderCentre.x;
            _appliedCz = islandColliderCentre.y;
            _appliedMargin = islandAvoidMarginM;
            _appliedShow = showIslandCollider;
        }

        private bool IslandColliderSlidersChanged =>
            !Mathf.Approximately(_appliedRx, islandColliderRadiusX) ||
            !Mathf.Approximately(_appliedRz, islandColliderRadiusZ) ||
            !Mathf.Approximately(_appliedCx, islandColliderCentre.x) ||
            !Mathf.Approximately(_appliedCz, islandColliderCentre.y) ||
            !Mathf.Approximately(_appliedMargin, islandAvoidMarginM) ||
            _appliedShow != showIslandCollider;

        /// <summary>Unit ellipse prism (radius 1 in XZ, height 1) scaled to
        /// the collider radii — gives the island a real Unity collider
        /// matching the sim ellipse footprint.</summary>
        private static Mesh IslandPrismMesh()
        {
            if (s_islandPrismMesh != null) return s_islandPrismMesh;
            const int seg = 40;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            // centre top/bottom fans + side quad strip
            int topC = 0, botC = 1;
            verts.Add(new Vector3(0f, 1f, 0f));
            verts.Add(new Vector3(0f, 0f, 0f));
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a), 1f, Mathf.Sin(a))); // 2.. top ring
            }
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a))); // bottom ring
            }
            int top0 = 2, bot0 = 2 + seg + 1;
            for (int i = 0; i < seg; i++)
            {
                tris.Add(topC); tris.Add(top0 + i); tris.Add(top0 + i + 1);
                tris.Add(botC); tris.Add(bot0 + i + 1); tris.Add(bot0 + i);
                tris.Add(top0 + i); tris.Add(bot0 + i); tris.Add(bot0 + i + 1);
                tris.Add(top0 + i); tris.Add(bot0 + i + 1); tris.Add(top0 + i + 1);
            }
            s_islandPrismMesh = new Mesh { name = "IslandColliderPrism" };
            s_islandPrismMesh.vertices = verts.ToArray();
            s_islandPrismMesh.triangles = tris.ToArray();
            s_islandPrismMesh.RecalculateNormals();
            s_islandPrismMesh.RecalculateBounds();
            return s_islandPrismMesh;
        }

        private readonly List<MeshCollider> _islandColliders = new List<MeshCollider>();
        private bool _islandCollidersResolved;

        /// <summary>Ensures the IslandGroup island meshes have MeshColliders
        /// (added at runtime if the scene lacks them) and caches them for
        /// surface-height raycasts.</summary>
        public void EnsureIslandMeshColliders()
        {
            if (_islandCollidersResolved) return;
            _islandCollidersResolved = true;
            foreach (var mf in FindObjectsByType<MeshFilter>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var t = mf.transform;
                if (t.name != "Island" || t.parent == null || t.parent.name != "IslandGroup")
                    continue;
                var mc = t.GetComponent<MeshCollider>();
                if (mc == null)
                {
                    mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
                _islandColliders.Add(mc);
            }
        }

        /// <summary>Island mesh surface height (Unity Y) at a world XZ point
        /// via downward raycast against the IslandGroup island colliders.
        /// Returns false off-island / when no island collider exists.</summary>
        public bool TryGetIslandHeight(float unityX, float unityZ, out float y)
        {
            EnsureIslandMeshColliders();
            y = 0f;
            var ray = new Ray(new Vector3(unityX, 10f, unityZ), Vector3.down);
            bool found = false;
            foreach (var mc in _islandColliders)
            {
                if (mc == null) continue;
                if (mc.Raycast(ray, out var hit, 20f) && (!found || hit.point.y > y))
                {
                    y = hit.point.y;
                    found = true;
                }
            }
            return found;
        }

        public void SetIslandCollideForGizmo(BalanceData bal)
        {
            if (bal == null) return;
            _gizmoCx = bal.IslandCollideCx;
            _gizmoCz = bal.IslandCollideCz;
            _gizmoRx = bal.IslandCollideRx;
            _gizmoRz = bal.IslandCollideRz;
            _gizmoMargin = bal.IslandAvoidMargin;
        }

        private void OnDrawGizmosSelected()
        {
            // Cyan = hard collision ellipse, pale cyan = steering ellipse.
            DrawEllipseGizmo(_gizmoCx, _gizmoCz, _gizmoRx, _gizmoRz, new Color(0f, 0.9f, 1f, 0.9f));
            DrawEllipseGizmo(_gizmoCx, _gizmoCz,
                _gizmoRx + _gizmoMargin, _gizmoRz + _gizmoMargin,
                new Color(0f, 0.9f, 1f, 0.3f));
        }

        private void DrawEllipseGizmo(float cxHtml, float czHtml, float rxHtml, float rzHtml, Color color)
        {
            var centre = ToUnity(cxHtml, czHtml);
            centre.y = 0.12f;
            float rx = rxHtml * 0.01f, rz = rzHtml * 0.01f;
            Gizmos.color = color;
            const int seg = 48;
            Vector3 prev = centre + new Vector3(rx, 0f, 0f);
            for (int i = 1; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                var p = centre + new Vector3(Mathf.Cos(a) * rx, 0f, Mathf.Sin(a) * rz);
                Gizmos.DrawLine(prev, p);
                prev = p;
            }
        }

        private readonly List<GameObject> _projPool = new List<GameObject>();
        private readonly List<GameObject> _wavePool = new List<GameObject>();

        private Material _beaconMat;
        private float _waveTime;

        // ----------------------------------------------------
        // LOCKED-AREA BLINK (invalid deploy feedback)
        // ----------------------------------------------------

        private const float LockedBlinkDuration = 2f;
        private const float LockedBlinkRate = 5f; // on/off cycles per second
        private readonly List<GameObject> _lockedBlinkPool = new List<GameObject>();
        private Material _lockedBlinkMat;
        private float _lockedBlinkT;

        /// <summary>True while the locked-area blink overlay is showing.</summary>
        public bool LockedAreaBlinking => _lockedBlinkT > 0f;

        /// <summary>How many locked-area rectangles the current blink shows.</summary>
        public int ActiveLockedBlinkCount { get; private set; }

        /// <summary>Marks the given non-accessible html rects (centre x/z,
        /// size w/d in HTML units) with a transparent red overlay blinking
        /// for 2 seconds, then hides it. Replaces the invalid-deploy toast
        /// for locked deployment pockets.</summary>
        public void ShowLockedAreaBlink(IReadOnlyList<Vector4> htmlRects)
        {
            if (htmlRects == null || htmlRects.Count == 0)
                return;

            EnsureLockedBlinkPool(htmlRects.Count);

            for (int i = 0; i < _lockedBlinkPool.Count; i++)
                _lockedBlinkPool[i].SetActive(i < htmlRects.Count);

            for (int i = 0; i < htmlRects.Count; i++)
            {
                var r = htmlRects[i];
                var go = _lockedBlinkPool[i];
                var pos = ToUnity(r.x, r.y);
                // Raised well above the wave swell and thick enough to read
                // at the tilt camera's grazing angle (a thin ground quad at
                // y=0.06 was submerged/foreshortened to invisibility).
                pos.y = 0.12f;
                go.transform.position = pos;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = new Vector3(
                    Mathf.Max(0.01f, r.z * 0.01f), 0.12f, Mathf.Max(0.01f, r.w * 0.01f));
            }

            ActiveLockedBlinkCount = htmlRects.Count;
            _lockedBlinkT = LockedBlinkDuration;
            SetLockedBlinkVisible(true);
        }

        private void EnsureLockedBlinkPool(int count)
        {
            if (_lockedBlinkMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                _lockedBlinkMat = new Material(sh)
                {
                    color = new Color(1f, 0.12f, 0.08f, 0.5f),
                    renderQueue = 3000
                };
                // Set blend state explicitly: flipping _Surface at runtime
                // does not switch the pass blend mode, which can leave the
                // material opaque or wrongly blended depending on defaults.
                if (_lockedBlinkMat.HasProperty("_Surface"))
                    _lockedBlinkMat.SetFloat("_Surface", 1f);
                if (_lockedBlinkMat.HasProperty("_SrcBlend"))
                    _lockedBlinkMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_lockedBlinkMat.HasProperty("_DstBlend"))
                    _lockedBlinkMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (_lockedBlinkMat.HasProperty("_ZWrite"))
                    _lockedBlinkMat.SetFloat("_ZWrite", 0f);
                _lockedBlinkMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            while (_lockedBlinkPool.Count < count)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "LockedAreaBlink";
                go.transform.SetParent(transform, false);
                var rend = go.GetComponent<Renderer>();
                if (rend != null)
                {
                    rend.sharedMaterial = _lockedBlinkMat;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                }
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                go.SetActive(false);
                _lockedBlinkPool.Add(go);
            }
        }

        private void SetLockedBlinkVisible(bool visible)
        {
            for (int i = 0; i < ActiveLockedBlinkCount && i < _lockedBlinkPool.Count; i++)
                _lockedBlinkPool[i].SetActive(visible);
        }

        private void UpdateLockedBlink(float dt)
        {
            if (_lockedBlinkT <= 0f)
                return;

            _lockedBlinkT -= dt;
            if (_lockedBlinkT <= 0f)
            {
                _lockedBlinkT = 0f;
                SetLockedBlinkVisible(false);
                ActiveLockedBlinkCount = 0;
                return;
            }

            float elapsed = LockedBlinkDuration - _lockedBlinkT;
            bool on = Mathf.FloorToInt(elapsed * LockedBlinkRate) % 2 == 0;
            SetLockedBlinkVisible(on);
        }

        private struct Fx
        {
            public GameObject Go;
            public float Age, Dur, FromR, ToR;
            public Renderer Rend;
        }

        private readonly List<Fx> _fx = new List<Fx>();
        private readonly List<GameObject> _fxPool = new List<GameObject>();

        private MaterialPropertyBlock _mpb;

        private static Material s_rockMat, s_rockDarkMat;
        private static Material s_snowMat, s_leafMat;
        private static Material s_leafDarkMat, s_trunkMat;
        private static Mesh s_coneMesh;
        private static Mesh s_waterMesh;

        private bool _decorated;
        private Transform _islandFoam;
        private Vector3 _islandFoamBaseScale;

        private static Material DecoMat(ref Material slot, Color c)
        {
            if (slot != null) return slot;

            var sh = Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Standard");

            slot = new Material(sh);

            if (slot.HasProperty("_BaseColor"))
                slot.SetColor("_BaseColor", c);

            if (slot.HasProperty("_Color"))
                slot.SetColor("_Color", c);

            return slot;
        }

        private static Mesh ConeMesh()
        {
            if (s_coneMesh != null) return s_coneMesh;

            const int seg = 10;

            var verts = new List<Vector3>
            {
                new Vector3(0, 0.5f, 0)
            };

            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;

                verts.Add(new Vector3(
                    Mathf.Cos(a) * 0.5f,
                    -0.5f,
                    Mathf.Sin(a) * 0.5f
                ));
            }

            int bc = verts.Count;
            verts.Add(new Vector3(0, -0.5f, 0));

            var tris = new List<int>();

            for (int i = 0; i < seg; i++)
            {
                tris.Add(0);
                tris.Add(1 + i + 1);
                tris.Add(1 + i);

                tris.Add(bc);
                tris.Add(1 + i);
                tris.Add(1 + i + 1);
            }

            s_coneMesh = new Mesh
            {
                name = "DecoCone",
                vertices = verts.ToArray(),
                triangles = tris.ToArray()
            };

            s_coneMesh.RecalculateNormals();

            return s_coneMesh;
        }

        private GameObject DecoPart(
            PrimitiveType type,
            Vector3 pos,
            Vector3 scale,
            Material mat,
            float rotY = 0f)
        {
            GameObject go;

            if (type == PrimitiveType.Cube)
            {
                go = new GameObject("DecoCone");
                go.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
                go.AddComponent<MeshRenderer>();
            }
            else
            {
                go = GameObject.CreatePrimitive(type);
            }

            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = scale;

            var r = go.GetComponent<Renderer>();

            if (r != null)
            {
                if (mat != null)
                    r.sharedMaterial = mat;

                r.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var col = go.GetComponent<Collider>();

            if (col != null)
                Destroy(col);

            return go;
        }

        private void DecoTree(float x, float z, float s, System.Random rng)
        {
            float tx = x + (float)(rng.NextDouble() - 0.5) * 0.3f;

            DecoPart(
                PrimitiveType.Cylinder,
                new Vector3(tx, 0.32f * s, z),
                new Vector3(0.09f * s, 0.65f * s, 0.09f * s),
                DecoMat(ref s_trunkMat, new Color(0.4f, 0.26f, 0.15f))
            );

            var leaf = DecoMat(
                ref s_leafMat,
                new Color(0.16f, 0.52f, 0.26f)
            );

            var leafD = DecoMat(
                ref s_leafDarkMat,
                new Color(0.1f, 0.4f, 0.2f)
            );

            DecoPart(
                PrimitiveType.Sphere,
                new Vector3(tx, 0.85f * s, z),
                new Vector3(0.75f * s, 0.65f * s, 0.75f * s),
                leaf
            );

            DecoPart(
                PrimitiveType.Sphere,
                new Vector3(tx + 0.28f * s, 0.68f * s, z + 0.15f * s),
                new Vector3(0.5f * s, 0.42f * s, 0.5f * s),
                leafD
            );

            DecoPart(
                PrimitiveType.Sphere,
                new Vector3(tx - 0.26f * s, 0.7f * s, z - 0.12f * s),
                new Vector3(0.48f * s, 0.4f * s, 0.48f * s),
                leafD
            );
        }

        private void DecoBush(float x, float z, float s, System.Random rng)
        {
            var leaf = DecoMat(
                ref s_leafMat,
                new Color(0.16f, 0.52f, 0.26f)
            );

            var leafD = DecoMat(
                ref s_leafDarkMat,
                new Color(0.1f, 0.4f, 0.2f)
            );

            for (int i = 0; i < 3; i++)
            {
                float bx = x + (float)(rng.NextDouble() - 0.5f) * 0.5f * s;
                float bz = z + (float)(rng.NextDouble() - 0.5f) * 0.5f * s;

                float bs = (0.4f + (float)rng.NextDouble() * 0.25f) * s;

                DecoPart(
                    PrimitiveType.Sphere,
                    new Vector3(bx, bs * 0.35f, bz),
                    new Vector3(bs, bs * 0.65f, bs),
                    i == 1 ? leafD : leaf
                );
            }
        }

        private void DecorateSides()
        {
            if (_decorated) return;

            _decorated = true;

            var rng = new System.Random(20261222);

            var rock = DecoMat(
                ref s_rockMat,
                new Color(0.47f, 0.49f, 0.54f)
            );

            var rockD = DecoMat(
                ref s_rockDarkMat,
                new Color(0.36f, 0.38f, 0.42f)
            );

            var snow = DecoMat(
                ref s_snowMat,
                new Color(0.95f, 0.97f, 1f)
            );

            for (int s = -1; s <= 1; s += 2)
            {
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

                        DecoPart(
                            PrimitiveType.Cube,
                            new Vector3(xx, mh * 0.38f, zz),
                            new Vector3(mw, mh, mw),
                            idx % 2 == 0 ? rock : rockD,
                            (float)rng.NextDouble() * 180f
                        );

                        float capH = mh * 0.36f;

                        DecoPart(
                            PrimitiveType.Cube,
                            new Vector3(
                                xx,
                                mh * 0.38f + mh * 0.5f - capH * 0.5f + 0.02f,
                                zz
                            ),
                            new Vector3(mw * 0.42f, capH, mw * 0.42f),
                            snow,
                            (float)rng.NextDouble() * 180f
                        );

                        DecoBush(xx - s * 0.7f, zz + 0.5f, 0.9f, rng);
                    }
                    else if (kind == 1)
                    {
                        DecoTree(xx, zz, 1.15f, rng);
                        DecoTree(xx - s * 0.55f, zz + 0.65f, 0.85f, rng);
                        DecoBush(xx + s * 0.4f, zz - 0.5f, 1f, rng);
                    }
                    else
                    {
                        DecoBush(xx, zz, 1.2f, rng);
                        DecoBush(xx - s * 0.6f, zz + 0.55f, 0.9f, rng);

                        float rs = 0.5f + (float)rng.NextDouble() * 0.35f;

                        DecoPart(
                            PrimitiveType.Sphere,
                            new Vector3(xx + s * 0.35f, rs * 0.3f, zz - 0.45f),
                            new Vector3(rs * 1.3f, rs * 0.75f, rs * 1.2f),
                            rockD
                        );
                    }
                }
            }
        }

        // Deployment lines are scene boxes with a shared translucent material.
        // Soften them at runtime (thinner, higher above the swell, no shadow,
        // no collider) so they read as faint markers in the water instead of
        // solid bars cutting across it. Material alpha lives in deploy_line.mat.
        private void SoftenDeployLines()
        {
            foreach (string lineName in new[] { "PlayerDeployLine", "EnemyDeployLine" })
            {
                var go = GameObject.Find(lineName);
                if (go == null) continue;
                var rend = go.GetComponent<Renderer>();
                if (rend != null) rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var t = go.transform;
                var s = t.localScale;
                s.z = 0.04f;
                t.localScale = s;
                var p = t.position;
                p.y = 0.07f;
                t.position = p;
            }
        }

        private void InitIslandFoam()
        {
            var go = GameObject.Find("IslandFoam");
            if (go == null) return;
            _islandFoam = go.transform;
            _islandFoamBaseScale = _islandFoam.localScale;
            var rend = go.GetComponent<Renderer>();
            if (rend != null) rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
        }

        private readonly List<Transform> _sideDecorGroups = new List<Transform>();
        private bool _sideDecorResolved;

        /// <summary>Index into the discovered SideDecor groups (0 = SideDecor,
        /// 1 = SideDecor_2, ...). No mode locking: the player picks the
        /// environment in the hub menu, and it applies to both modes.</summary>
        public int SelectedEnvironmentIndex { get; private set; }

        public int EnvironmentCount => ResolveSideDecorGroups().Count;

        /// <summary>Display label for menu chips, e.g. "Env 1", "Env 2".</summary>
        public string GetEnvironmentLabel(int index)
        {
            var groups = ResolveSideDecorGroups();
            if (index < 0 || index >= groups.Count)
                return "Env " + (index + 1);

            return "Env " + EnvironmentNumber(groups[index].name);
        }

        /// <summary>Shows only the selected SideDecor group, hides the rest.
        /// Groups are discovered by name (SideDecor, SideDecor_2, SideDecor_3,
        /// ...), so a new group added under Arena appears in the environment
        /// menu automatically — no code change needed. With no groups (pure
        /// procedural decor) this is a no-op.</summary>
        public void SetEnvironment(int index)
        {
            var groups = ResolveSideDecorGroups();
            if (groups.Count == 0)
                return;

            SelectedEnvironmentIndex = Mathf.Clamp(index, 0, groups.Count - 1);

            for (int i = 0; i < groups.Count; i++)
                groups[i].gameObject.SetActive(i == SelectedEnvironmentIndex);
        }

        private List<Transform> ResolveSideDecorGroups()
        {
            if (_sideDecorResolved)
                return _sideDecorGroups;

            _sideDecorResolved = true;

            foreach (Transform child in transform)
            {
                if (IsSideDecorGroup(child.name))
                    _sideDecorGroups.Add(child);
            }

            if (_sideDecorGroups.Count == 0)
            {
                // Fallback: groups placed at the scene root instead of under
                // Arena. Inactive objects must be included (hidden groups).
                foreach (var cand in FindObjectsByType<Transform>(
                             FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (cand.gameObject.scene.IsValid() && IsSideDecorGroup(cand.name))
                        _sideDecorGroups.Add(cand);
                }
            }

            _sideDecorGroups.Sort((a, b) =>
            {
                int byNumber = EnvironmentNumber(a.name).CompareTo(EnvironmentNumber(b.name));
                return byNumber != 0 ? byNumber : string.Compare(a.name, b.name, System.StringComparison.Ordinal);
            });

            return _sideDecorGroups;
        }

        private static bool IsSideDecorGroup(string groupName)
        {
            if (groupName == "SideDecor")
                return true;

            const string prefix = "SideDecor_";
            if (!groupName.StartsWith(prefix))
                return false;

            string suffix = groupName.Substring(prefix.Length);
            return suffix.Length > 0 && int.TryParse(suffix, out _);
        }

        private static int EnvironmentNumber(string groupName)
        {
            const string prefix = "SideDecor_";
            if (groupName.StartsWith(prefix) &&
                int.TryParse(groupName.Substring(prefix.Length), out int number))
                return number;

            return 1; // plain "SideDecor"
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();

            EnsureWaterSurface();

            if (generateSideDecor) DecorateSides();

            // Default backdrop is the first environment (SideDecor / Env 1);
            // the hub menu selection is applied again at battle start.
            SetEnvironment(SelectedEnvironmentIndex);

            SoftenDeployLines();
            InitIslandFoam();
            EnsureIslandMeshColliders();
            SyncIslandColliderVisual();

            if (beaconCrystalRenderer != null)
                _beaconMat = beaconCrystalRenderer.material;

            if (placementRing != null)
                placementRing.SetActive(false);

            EnsurePool(_projPool, projectilePrefab, 48);
            EnsurePool(_wavePool, wavePrefab, 4);
            EnsurePool(_fxPool, ringFxPrefab, 24);
        }

        /// <summary>
        /// The scene water starts as a simple primitive so the generated scene stays
        /// lightweight. Replace its top with a tiled grid at runtime: the water
        /// shader's vertex waves need enough vertices to read as a continuous surface.
        /// </summary>
        private void EnsureWaterSurface()
        {
            var water = GameObject.Find("Water");
            if (water == null)
                return;

            var filter = water.GetComponent<MeshFilter>();
            var renderer = water.GetComponent<MeshRenderer>();
            if (filter == null || renderer == null)
                return;

            if (s_waterMesh == null)
                s_waterMesh = BuildWaterMesh(40, 56);

            filter.sharedMesh = s_waterMesh;
            // Extend the ocean well beyond the tactical dressing so the camera
            // always resolves into open water instead of a hard rectangular edge.
            water.transform.localScale = new Vector3(40f, 1f, 120f);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // Keep the generated scene backwards-compatible while exposing the
            // complete water system as normal inspector components.
            if (water.GetComponent<WaterSurfaceController>() == null)
                water.AddComponent<WaterSurfaceController>();
            if (water.GetComponent<UnderwaterCaustics>() == null)
                water.AddComponent<UnderwaterCaustics>();
        }

        private static Mesh BuildWaterMesh(int xSegments, int zSegments)
        {
            var vertices = new Vector3[(xSegments + 1) * (zSegments + 1)];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[xSegments * zSegments * 6];

            int v = 0;
            for (int z = 0; z <= zSegments; z++)
            {
                float nz = z / (float)zSegments;
                for (int x = 0; x <= xSegments; x++, v++)
                {
                    float nx = x / (float)xSegments;
                    vertices[v] = new Vector3(nx - 0.5f, 0f, nz - 0.5f);
                    normals[v] = Vector3.up;
                    uvs[v] = new Vector2(nx, nz);
                }
            }

            int t = 0;
            for (int z = 0; z < zSegments; z++)
            {
                for (int x = 0; x < xSegments; x++)
                {
                    int a = z * (xSegments + 1) + x;
                    int b = a + 1;
                    int c = a + xSegments + 1;
                    int d = c + 1;
                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = b;
                    triangles[t++] = b;
                    triangles[t++] = c;
                    triangles[t++] = d;
                }
            }

            var mesh = new Mesh { name = "ProceduralWaterSurface" };
            mesh.indexFormat = vertices.Length > 65535
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void EnsurePool(
            List<GameObject> pool,
            GameObject prefab,
            int count)
        {
            if (prefab == null) return;

            for (int i = 0; i < count; i++)
            {
                var go = Instantiate(prefab, transform);
                go.SetActive(false);
                pool.Add(go);
            }
        }

        private GameObject Take(
            List<GameObject> pool,
            GameObject prefab,
            ref int idx)
        {
            if (idx < pool.Count)
            {
                var go = pool[idx++];
                go.SetActive(true);
                return go;
            }

            if (prefab == null)
                return null;

            var n = Instantiate(prefab, transform);

            pool.Add(n);
            idx++;

            return n;
        }

        public void UpdateArena(float dt)
        {
            _waveTime += dt;

            // Live editor tweaks: slider edits during Play Mode re-sync
            // the collider visual/gizmo immediately (OnValidate does not
            // reliably fire for Play Mode inspector edits).
            if (IslandColliderSlidersChanged)
            {
                _gizmoCx = IslandColliderCxHtml;
                _gizmoCz = IslandColliderCzHtml;
                _gizmoRx = IslandColliderRxHtml;
                _gizmoRz = IslandColliderRzHtml;
                _gizmoMargin = islandAvoidMarginM * 100f;
                SyncIslandColliderVisual();
            }

            float sway = Mathf.Sin(_waveTime * 2.4f) * 3f;

            if (palmLeft != null)
                palmLeft.rotation = Quaternion.Euler(0f, 0f, sway);

            if (palmRight != null)
                palmRight.rotation = Quaternion.Euler(0f, 0f, -sway);

            if (beaconCrystal != null)
            {
                beaconCrystal.Rotate(0f, 60f * dt, 0f, Space.Self);

                var p = beaconCrystal.position;
                p.y = 0.55f + Mathf.Sin(_waveTime * 2f) * 0.06f;

                beaconCrystal.position = p;
            }

            // Gentle lap pulse on the island foam disc (the shader also draws
            // an animated foam ring at the sand edge).
            if (_islandFoam != null)
            {
                float pulse = 1f + Mathf.Sin(_waveTime * 1.4f) * 0.045f;
                _islandFoam.localScale = new Vector3(
                    _islandFoamBaseScale.x * pulse, _islandFoamBaseScale.y,
                    _islandFoamBaseScale.z * pulse);
                var fp = _islandFoam.position;
                fp.y = 0.05f + Mathf.Sin(_waveTime * 1.1f) * 0.012f;
                _islandFoam.position = fp;
            }

            UpdateFx(dt);
            UpdateTracers(dt);
            UpdatePuffs(dt);
            UpdateFallingBombs(dt);
            UpdateCannonballs(dt);
            UpdateSplashes(dt);
            UpdateFireBreaths(dt);
            UpdateLockedBlink(dt);
        }

        public void SyncBeacon(Side? owner)
        {
            Color c = owner == Side.Player
                ? new Color(0.22f, 0.74f, 0.97f)
                : owner == Side.Enemy
                    ? new Color(0.97f, 0.44f, 0.44f)
                    : new Color(0.98f, 0.80f, 0.08f);

            if (_beaconMat != null)
                _beaconMat.color = c;

            if (beaconRingRenderer != null &&
                beaconRingRenderer.material != null)
            {
                beaconRingRenderer.material.color = c;
            }
        }

        public void EnsurePools()
        {
            if (_projPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_projPool, projectilePrefab, 48);

            if (_wavePool.Count == 0 && wavePrefab != null)
                EnsurePool(_wavePool, wavePrefab, 4);

            if (_fxPool.Count == 0 && ringFxPrefab != null)
                EnsurePool(_fxPool, ringFxPrefab, 24);

            if (_tracerPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_tracerPool, projectilePrefab, 16);

            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 48);

            if (_bombPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_bombPool, projectilePrefab, 12);

            if (projectilePrefab == null)
            {
                Debug.LogWarning(
                    "[ArenaView] projectilePrefab is null. " +
                    "Check BattleController.Library assignment."
                );
            }
        }

        public int ActiveEffectsCount
        {
            get
            {
                int n = _tracers.Count + _puffs.Count + _droplets.Count + _crowns.Count + _fallingBombs.Count + _cannonballs.Count + _fireBreaths.Count;

                foreach (var g in _projPool)
                {
                    if (g.activeSelf)
                        n++;
                }

                return n;
            }
        }

        public void SyncProjectiles(MatchSim sim, BalanceData bal)
        {
            if (_projPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_projPool, projectilePrefab, 48);

            int idx = 0;
            int glowIdx = 0;
            int fireTailIdx = 0;
            int jellyGlowIdx = 0;
            int jellyBellIdx = 0;
            int jellyTentIdx = 0;

            foreach (var p in sim.Projectiles)
            {
                var go = Take(_projPool, projectilePrefab, ref idx);

                if (go == null)
                    continue;

                var pos = ToUnity(p.X, p.Z);

                if (p.SpellKind == SpellProjKind.Anchor ||
                    p.SpellKind == SpellProjKind.Keg)
                {
                    float total = bal != null && bal.FixSpellFallDelay
                        ? bal.SpellFallDelay
                        : 0.4f;

                    float k = total > 0f
                        ? Mathf.Clamp01(p.FallT / total)
                        : 0f;

                    pos.y = 0.15f + 2.1f * k;

                    go.transform.localScale = Vector3.one * 2.2f;
                    go.transform.rotation =
                        Quaternion.Euler(20f, _waveTime * 40f, 0f);
                }
                else if (p.SpellKind == SpellProjKind.KrakenTentacle)
                {
                    pos.y = 0.5f;

                    float s = 1f + Mathf.Sin(_waveTime * 10f + p.Tx) * 0.15f;

                    go.transform.localScale =
                        new Vector3(1f, 1.1f * s, 1f);

                    go.transform.rotation = Quaternion.identity;
                }
                else if (p.ColorKey == "fireball")
                {
                    // Broadside shell: hot core ball + glowing fire head
                    // halo at the front + ember trail puffs.
                    pos.y = 0.45f;
                    if (TryGetIslandHeight(pos.x, pos.z, out var fbIslH))
                        pos.y = Mathf.Max(pos.y, fbIslH + 0.12f);
                    go.transform.localScale = Vector3.one * 2.04f;
                    float fdx = (p.Tx - p.X) / 100f;
                    float fdz = -(p.Tz - p.Z) / 100f;
                    float flen = Mathf.Sqrt(fdx * fdx + fdz * fdz);
                    float fyaw = Mathf.Atan2(fdx, fdz) * Mathf.Rad2Deg;
                    go.transform.rotation = Quaternion.Euler(0f, fyaw, 0f);
                    go.transform.position = pos;
                    SetProjColor(go, p);

                    if (_fireGlowPool.Count == 0 && projectilePrefab != null)
                        EnsurePool(_fireGlowPool, projectilePrefab, 16);
                    var glow = Take(_fireGlowPool, projectilePrefab, ref glowIdx);
                    if (glow != null)
                    {
                        var gr = glow.GetComponentInChildren<Renderer>();
                        if (gr != null) gr.sharedMaterial = FireGlowMat();
                        Vector3 dirU = flen > 0.0001f
                            ? new Vector3(fdx / flen, 0f, fdz / flen) : Vector3.forward;
                        glow.transform.position = pos + dirU * 0.10f;
                        glow.transform.rotation = Quaternion.Euler(0f, fyaw, 0f);
                        glow.transform.localScale = new Vector3(2.6f, 2.6f, 3.4f);
                    }
                    if ((Time.frameCount + idx) % 5 == 0)
                        SpawnBlastPuff(pos, s_spark, life: 0.32f, startScale: 0.3f,
                            grow: 0.2f, rise: 0.12f, drift: Vector3.zero);
                    continue;
                }
                else if (p.Kind == ProjKind.Arrow)
                {
                    // Arrow/bolt: elongated dart oriented along its flight
                    // (HTML target delta -> Unity yaw), steel-shaft tint.
                    pos.y = 0.42f;
                    go.transform.localScale = new Vector3(0.45f, 0.45f, 3.4f);
                    float dxU = (p.Tx - p.X) / 100f;
                    float dzU = -(p.Tz - p.Z) / 100f;
                    float yaw = Mathf.Atan2(dxU, dzU) * Mathf.Rad2Deg;
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                }
                else if (p.Kind == ProjKind.WaterJelly)
                {
                    // Polished water jelly (Shark Dragon anti-air / anti-island):
                    // a layered living shot — bright core (this pooled ball) +
                    // translucent pulsing bell dome + soft halo + five trailing
                    // tentacles + a small bubble trail. The bell contracts and
                    // relaxes (jellyfish swim cycle) and tilts into its flight.
                    float jdx = (p.Tx - p.X) / 100f;
                    float jdz = -(p.Tz - p.Z) / 100f;
                    float jlen = Mathf.Sqrt(jdx * jdx + jdz * jdz);
                    Vector3 fwd = jlen > 0.0001f
                        ? new Vector3(jdx / jlen, 0f, jdz / jlen)
                        : Vector3.forward;
                    Vector3 side = new Vector3(-fwd.z, 0f, fwd.x);
                    float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    float phase = _waveTime * 9f + p.Tx * 0.013f + p.Tz * 0.021f;
                    float contract = Mathf.Sin(phase); // -1..1 swim pulse

                    pos.y = 0.72f + 0.05f * contract;

                    EnsureJellyPools();

                    // Core: bright inner ball, pulses opposite the bell.
                    go.transform.position = pos + Vector3.up * 0.02f + fwd * 0.10f;
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    float corePulse = 1f - 0.16f * contract;
                    go.transform.localScale = new Vector3(
                        2.3f * corePulse, 2.0f * (1f + 0.12f * contract), 2.3f * corePulse);
                    var coreRend = go.GetComponentInChildren<Renderer>();
                    if (coreRend != null) coreRend.sharedMaterial = JellyCoreMat();

                    // Bell: translucent dome, tilts into flight, contracts.
                    var bell = Take(_jellyBellPool, projectilePrefab, ref jellyBellIdx);
                    if (bell != null)
                    {
                        InitJellyPart(bell, JellyBellMat(), JellyBellMesh());
                        // Bell mesh is 1 m across but the prefab child ball
                        // carries a 0.12 scale, so root scale compensates.
                        float bellXZ = 6.2f * (1f - 0.10f * contract);
                        float bellY = 6.6f * (1f + 0.15f * contract);
                        bell.transform.position = pos;
                        bell.transform.rotation = Quaternion.Euler(
                            16f, yaw, Mathf.Sin(phase * 0.5f) * 7f);
                        bell.transform.localScale = new Vector3(bellXZ, bellY, bellXZ);
                    }

                    // Halo: soft outer glow, gentler than before.
                    var glow = Take(_jellyGlowPool, projectilePrefab, ref jellyGlowIdx);
                    if (glow != null)
                    {
                        InitJellyPart(glow, JellyGlowMat());
                        glow.transform.position = pos;
                        glow.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                        float halo = 5.4f * (1f + 0.08f * Mathf.Sin(phase * 0.7f));
                        glow.transform.localScale = new Vector3(halo, halo * 0.75f, halo);
                    }

                    // Tentacles: five strands trailing back-down from under
                    // the bell rim, waving with the swim pulse.
                    for (int ti = 0; ti < 5; ti++)
                    {
                        var tent = Take(_jellyTentaclePool, projectilePrefab, ref jellyTentIdx);
                        if (tent == null) break;
                        InitJellyPart(tent, JellyTentacleMat());
                        float sideOff = (ti - 2) * 0.10f;
                        float wave = Mathf.Sin(_waveTime * 11f + ti * 1.7f + phase);
                        Vector3 dir = (-fwd * 0.80f - Vector3.up * 0.50f +
                                       side * (sideOff * 2.2f + wave * 0.25f)).normalized;
                        tent.transform.position = pos + side * sideOff - fwd * 0.10f +
                                                  Vector3.down * 0.12f + dir * 0.10f;
                        tent.transform.rotation =
                            Quaternion.FromToRotation(Vector3.up, dir);
                        float tlen = 3.3f + 0.6f * Mathf.Sin(ti * 2.1f);
                        tent.transform.localScale = new Vector3(0.5f, tlen, 0.5f);
                    }

                    // Particles: bubble trail behind the bell (alternating
                    // sizes) plus sparkle motes shedding off the bell rim.
                    if ((Time.frameCount + idx) % 3 == 0)
                    {
                        float big = ((Time.frameCount + idx) / 3) % 2 == 0 ? 0.096f : 0.06f; // 0.4x bubble size
                        SpawnBlastPuff(pos - fwd * 0.35f + Vector3.down * 0.18f, s_jellyTrail,
                            life: 0.5f, startScale: big, grow: 0.2f, rise: 0.12f,
                            drift: -fwd * 0.25f);
                        // Motes shed BEHIND the bell along the flight line
                        // (mouth -> target axis), not orbiting it, so the
                        // trail stays synchronized with the jelly direction.
                        float ma = _waveTime * 7f + idx * 2.39996f;
                        var moteOff = -fwd * (0.30f + 0.12f * Mathf.Abs(Mathf.Sin(ma)))
                                      + side * (Mathf.Cos(ma) * 0.20f)
                                      + Vector3.down * (0.10f + 0.08f * Mathf.Abs(Mathf.Sin(_waveTime * 9f + idx * 1.7f)));
                        SpawnBlastPuff(pos + moteOff, s_jellySpark,
                            life: 0.32f, startScale: 0.11f, grow: 0.08f, rise: 0.22f,
                            drift: -fwd * 0.35f + Vector3.up * 0.1f);
                    }

                    continue;
                }
                else if (p.Kind == ProjKind.FireBreath)
                {
                    // Dragon Turtle fire breath projectile: blazing hot core
                    // spearhead + sculpted animated fire tail streaming along
                    // -fwd + additive fire glow aura + backward ember/smoke trail.
                    float bdx = (p.Tx - p.X) / 100f;
                    float bdz = -(p.Tz - p.Z) / 100f;
                    float blen = Mathf.Sqrt(bdx * bdx + bdz * bdz);
                    Vector3 fwd = blen > 0.0001f
                        ? new Vector3(bdx / blen, 0f, bdz / blen)
                        : Vector3.forward;
                    Vector3 side = new Vector3(-fwd.z, 0f, fwd.x);
                    float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    float pulse = 1f + 0.14f * Mathf.Sin(_waveTime * 22f + idx * 1.7f);

                    pos.y = TryGetIslandHeight(pos.x, pos.z, out var fIslH)
                        ? Mathf.Max(0.32f, fIslH + 0.28f)
                        : 0.24f;

                    EnsureFirePools();

                    // Head core: sculpted flame fireball leading the flight.
                    go.transform.position = pos;
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    go.transform.localScale = new Vector3(2.2f * pulse, 2.0f * pulse, 3.0f * pulse);
                    var headRend = go.GetComponentInChildren<Renderer>();
                    if (headRend != null) headRend.sharedMaterial = FireBreathCoreMat();

                    // Sculpted fire tail streaming behind along -fwd.
                    var tail = Take(_fireTailPool, projectilePrefab, ref fireTailIdx);
                    if (tail != null)
                    {
                        InitFirePart(tail, FireFlameOuterMat(), FireTailMesh());
                        tail.transform.position = pos - fwd * 0.04f;
                        tail.transform.rotation = Quaternion.Euler(0f, yaw, Mathf.Sin(_waveTime * 18f + idx) * 8f);
                        tail.transform.localScale = new Vector3(3.4f * pulse, 3.1f * pulse, 6.4f * pulse);
                    }

                    // Additive glow halo enveloping head + leading tail.
                    if (_fireGlowPool.Count == 0 && projectilePrefab != null)
                        EnsurePool(_fireGlowPool, projectilePrefab, 16);
                    var glow = Take(_fireGlowPool, projectilePrefab, ref glowIdx);
                    if (glow != null)
                    {
                        var gr = glow.GetComponentInChildren<Renderer>();
                        if (gr != null) gr.sharedMaterial = FireBreathGlowMat();
                        glow.transform.position = pos - fwd * 0.08f;
                        glow.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                        glow.transform.localScale = new Vector3(4.2f * pulse, 3.4f * pulse, 5.4f * pulse);
                    }

                    // Trailing sparks + dark smoke wisps behind along -fwd.
                    if ((Time.frameCount + idx) % 2 == 0)
                    {
                        float sway = Mathf.Sin(_waveTime * 27f + idx * 2.1f) * 0.12f;
                        SpawnBlastPuff(pos - fwd * 0.25f + side * sway, s_spark,
                            life: 0.28f, startScale: 0.18f, grow: 0.12f, rise: 0.35f,
                            drift: -fwd * 0.9f + side * (sway * 1.5f));
                        if ((Time.frameCount + idx) % 4 == 0)
                            SpawnBlastPuff(pos - fwd * 0.55f - side * sway, s_smokeDark,
                                life: 0.45f, startScale: 0.22f, grow: 0.45f, rise: 0.65f,
                                drift: -fwd * 0.4f);
                    }
                    continue;
                }
                else
                {
                    pos.y = p.Kind == ProjKind.Bullet ? (p.Y > 25f ? p.Y * 0.01f : 0.28f)
                          : p.Kind == ProjKind.Cannon ? 0.45f : 0.38f;

                    go.transform.localScale = Vector3.one *
                        (p.Kind == ProjKind.Bullet
                            ? 0.9f
                            : p.Kind == ProjKind.Orb ? 1.4f : 2.04f); // cannon: ~0.24 m ball (0.6x of first pass)

                    go.transform.rotation = Quaternion.identity;
                }

                // Projectiles flying over the island (e.g. island post/mortar
                // shots from the dome) ride above the mesh surface instead
                // of clipping through the rock slope at fixed height.
                if (TryGetIslandHeight(pos.x, pos.z, out var islH))
                    pos.y = Mathf.Max(pos.y, islH + 0.12f);

                go.transform.position = pos;

                SetProjColor(go, p);
            }

            for (int i = idx; i < _projPool.Count; i++)
                _projPool[i].SetActive(false);

            _fireGlowActive = glowIdx;
            _fireTailActive = fireTailIdx;
            for (int i = glowIdx; i < _fireGlowPool.Count; i++)
                _fireGlowPool[i].SetActive(false);
            for (int i = fireTailIdx; i < _fireTailPool.Count; i++)
                _fireTailPool[i].SetActive(false);
            for (int i = jellyGlowIdx; i < _jellyGlowPool.Count; i++)
                _jellyGlowPool[i].SetActive(false);
            for (int i = jellyBellIdx; i < _jellyBellPool.Count; i++)
                _jellyBellPool[i].SetActive(false);
            for (int i = jellyTentIdx; i < _jellyTentaclePool.Count; i++)
                _jellyTentaclePool[i].SetActive(false);
            ActiveJellyCount = jellyBellIdx;
            ActiveJellyTentacleCount = jellyTentIdx;
        }

        private readonly List<GameObject> _fireGlowPool = new List<GameObject>();
        private readonly List<GameObject> _jellyGlowPool = new List<GameObject>();
        private readonly List<GameObject> _jellyBellPool = new List<GameObject>();
        private readonly List<GameObject> _jellyTentaclePool = new List<GameObject>();
        private readonly HashSet<GameObject> _jellyInitDone = new HashSet<GameObject>();

        /// <summary>Water-jelly bells currently shown.</summary>
        public int ActiveJellyCount { get; private set; }

        /// <summary>Water-jelly tentacle strands currently shown.</summary>
        public int ActiveJellyTentacleCount { get; private set; }

        private void EnsureJellyPools()
        {
            if (_jellyGlowPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_jellyGlowPool, projectilePrefab, 16);
            if (_jellyBellPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_jellyBellPool, projectilePrefab, 16);
            if (_jellyTentaclePool.Count == 0 && projectilePrefab != null)
                EnsurePool(_jellyTentaclePool, projectilePrefab, 80);
            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 24);
        }

        /// <summary>One-time per-object setup for pooled jelly parts:
        /// material (and bell mesh) assigned once, shadows off. Objects the
        /// generic Take() instantiates mid-flight are initialised here too.</summary>
        private void InitJellyPart(GameObject go, Material mat, Mesh mesh = null)
        {
            if (go == null || _jellyInitDone.Contains(go)) return;
            _jellyInitDone.Add(go);
            var mf = go.GetComponentInChildren<MeshFilter>();
            if (mf != null)
            {
                if (mesh != null) mf.sharedMesh = mesh;
            }
            var r = go.GetComponentInChildren<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
        private int _fireGlowActive;
        private int _fireTailActive;

        /// <summary>Glowing fire heads currently on broadside shells or fire breath.</summary>
        public int ActiveFireGlowCount => _fireGlowActive;

        /// <summary>Sculpted fire tails currently shown on FireBreath projectiles.</summary>
        public int ActiveFireTailCount => _fireTailActive;

        /// <summary>Mouth-anchored FireBreath flame jets currently roaring.</summary>
        public int ActiveFireBreathCount => _fireBreaths.Count;

        /// <summary>Returns the live world origin and forward direction of the
        /// first active Dragon Turtle fire breath jet (for sync checks).</summary>
        public bool TryGetActiveFireBreathTransform(out Vector3 origin, out Vector3 forward)
        {
            if (_fireBreaths.Count > 0)
            {
                origin = _fireBreaths[0].LastOrigin;
                forward = _fireBreaths[0].LastForward;
                return true;
            }
            origin = Vector3.zero;
            forward = Vector3.forward;
            return false;
        }

        // ----------------------------------------------------
        // DRAGON TURTLE FIRE BREATH VFX (mouth-synchronized jet,
        // procedural flame cone + tail meshes, glow + embers + smoke)
        // ----------------------------------------------------

        private readonly List<GameObject> _fireTailPool = new List<GameObject>();
        private readonly List<GameObject> _fireBreathCorePool = new List<GameObject>();
        private readonly List<GameObject> _fireBreathOuterPool = new List<GameObject>();
        private readonly List<GameObject> _fireBreathMouthGlowPool = new List<GameObject>();
        private readonly List<GameObject> _fireBreathGroundGlowPool = new List<GameObject>();
        private readonly HashSet<GameObject> _fireInitDone = new HashSet<GameObject>();

        private struct FireBreathJet
        {
            public UnitView Attacker;
            public Vector3 FallbackTarget;
            public float Age, Duration;
            public GameObject CoreGo, OuterGo, MouthGlowGo, GroundGlowGo;
            public Vector3 LastOrigin, LastForward;
        }

        private readonly List<FireBreathJet> _fireBreaths = new List<FireBreathJet>();

        private static Material s_fireFlameCoreMat;
        private static Material s_fireFlameOuterMat;
        private static Material s_fireBreathCoreBallMat;
        private static Material s_fireBreathGlowMat;
        private static Material s_fireGroundGlowMat;
        private static Mesh s_fireBreathConeMesh;
        private static Mesh s_fireTailMesh;

        private void EnsureFirePools()
        {
            if (projectilePrefab == null) return;
            if (_fireTailPool.Count == 0) EnsurePool(_fireTailPool, projectilePrefab, 16);
            if (_fireBreathCorePool.Count == 0) EnsurePool(_fireBreathCorePool, projectilePrefab, 12);
            if (_fireBreathOuterPool.Count == 0) EnsurePool(_fireBreathOuterPool, projectilePrefab, 12);
            if (_fireBreathMouthGlowPool.Count == 0) EnsurePool(_fireBreathMouthGlowPool, projectilePrefab, 12);
            if (_fireBreathGroundGlowPool.Count == 0) EnsurePool(_fireBreathGroundGlowPool, projectilePrefab, 12);
            if (_puffPool.Count == 0) EnsurePool(_puffPool, projectilePrefab, 48);
        }

        private void InitFirePart(GameObject go, Material mat, Mesh mesh = null)
        {
            if (go == null) return;
            if (!_fireInitDone.Contains(go))
            {
                _fireInitDone.Add(go);
                var mf = go.GetComponentInChildren<MeshFilter>();
                if (mf != null && mesh != null) mf.sharedMesh = mesh;
                var r = go.GetComponentInChildren<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }
            else
            {
                var r = go.GetComponentInChildren<Renderer>();
                if (r != null && r.sharedMaterial != mat) r.sharedMaterial = mat;
            }
        }

        private static Material CreateFireShaderMat(Color core, Color mid, Color tip, float speed, float noiseScale, float intensity, float wobble, float alphaBoost, bool additive)
        {
            var sh = Shader.Find("PirateRoyale/FireFlame") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            var m = new Material(sh);
            if (m.HasProperty("_CoreColor")) m.SetColor("_CoreColor", core);
            if (m.HasProperty("_MidColor")) m.SetColor("_MidColor", mid);
            if (m.HasProperty("_TipColor")) m.SetColor("_TipColor", tip);
            if (m.HasProperty("_Speed")) m.SetFloat("_Speed", speed);
            if (m.HasProperty("_NoiseScale")) m.SetFloat("_NoiseScale", noiseScale);
            if (m.HasProperty("_Intensity")) m.SetFloat("_Intensity", intensity);
            if (m.HasProperty("_Wobble")) m.SetFloat("_Wobble", wobble);
            if (m.HasProperty("_AlphaBoost")) m.SetFloat("_AlphaBoost", alphaBoost);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", mid);
            if (m.HasProperty("_Color")) m.SetColor("_Color", mid);
            m.renderQueue = additive ? 3006 : 3005;
            return m;
        }

        private static Material FireFlameCoreMat() =>
            s_fireFlameCoreMat ??= CreateFireShaderMat(
                new Color(1.0f, 0.98f, 0.78f, 0.95f),
                new Color(1.0f, 0.62f, 0.10f, 0.92f),
                new Color(0.95f, 0.25f, 0.03f, 0.85f),
                speed: 7.5f, noiseScale: 4.0f, intensity: 2.35f, wobble: 0.045f, alphaBoost: 1.35f, additive: true);

        private static Material FireFlameOuterMat() =>
            s_fireFlameOuterMat ??= CreateFireShaderMat(
                new Color(1.0f, 0.82f, 0.28f, 0.88f),
                new Color(1.0f, 0.36f, 0.03f, 0.86f),
                new Color(0.68f, 0.06f, 0.01f, 0.80f),
                speed: 5.8f, noiseScale: 4.8f, intensity: 1.65f, wobble: 0.07f, alphaBoost: 1.4f, additive: false);

        private static Material FireBreathCoreMat()
        {
            if (s_fireBreathCoreBallMat != null) return s_fireBreathCoreBallMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_fireBreathCoreBallMat = new Material(sh);
            var c = new Color(1.0f, 0.92f, 0.52f, 1.0f);
            if (s_fireBreathCoreBallMat.HasProperty("_BaseColor")) s_fireBreathCoreBallMat.SetColor("_BaseColor", c);
            if (s_fireBreathCoreBallMat.HasProperty("_Color")) s_fireBreathCoreBallMat.SetColor("_Color", c);
            return s_fireBreathCoreBallMat;
        }

        private static Material FireBreathGlowMat()
        {
            if (s_fireBreathGlowMat != null) return s_fireBreathGlowMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_fireBreathGlowMat = new Material(sh);
            var c = new Color(1.0f, 0.52f, 0.08f, 0.42f);
            if (s_fireBreathGlowMat.HasProperty("_BaseColor")) s_fireBreathGlowMat.SetColor("_BaseColor", c);
            if (s_fireBreathGlowMat.HasProperty("_Color")) s_fireBreathGlowMat.SetColor("_Color", c);
            if (s_fireBreathGlowMat.HasProperty("_Surface")) s_fireBreathGlowMat.SetFloat("_Surface", 1f);
            if (s_fireBreathGlowMat.HasProperty("_ZWrite")) s_fireBreathGlowMat.SetFloat("_ZWrite", 0f);
            if (s_fireBreathGlowMat.HasProperty("_SrcBlend")) s_fireBreathGlowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (s_fireBreathGlowMat.HasProperty("_DstBlend")) s_fireBreathGlowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            if (s_fireBreathGlowMat.HasProperty("_Cull")) s_fireBreathGlowMat.SetInt("_Cull", 0);
            s_fireBreathGlowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            s_fireBreathGlowMat.renderQueue = 3007;
            return s_fireBreathGlowMat;
        }

        private static Material FireGroundGlowMat()
        {
            if (s_fireGroundGlowMat != null) return s_fireGroundGlowMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_fireGroundGlowMat = new Material(sh);
            var c = new Color(1.0f, 0.44f, 0.06f, 0.28f);
            if (s_fireGroundGlowMat.HasProperty("_BaseColor")) s_fireGroundGlowMat.SetColor("_BaseColor", c);
            if (s_fireGroundGlowMat.HasProperty("_Color")) s_fireGroundGlowMat.SetColor("_Color", c);
            if (s_fireGroundGlowMat.HasProperty("_Surface")) s_fireGroundGlowMat.SetFloat("_Surface", 1f);
            if (s_fireGroundGlowMat.HasProperty("_ZWrite")) s_fireGroundGlowMat.SetFloat("_ZWrite", 0f);
            if (s_fireGroundGlowMat.HasProperty("_SrcBlend")) s_fireGroundGlowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (s_fireGroundGlowMat.HasProperty("_DstBlend")) s_fireGroundGlowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            s_fireGroundGlowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            s_fireGroundGlowMat.renderQueue = 3003;
            return s_fireGroundGlowMat;
        }

        /// <summary>Sculpted flame breath jet cone along +Z (0 at mouth nozzle
        /// -> 1 at flame plume tip), with 6-lobed cross-section so flames read
        /// as organic tongues rather than a rigid cylinder.</summary>
        private static Mesh FireBreathConeMesh()
        {
            if (s_fireBreathConeMesh != null) return s_fireBreathConeMesh;
            const int seg = 24;
            const int rings = 12;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings; // 0 = mouth, 1 = tip
                // Profile: narrow nozzle at mouth -> wide roaring belly -> tapered plume tip
                float env = t < 0.45f
                    ? Mathf.Lerp(0.08f, 0.36f, Mathf.SmoothStep(0f, 1f, t / 0.45f))
                    : Mathf.Lerp(0.36f, 0.02f, Mathf.Pow((t - 0.45f) / 0.55f, 1.3f));
                for (int i = 0; i <= seg; i++)
                {
                    float u = i / (float)seg;
                    float a = u * Mathf.PI * 2f;
                    float lobe = 1f + 0.16f * Mathf.Sin(a * 6f + t * 5f) * Mathf.Sin(t * Mathf.PI);
                    float r = env * lobe;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.85f, t));
                    uvs.Add(new Vector2(u, t));
                }
            }
            int row = seg + 1;
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a = j * row + i, b = a + row;
                    tris.Add(a); tris.Add(b); tris.Add(b + 1);
                    tris.Add(a); tris.Add(b + 1); tris.Add(a + 1);
                }
            }
            s_fireBreathConeMesh = new Mesh { name = "FireBreathCone" };
            s_fireBreathConeMesh.vertices = verts.ToArray();
            s_fireBreathConeMesh.uv = uvs.ToArray();
            s_fireBreathConeMesh.triangles = tris.ToArray();
            s_fireBreathConeMesh.RecalculateNormals();
            s_fireBreathConeMesh.RecalculateBounds();
            return s_fireBreathConeMesh;
        }

        /// <summary>Sculpted comet/teardrop fire tail extending backward along -Z
        /// (0 at fire head -> -1.35 at tail tip) with sinuous ribbon curve.</summary>
        private static Mesh FireTailMesh()
        {
            if (s_fireTailMesh != null) return s_fireTailMesh;
            const int seg = 18;
            const int rings = 12;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings; // 0 = head, 1 = tail tip
                float r = 0.24f * Mathf.Pow(1f - t, 0.78f) * (0.35f + 0.65f * Mathf.Sin(Mathf.Clamp01(t * 1.4f + 0.2f) * Mathf.PI * 0.65f));
                if (j == 0) r = 0.14f;
                float z = -t * 1.35f;
                for (int i = 0; i <= seg; i++)
                {
                    float u = i / (float)seg;
                    float a = u * Mathf.PI * 2f;
                    float rib = 1f + 0.18f * Mathf.Sin(a * 4f + t * 6f) * t;
                    verts.Add(new Vector3(Mathf.Cos(a) * r * rib, Mathf.Sin(a) * r * 0.85f * rib, z));
                    uvs.Add(new Vector2(u, t));
                }
            }
            int row = seg + 1;
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a = j * row + i, b = a + row;
                    tris.Add(a); tris.Add(b + 1); tris.Add(b);
                    tris.Add(a); tris.Add(a + 1); tris.Add(b + 1);
                }
            }
            s_fireTailMesh = new Mesh { name = "FireTail" };
            s_fireTailMesh.vertices = verts.ToArray();
            s_fireTailMesh.uv = uvs.ToArray();
            s_fireTailMesh.triangles = tris.ToArray();
            s_fireTailMesh.RecalculateNormals();
            s_fireTailMesh.RecalculateBounds();
            return s_fireTailMesh;
        }

        private GameObject RentInactive(List<GameObject> pool)
        {
            foreach (var g in pool)
            {
                if (!g.activeSelf) { g.SetActive(true); return g; }
            }
            return null;
        }

        /// <summary>Spawns a mouth-anchored roaring fire breath burst for the
        /// Dragon Turtle, tracking the live mouth position and forward vector
        /// every frame so flame shape, glow, tail, and mouth stay synchronized.</summary>
        public void SpawnFireBreath(UnitView attacker, Vector3 targetWorld, float txHtml, float tzHtml)
        {
            EnsureFirePools();
            var coreGo = RentInactive(_fireBreathCorePool);
            var outerGo = RentInactive(_fireBreathOuterPool);
            var mouthGlowGo = RentInactive(_fireBreathMouthGlowPool);
            var groundGlowGo = RentInactive(_fireBreathGroundGlowPool);
            if (coreGo == null && outerGo == null) return;

            InitFirePart(coreGo, FireFlameCoreMat(), FireBreathConeMesh());
            InitFirePart(outerGo, FireFlameOuterMat(), FireBreathConeMesh());
            InitFirePart(mouthGlowGo, FireBreathGlowMat());
            InitFirePart(groundGlowGo, FireGroundGlowMat());

            targetWorld.y = TryGetIslandHeight(targetWorld.x, targetWorld.z, out var islY)
                ? islY + 0.28f : 0.24f;

            var jet = new FireBreathJet
            {
                Attacker = attacker,
                FallbackTarget = targetWorld,
                Age = 0f,
                Duration = 0.62f,
                CoreGo = coreGo,
                OuterGo = outerGo,
                MouthGlowGo = mouthGlowGo,
                GroundGlowGo = groundGlowGo
            };
            PositionFireBreathJet(ref jet);
            _fireBreaths.Add(jet);
        }

        private void PositionFireBreathJet(ref FireBreathJet j)
        {
            Vector3 origin;
            Vector3 mouthFwd;
            if (j.Attacker != null && j.Attacker.gameObject.activeInHierarchy)
            {
                j.Attacker.TryGetMouthWorld(out origin, out mouthFwd);
            }
            else
            {
                origin = j.LastOrigin != Vector3.zero ? j.LastOrigin : j.FallbackTarget - Vector3.forward;
                mouthFwd = j.LastForward != Vector3.zero ? j.LastForward : Vector3.forward;
            }

            Vector3 toTarget = j.FallbackTarget - origin;
            float dist = Mathf.Clamp(new Vector2(toTarget.x, toTarget.z).magnitude, 0.75f, 1.85f);
            // Synchronize horizontal fire direction with live mouth direction,
            // tilting pitch smoothly toward the target elevation (e.g. air troops).
            Vector3 horizFwd = new Vector3(mouthFwd.x, 0f, mouthFwd.z);
            if (horizFwd.sqrMagnitude < 0.0001f) horizFwd = new Vector3(toTarget.x, 0f, toTarget.z);
            if (horizFwd.sqrMagnitude < 0.0001f) horizFwd = Vector3.forward;
            horizFwd.Normalize();
            float dy = Mathf.Clamp(toTarget.y - origin.y, -0.35f, 0.85f);
            Vector3 dir = (horizFwd * dist + Vector3.up * dy).normalized;

            j.LastOrigin = origin;
            j.LastForward = dir;

            float k = Mathf.Clamp01(j.Age / Mathf.Max(0.01f, j.Duration));
            // Quick ignition surge -> roaring hold -> clean taper off
            float reach = k < 0.22f ? Mathf.Lerp(0.32f, 1.0f, k / 0.22f)
                        : k < 0.78f ? 1.0f
                        : Mathf.Lerp(1.0f, 0.25f, (k - 0.78f) / 0.22f);
            float width = k < 0.20f ? Mathf.Lerp(0.55f, 1.05f, k / 0.20f)
                        : k < 0.78f ? 1.0f + 0.10f * Mathf.Sin(_waveTime * 28f)
                        : Mathf.Lerp(1.0f, 0.20f, (k - 0.78f) / 0.22f);

            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
            float len = dist * reach;

            // Note: projectilePrefab's child Sphere carries 0.12 local scale,
            // whereas FireBreathConeMesh is 1 m long in mesh space (multiplied
            // by 0.12 on the child). Multiply by 8.33 so 1.0 unit == 1.0 m!
            const float invChild = 1f / 0.12f;

            if (j.CoreGo != null)
            {
                j.CoreGo.transform.position = origin;
                j.CoreGo.transform.rotation = rot;
                j.CoreGo.transform.localScale = new Vector3(0.75f * width * invChild, 0.75f * width * invChild, len * 0.78f * invChild);
            }
            if (j.OuterGo != null)
            {
                j.OuterGo.transform.position = origin;
                j.OuterGo.transform.rotation = rot;
                j.OuterGo.transform.localScale = new Vector3(1.18f * width * invChild, 1.10f * width * invChild, len * invChild);
            }
            if (j.MouthGlowGo != null)
            {
                float gp = 1f + 0.20f * Mathf.Sin(_waveTime * 32f);
                j.MouthGlowGo.transform.position = origin + dir * 0.16f;
                j.MouthGlowGo.transform.rotation = rot;
                j.MouthGlowGo.transform.localScale = new Vector3(3.4f * width * gp, 3.4f * width * gp, 4.4f * width * gp);
            }
            if (j.GroundGlowGo != null)
            {
                Vector3 groundPos = origin + horizFwd * (len * 0.45f);
                groundPos.y = TryGetIslandHeight(groundPos.x, groundPos.z, out var ih) ? ih + 0.04f : 0.05f;
                j.GroundGlowGo.transform.position = groundPos;
                j.GroundGlowGo.transform.rotation = Quaternion.identity;
                j.GroundGlowGo.transform.localScale = new Vector3(6.5f * width, 0.25f, 8.5f * reach);
            }

            // Continuous spark & smoke plume shedding along the jet direction
            if (Time.frameCount % 2 == 0)
            {
                Vector3 right = Vector3.Cross(Vector3.up, horizFwd).normalized;
                float lat = Mathf.Sin(_waveTime * 23f + j.Age * 17f) * 0.14f;
                SpawnBlastPuff(origin + dir * (len * 0.35f) + right * lat, s_spark,
                    life: 0.30f, startScale: 0.14f, grow: 0.08f, rise: 0.45f,
                    drift: dir * 1.6f + right * (lat * 2f));
                if (Time.frameCount % 4 == 0)
                    SpawnBlastPuff(origin + dir * (len * 0.85f), s_smokeDark,
                        life: 0.55f, startScale: 0.26f, grow: 0.55f, rise: 0.85f,
                        drift: dir * 0.5f);
            }
        }

        private void UpdateFireBreaths(float dt)
        {
            for (int i = _fireBreaths.Count - 1; i >= 0; i--)
            {
                var j = _fireBreaths[i];
                j.Age += dt;
                if (j.Age >= j.Duration)
                {
                    if (j.CoreGo != null) j.CoreGo.SetActive(false);
                    if (j.OuterGo != null) j.OuterGo.SetActive(false);
                    if (j.MouthGlowGo != null) j.MouthGlowGo.SetActive(false);
                    if (j.GroundGlowGo != null) j.GroundGlowGo.SetActive(false);
                    _fireBreaths.RemoveAt(i);
                    continue;
                }
                PositionFireBreathJet(ref j);
                _fireBreaths[i] = j;
            }
        }

        /// <summary>Fiery burst when a FireBreath projectile impacts its target.</summary>
        public void SpawnFireBreathImpact(Vector3 pos, float radiusM)
        {
            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 48);
            float r = Mathf.Clamp(radiusM, 0.35f, 1.1f);
            pos.y = Mathf.Max(0.25f, pos.y);
            SpawnBlastPuff(pos, s_blastFlash, life: 0.26f, startScale: r * 0.65f,
                grow: r * 2.2f, rise: 0.5f, drift: Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 2.39996f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                SpawnBlastPuff(pos + dir * 0.08f, s_spark,
                    life: 0.38f, startScale: 0.16f, grow: 0.22f, rise: 1.2f,
                    drift: dir * (0.7f + 0.3f * Mathf.Abs(Mathf.Sin(i * 3.1f))));
            }
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.57f + 0.3f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                SpawnBlastPuff(pos + dir * 0.15f, s_smokeDark,
                    life: 0.7f, startScale: r * 0.38f, grow: r * 0.7f, rise: 0.75f,
                    drift: dir * 0.25f);
            }
        }

        private static Material s_fireGlowMat;

        private static Material FireGlowMat()
        {
            if (s_fireGlowMat != null) return s_fireGlowMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_fireGlowMat = new Material(sh);
            var c = new Color(1f, 0.5f, 0.12f, 0.5f);
            if (s_fireGlowMat.HasProperty("_BaseColor")) s_fireGlowMat.SetColor("_BaseColor", c);
            if (s_fireGlowMat.HasProperty("_Color")) s_fireGlowMat.SetColor("_Color", c);
            if (s_fireGlowMat.HasProperty("_Surface")) s_fireGlowMat.SetFloat("_Surface", 1f);
            if (s_fireGlowMat.HasProperty("_Blend")) s_fireGlowMat.SetFloat("_Blend", 0f);
            if (s_fireGlowMat.HasProperty("_ZWrite")) s_fireGlowMat.SetFloat("_ZWrite", 0);
            if (s_fireGlowMat.HasProperty("_Cull")) s_fireGlowMat.SetInt("_Cull", 0);
            s_fireGlowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            s_fireGlowMat.renderQueue = 3002;
            return s_fireGlowMat;
        }

        private static Material s_jellyBellMat;

        private static Material JellyBellMat()
        {
            if (s_jellyBellMat != null) return s_jellyBellMat;
            // Lit (not Unlit) so the dome shades like a 3D creature bell
            // instead of a flat cyan disc.
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            s_jellyBellMat = new Material(sh);
            var c = new Color(0.02f, 0.50f, 1f, 0.66f);
            if (s_jellyBellMat.HasProperty("_BaseColor")) s_jellyBellMat.SetColor("_BaseColor", c);
            if (s_jellyBellMat.HasProperty("_Color")) s_jellyBellMat.SetColor("_Color", c);
            if (s_jellyBellMat.HasProperty("_Surface")) s_jellyBellMat.SetFloat("_Surface", 1f);
            if (s_jellyBellMat.HasProperty("_ZWrite")) s_jellyBellMat.SetFloat("_ZWrite", 0f);
            if (s_jellyBellMat.HasProperty("_SrcBlend")) s_jellyBellMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (s_jellyBellMat.HasProperty("_DstBlend")) s_jellyBellMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (s_jellyBellMat.HasProperty("_Cull")) s_jellyBellMat.SetInt("_Cull", 0);
            if (s_jellyBellMat.HasProperty("_Smoothness")) s_jellyBellMat.SetFloat("_Smoothness", 0.65f);
            if (s_jellyBellMat.HasProperty("_Metallic")) s_jellyBellMat.SetFloat("_Metallic", 0f);
            s_jellyBellMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            s_jellyBellMat.renderQueue = 3004;
            return s_jellyBellMat;
        }

        private static Material s_jellyCoreMat;

        private static Material JellyCoreMat()
        {
            if (s_jellyCoreMat != null) return s_jellyCoreMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_jellyCoreMat = new Material(sh);
            var c = new Color(0.62f, 0.98f, 1f, 1f);
            if (s_jellyCoreMat.HasProperty("_BaseColor")) s_jellyCoreMat.SetColor("_BaseColor", c);
            if (s_jellyCoreMat.HasProperty("_Color")) s_jellyCoreMat.SetColor("_Color", c);
            if (s_jellyCoreMat.HasProperty("_Cull")) s_jellyCoreMat.SetInt("_Cull", 0);
            return s_jellyCoreMat;
        }

        private static Material s_jellyTentacleMat;

        private static Material JellyTentacleMat()
        {
            if (s_jellyTentacleMat != null) return s_jellyTentacleMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_jellyTentacleMat = new Material(sh);
            var c = new Color(0.15f, 0.65f, 0.95f, 0.75f);
            if (s_jellyTentacleMat.HasProperty("_BaseColor")) s_jellyTentacleMat.SetColor("_BaseColor", c);
            if (s_jellyTentacleMat.HasProperty("_Color")) s_jellyTentacleMat.SetColor("_Color", c);
            if (s_jellyTentacleMat.HasProperty("_Surface")) s_jellyTentacleMat.SetFloat("_Surface", 1f);
            if (s_jellyTentacleMat.HasProperty("_ZWrite")) s_jellyTentacleMat.SetFloat("_ZWrite", 0f);
            if (s_jellyTentacleMat.HasProperty("_SrcBlend")) s_jellyTentacleMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (s_jellyTentacleMat.HasProperty("_DstBlend")) s_jellyTentacleMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (s_jellyTentacleMat.HasProperty("_Cull")) s_jellyTentacleMat.SetInt("_Cull", 0);
            s_jellyTentacleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            s_jellyTentacleMat.renderQueue = 3004;
            return s_jellyTentacleMat;
        }

        private static Mesh s_jellyBellMesh;

        /// <summary>Lathed jelly bell: flattened dome (radius 0.5, about
        /// 115 degrees of sphere) curling under at the rim, closed by a
        /// bottom fan — reads as a creature bell, not a plain ball.</summary>
        private static Mesh JellyBellMesh()
        {
            if (s_jellyBellMesh != null) return s_jellyBellMesh;
            const int seg = 20;
            const int rings = 9;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            const float sweep = 2.007f; // ~115 degrees
            for (int j = 0; j <= rings; j++)
            {
                float th = j / (float)rings * sweep;
                float r = 0.5f * Mathf.Sin(th);
                float y = 0.5f * Mathf.Cos(th) * 0.82f;
                for (int i = 0; i <= seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                }
            }
            int bottomC = verts.Count;
            verts.Add(new Vector3(0f, -0.06f, 0f));
            int row = seg + 1;
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a = j * row + i, b = a + row;
                    tris.Add(a); tris.Add(b); tris.Add(b + 1);
                    tris.Add(a); tris.Add(b + 1); tris.Add(a + 1);
                }
            }
            int lastRow = rings * row;
            for (int i = 0; i < seg; i++)
            {
                tris.Add(lastRow + i); tris.Add(bottomC); tris.Add(lastRow + i + 1);
            }
            s_jellyBellMesh = new Mesh { name = "JellyBell" };
            s_jellyBellMesh.vertices = verts.ToArray();
            s_jellyBellMesh.triangles = tris.ToArray();
            s_jellyBellMesh.RecalculateNormals();
            s_jellyBellMesh.RecalculateBounds();
            return s_jellyBellMesh;
        }

        private static Material s_jellyGlowMat;

        private static Material JellyGlowMat()
        {
            if (s_jellyGlowMat != null) return s_jellyGlowMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_jellyGlowMat = new Material(sh);
            var c = new Color(0.16f, 0.82f, 1f, 0.08f);
            if (s_jellyGlowMat.HasProperty("_BaseColor")) s_jellyGlowMat.SetColor("_BaseColor", c);
            if (s_jellyGlowMat.HasProperty("_Color")) s_jellyGlowMat.SetColor("_Color", c);
            if (s_jellyGlowMat.HasProperty("_Surface")) s_jellyGlowMat.SetFloat("_Surface", 1f);
            if (s_jellyGlowMat.HasProperty("_Blend")) s_jellyGlowMat.SetFloat("_Blend", 0f);
            if (s_jellyGlowMat.HasProperty("_ZWrite")) s_jellyGlowMat.SetFloat("_ZWrite", 0f);
            if (s_jellyGlowMat.HasProperty("_SrcBlend")) s_jellyGlowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (s_jellyGlowMat.HasProperty("_DstBlend")) s_jellyGlowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            s_jellyGlowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            s_jellyGlowMat.renderQueue = 3002;
            return s_jellyGlowMat;
        }

        private static readonly Dictionary<string, Material> s_projMats =
            new Dictionary<string, Material>();

        private static Material ProjMat(string key, Color c)
        {
            if (s_projMats.TryGetValue(key, out var m))
                return m;

            var sh = Shader.Find("Universal Render Pipeline/Unlit")
                     ?? Shader.Find("Standard");

            m = new Material(sh);

            if (m.HasProperty("_BaseColor"))
                m.SetColor("_BaseColor", c);

            if (m.HasProperty("_Color"))
                m.SetColor("_Color", c);

            if (m.HasProperty("_Cull"))
                m.SetInt("_Cull", 0);

            s_projMats[key] = m;

            return m;
        }

        private readonly List<GameObject> _tracerPool =
            new List<GameObject>();

        private struct Tracer
        {
            public GameObject Go;
            public float Age, Dur;
            public Vector3 From, To;
        }

        private readonly List<Tracer> _tracers = new List<Tracer>();

        public void SpawnTracer(
            float fx,
            float fz,
            float tx,
            float tz,
            Color color)
        {
            var a = ToUnity(fx, fz);
            a.y = 0.45f;

            var b = ToUnity(tx, tz);
            b.y = 0.3f;

            SpawnTracerWorld(a, b, color);
        }

        public void SpawnTracerWorld(Vector3 from, Vector3 to, Color color)
        {
            if (_tracerPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_tracerPool, projectilePrefab, 16);

            GameObject go = null;

            foreach (var g in _tracerPool)
            {
                if (!g.activeSelf)
                {
                    go = g;
                    break;
                }
            }

            if (go == null)
                return;

            go.SetActive(true);

            var r = go.GetComponentInChildren<Renderer>();

            if (r != null)
                r.sharedMaterial = ProjMat(
                    "tracer" + color.GetHashCode(),
                    color
                );

            go.transform.position = from;
            go.transform.LookAt(to);
            go.transform.localScale = new Vector3(0.3f, 0.3f, 0.9f);

            _tracers.Add(new Tracer
            {
                Go = go,
                Age = 0f,
                Dur = 0.34f,
                From = from,
                To = to
            });
        }

        private void UpdateTracers(float dt)
        {
            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                var t = _tracers[i];

                t.Age += dt;

                float k = t.Age / t.Dur;

                if (k >= 1f)
                {
                    t.Go.SetActive(false);
                    _tracers.RemoveAt(i);
                    continue;
                }

                t.Go.transform.position =
                    Vector3.Lerp(t.From, t.To, k) +
                    new Vector3(0f, Mathf.Sin(k * Mathf.PI) * 0.25f, 0f);

                _tracers[i] = t;
            }
        }

        private readonly List<GameObject> _puffPool =
            new List<GameObject>();

        private struct Puff
        {
            public GameObject Go;
            public float Age, Life, Rise, StartScale, Grow;
            public Vector3 Drift;
        }

        private readonly List<Puff> _puffs = new List<Puff>();

        public void SpawnMuzzlePuff(Vector3 worldPos)
        {
            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 24);

            GameObject go = null;

            foreach (var g in _puffPool)
            {
                if (!g.activeSelf)
                {
                    go = g;
                    break;
                }
            }

            if (go == null)
                return;

            go.SetActive(true);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.35f;

            var r = go.GetComponentInChildren<Renderer>();

            if (r != null)
                r.sharedMaterial = ProjMat(
                    "puff",
                    new Color(0.85f, 0.86f, 0.88f)
                );

            _puffs.Add(new Puff
            {
                Go = go, Age = 0f, Life = 0.65f, Rise = 0.35f,
                StartScale = 0.4f, Grow = 1.5f, Drift = Vector3.zero
            });
        }

        private static Material s_smokeMat;

        private static Material SmokeMat()
        {
            if (s_smokeMat != null) return s_smokeMat;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            s_smokeMat = new Material(sh);
            var c = new Color(0.52f, 0.52f, 0.56f, 0.38f);
            if (s_smokeMat.HasProperty("_BaseColor")) s_smokeMat.SetColor("_BaseColor", c);
            if (s_smokeMat.HasProperty("_Color")) s_smokeMat.SetColor("_Color", c);
            if (s_smokeMat.HasProperty("_Surface")) s_smokeMat.SetFloat("_Surface", 1f);
            s_smokeMat.renderQueue = 3000;
            if (s_smokeMat.HasProperty("_ZWrite")) s_smokeMat.SetInt("_ZWrite", 0);
            if (s_smokeMat.HasProperty("_SrcBlend")) s_smokeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (s_smokeMat.HasProperty("_DstBlend")) s_smokeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (s_smokeMat.HasProperty("_Cull")) s_smokeMat.SetInt("_Cull", 0);
            return s_smokeMat;
        }

        /// <summary>Grey smoke burst where a Bomber Parrots bomb lands:
        /// a cluster of slow, expanding, rising puffs.</summary>
        public void SpawnSmokeBurst(Vector3 worldPos)
        {
            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 48);

            int spawned = 0;
            for (int i = 0; i < 7 && spawned < 7; i++)
            {
                GameObject go = null;
                foreach (var g in _puffPool)
                {
                    if (!g.activeSelf) { go = g; break; }
                }
                if (go == null) break;

                float a = i * 2.39996f + _waveTime * 3.1f; // golden-angle spread
                float r = 0.10f + 0.05f * (i % 3);
                var off = new Vector3(Mathf.Cos(a) * r, 0.06f * i, Mathf.Sin(a) * r);

                go.SetActive(true);
                go.transform.position = worldPos + off;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one * 2.2f;

                var rend = go.GetComponentInChildren<Renderer>();
                if (rend != null) rend.sharedMaterial = SmokeMat();

                _puffs.Add(new Puff
                {
                    Go = go, Age = 0f, Life = 1.5f, Rise = 0.55f,
                    StartScale = 2.2f, Grow = 2.2f,
                    Drift = new Vector3(Mathf.Cos(a) * 0.35f, 0f, Mathf.Sin(a) * 0.35f)
                });
                spawned++;
            }
        }

        private void UpdatePuffs(float dt)
        {
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var pf = _puffs[i];

                pf.Age += dt;

                if (pf.Age >= pf.Life)
                {
                    pf.Go.SetActive(false);
                    _puffs.RemoveAt(i);
                    continue;
                }

                float sc = pf.StartScale + pf.Age * pf.Grow;

                pf.Go.transform.localScale = Vector3.one * sc;
                pf.Go.transform.position += (pf.Drift + new Vector3(0f, pf.Rise, 0f)) * dt;

                _puffs[i] = pf;
            }
        }

        // ----------------------------------------------------
        // BOMBER PARROTS: visible falling bomb -> smoke burst on impact
        // ----------------------------------------------------

        private readonly List<GameObject> _bombPool = new List<GameObject>();

        private struct FallingBomb
        {
            public GameObject Go;
            public float Age, Dur, Spin;
            public Vector3 From, To;
        }

        private readonly List<FallingBomb> _fallingBombs = new List<FallingBomb>();

        public void SpawnFallingBomb(Vector3 from, Vector3 to)
        {
            if (_bombPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_bombPool, projectilePrefab, 12);

            GameObject go = null;
            foreach (var g in _bombPool)
            {
                if (!g.activeSelf) { go = g; break; }
            }
            if (go == null) return;

            go.SetActive(true);
            go.transform.position = from;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 2.6f; // ~0.31 m iron ball, readable at battle distance

            var r = go.GetComponentInChildren<Renderer>();
            if (r != null)
                r.sharedMaterial = ProjMat("bomb_iron", new Color(0.10f, 0.10f, 0.12f));

            _fallingBombs.Add(new FallingBomb
            {
                Go = go, Age = 0f, Dur = 0.5f,
                Spin = 1f + Mathf.Abs(Mathf.Sin(_waveTime * 7.3f + from.x)) * 0.8f,
                From = from, To = to
            });
        }

        private void UpdateFallingBombs(float dt)
        {
            for (int i = _fallingBombs.Count - 1; i >= 0; i--)
            {
                var b = _fallingBombs[i];
                b.Age += dt;
                float k = b.Dur > 0f ? b.Age / b.Dur : 1f;

                if (k >= 1f)
                {
                    b.Go.SetActive(false);
                    _fallingBombs.RemoveAt(i);
                    SpawnSmokeBurst(b.To + new Vector3(0f, 0.18f, 0f));
                    continue;
                }

                var pos = Vector3.Lerp(b.From, b.To, k);
                pos.y = Mathf.Lerp(b.From.y, b.To.y, k * k) + Mathf.Sin(k * Mathf.PI) * 0.12f;
                b.Go.transform.position = pos;
                b.Go.transform.rotation = Quaternion.Euler(b.Spin * b.Age * 540f, b.Spin * b.Age * 180f, 0f);
                _fallingBombs[i] = b;
            }
        }

        // ----------------------------------------------------
        // TOWER CANNONBALLS (king / gunboats / sideboats are hitscan in
        // the sim, so the visible shot is a fast iron ball from muzzle
        // to target — sized to read at battle distance, not a hair tracer)
        // ----------------------------------------------------

        private struct Cannonball
        {
            public GameObject Go;
            public float Age, Dur;
            public Vector3 From, To;
        }

        private readonly List<Cannonball> _cannonballs = new List<Cannonball>();

        /// <summary>Live tower cannonballs in flight (diagnostics/tests).</summary>
        public int ActiveCannonballCount => _cannonballs.Count;

        public void SpawnCannonball(Vector3 from, Vector3 to)
        {
            if (_bombPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_bombPool, projectilePrefab, 12);

            GameObject go = null;
            foreach (var g in _bombPool)
            {
                if (!g.activeSelf) { go = g; break; }
            }
            if (go == null) return;

            go.SetActive(true);
            go.transform.position = from;
            go.transform.rotation = Quaternion.identity;
            // ~0.24 m iron ball (prefab sphere is 0.12 m at scale 1;
            // user-tuned to 0.6x of the first pass).
            go.transform.localScale = Vector3.one * 2.04f;

            var r = go.GetComponentInChildren<Renderer>();
            if (r != null)
                r.sharedMaterial = ProjMat("bomb_iron", new Color(0.10f, 0.10f, 0.12f));

            float dist = Vector3.Distance(from, to);
            _cannonballs.Add(new Cannonball
            {
                Go = go, Age = 0f,
                Dur = Mathf.Clamp(dist * 0.12f, 0.22f, 0.55f),
                From = from, To = to
            });
        }

        private void UpdateCannonballs(float dt)
        {
            for (int i = _cannonballs.Count - 1; i >= 0; i--)
            {
                var b = _cannonballs[i];
                b.Age += dt;
                float k = b.Dur > 0f ? b.Age / b.Dur : 1f;

                if (k >= 1f)
                {
                    b.Go.SetActive(false);
                    _cannonballs.RemoveAt(i);
                    continue;
                }

                var pos = Vector3.Lerp(b.From, b.To, k);
                pos.y += Mathf.Sin(k * Mathf.PI) * 0.18f;
                b.Go.transform.position = pos;
                _cannonballs[i] = b;
            }
        }

        // ----------------------------------------------------
        // SEA MINE BLAST: core flash + spark fountains + smoke column +
        // water splash, all from the pooled puff system
        // ----------------------------------------------------

        private static readonly Color s_blastFlash = new Color(1f, 0.55f, 0.15f);
        private static readonly Color s_spark = new Color(1f, 0.78f, 0.25f);
        private static readonly Color s_smokeDark = new Color(0.22f, 0.22f, 0.24f);
        private static readonly Color s_jellyTrail = new Color(0.35f, 0.85f, 1f);
        private static readonly Color s_jellySpark = new Color(0.82f, 1f, 1f);

        /// <summary>Water-jelly impact burst: cyan flash + droplet spray +
        /// lingering bubbles, all from the pooled puff system.</summary>
        public void SpawnJellyBurst(Vector3 pos)
        {
            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 48);
            var p0 = pos; p0.y = Mathf.Max(0.15f, pos.y);
            SpawnBlastPuff(p0, s_jellySpark, life: 0.28f, startScale: 0.55f,
                grow: 2.4f, rise: 0.5f, drift: Vector3.zero);
            for (int i = 0; i < 12; i++)
            {
                float a = i * 2.39996f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                SpawnBlastPuff(p0 + dir * 0.12f, s_jellyTrail,
                    life: 0.55f, startScale: 0.20f, grow: 0.35f, rise: 1.5f,
                    drift: dir * (0.8f + 0.4f * Mathf.Abs(Mathf.Sin(i * 3.7f))));
            }
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.047f + 0.4f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                SpawnBlastPuff(p0 + dir * 0.3f - Vector3.up * 0.1f, s_jellyTrail,
                    life: 0.9f, startScale: 0.056f, grow: 0.08f, rise: 0.35f,
                    drift: dir * 0.3f);
            }
        }


        private void SpawnBlastPuff(Vector3 pos, Color color, float life, float startScale,
            float grow, float rise, Vector3 drift)
        {
            GameObject go = null;
            foreach (var g in _puffPool)
            {
                if (!g.activeSelf) { go = g; break; }
            }
            if (go == null) return;
            go.SetActive(true);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * startScale;
            var r = go.GetComponentInChildren<Renderer>();
            if (r != null) r.sharedMaterial = ProjMat("blast" + color.GetHashCode(), color);
            _puffs.Add(new Puff
            {
                Go = go, Age = 0f, Life = life, Rise = rise,
                StartScale = startScale, Grow = grow, Drift = drift
            });
        }

        /// <summary>Full mine detonation FX at a world position.
        /// radiusM is the blast radius in metres (sim Splash / 100).</summary>
        public void SpawnExplosionBlast(Vector3 pos, float radiusM)
        {
            if (_puffPool.Count == 0 && projectilePrefab != null)
                EnsurePool(_puffPool, projectilePrefab, 24);

            float r = Mathf.Max(0.3f, radiusM);
            Vector3 basePos = pos; basePos.y = 0.25f;

            // Core flash: fast expanding fireball.
            SpawnBlastPuff(basePos + Vector3.up * 0.15f, s_blastFlash,
                life: 0.32f, startScale: r * 0.7f, grow: r * 3.2f, rise: 0.4f, drift: Vector3.zero);

            // Sparks: small bright embers thrown outward and up.
            for (int i = 0; i < 14; i++)
            {
                float ang = (i / 14f) * Mathf.PI * 2f + Mathf.Sin(_waveTime * 13f + i * 2.3f) * 0.4f;
                float spd = (0.9f + 0.5f * Mathf.Abs(Mathf.Sin(i * 3.7f))) * r * 1.6f;
                var drift = new Vector3(Mathf.Cos(ang) * spd, 0f, Mathf.Sin(ang) * spd);
                SpawnBlastPuff(basePos, s_spark,
                    life: 0.45f + 0.2f * Mathf.Abs(Mathf.Sin(i * 1.7f)),
                    startScale: 0.14f, grow: 0.25f, rise: 1.6f * r, drift: drift);
            }

            // Smoke column: dark slow puffs rising and lingering.
            for (int i = 0; i < 7; i++)
            {
                var drift = new Vector3(
                    Mathf.Sin(i * 2.9f) * 0.18f, 0f, Mathf.Cos(i * 2.1f) * 0.18f);
                SpawnBlastPuff(basePos + Vector3.up * (0.15f + i * 0.09f), s_smokeDark,
                    life: 1.5f, startScale: r * 0.55f, grow: r * 0.9f, rise: 0.55f, drift: drift);
            }

            // Water eruption under the blast.
            Vector3 splashPos = pos; splashPos.y = 0.03f;
            SpawnShipSplash(splashPos, r * 0.9f);
        }

        // ----------------------------------------------------
        // SHIP SINKING SPLASH (droplet burst + translucent crown column)
        // ----------------------------------------------------

        private readonly List<GameObject> _dropletPool = new List<GameObject>();
        private readonly List<GameObject> _crownPool = new List<GameObject>();
        private static Material s_splashCrownMat;

        private struct Droplet
        {
            public GameObject Go;
            public Vector3 Vel;
            public float Age, BaseScale;
        }

        private readonly List<Droplet> _droplets = new List<Droplet>();

        private struct SplashCrown
        {
            public GameObject Go;
            public float Age, PeakH, BaseX, BaseZ;
        }

        private readonly List<SplashCrown> _crowns = new List<SplashCrown>();

        private static Material SplashCrownMat()
        {
            if (s_splashCrownMat != null) return s_splashCrownMat;
            var sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");
            s_splashCrownMat = new Material(sh)
            {
                color = new Color(0.62f, 0.84f, 0.94f, 0.38f),
                renderQueue = 3000
            };
            if (s_splashCrownMat.HasProperty("_BaseColor"))
                s_splashCrownMat.SetColor("_BaseColor", new Color(0.62f, 0.84f, 0.94f, 0.38f));
            if (s_splashCrownMat.HasProperty("_Color"))
                s_splashCrownMat.SetColor("_Color", new Color(0.62f, 0.84f, 0.94f, 0.38f));
            if (s_splashCrownMat.HasProperty("_Cull"))
                s_splashCrownMat.SetInt("_Cull", 0);
            ConfigureTransparentWaterMaterial(s_splashCrownMat,
                new Color(0.62f, 0.84f, 0.94f, 0.32f));
            s_splashCrownMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (s_splashCrownMat.HasProperty("_Surface"))
                s_splashCrownMat.SetFloat("_Surface", 1f);
            return s_splashCrownMat;
        }

        private static void ConfigureTransparentWaterMaterial(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 1f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 1f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
        }

        private void EnsureSplashPools()
        {
            if (_dropletPool.Count == 0)
            {
                var mat = SplashDropMat();
                for (int i = 0; i < 180; i++)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = "SplashDrop";
                    go.transform.SetParent(transform, false);
                    var r = go.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.sharedMaterial = mat;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    var col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    go.SetActive(false);
                    _dropletPool.Add(go);
                }
            }
            if (_crownPool.Count == 0)
            {
                for (int i = 0; i < 6; i++)
                {
                    var go = new GameObject("SplashCrown");
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = SplashCrownMat();
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    go.SetActive(false);
                    _crownPool.Add(go);
                }
            }
        }

        private static Material SplashDropMat()
        {
            const string key = "__splash_drop_pbr";
            if (s_projMats.TryGetValue(key, out var existing))
                return existing;

            var sh = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");
            var mat = new Material(sh);
            ConfigureTransparentWaterMaterial(mat,
                new Color(0.72f, 0.92f, 0.98f, 0.42f));
            s_projMats[key] = mat;
            return mat;
        }

        /// <summary>Big, tall splash thrown up when a hull goes under: a crown
        /// column of displaced water plus gravity-driven droplets arcing out
        /// from around the hull. <paramref name="size"/> scales with hull size
        /// (king ~1.6, flank ship ~1.3, sideboat ~0.85, skiff ~0.5): droplet
        /// speeds scale with sqrt(size) under real gravity, so splash height
        /// grows naturally with displacement.</summary>
        public void SpawnShipSplash(Vector3 worldPos, float size)
        {
            EnsureSplashPools();
            size = Mathf.Clamp(size, 0.35f, 2.2f);
            float sq = Mathf.Sqrt(size);
            worldPos.y = 0f;

            int count = Mathf.Clamp(Mathf.RoundToInt(34f * size), 10, 72);
            float rx = 0.38f * size + 0.25f;   // across hull (x)
            float rz = 0.75f * size + 0.3f;    // along hull (z)
            for (int i = 0; i < count; i++)
            {
                GameObject go = null;
                foreach (var g in _dropletPool)
                {
                    if (!g.activeSelf) { go = g; break; }
                }
                if (go == null) break;

                float along = Random.Range(-1f, 1f);
                float across = Random.Range(-1f, 1f);
                float endW = 0.65f + 0.6f * Mathf.Abs(along);
                var pos = worldPos + new Vector3(across * rx, 0.03f, along * rz);
                var vel = new Vector3(
                    across * (0.3f + Random.value * 0.9f) * sq,
                    (2.4f + Random.value * 2.9f) * sq * endW,
                    along * (0.5f + Random.value * 1.0f) * sq + (Random.value - 0.5f) * 0.6f);
                float s = (0.06f + Random.value * 0.13f) * (0.7f + 0.45f * size);

                go.SetActive(true);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = new Vector3(s, s * 1.6f, s);
                _droplets.Add(new Droplet { Go = go, Vel = vel, Age = 0f, BaseScale = s });
            }

            GameObject crownGo = null;
            foreach (var g in _crownPool)
            {
                if (!g.activeSelf) { crownGo = g; break; }
            }
            if (crownGo != null)
            {
                crownGo.SetActive(true);
                crownGo.transform.position = worldPos;
                crownGo.transform.rotation = Quaternion.identity;
                _crowns.Add(new SplashCrown
                {
                    Go = crownGo,
                    Age = 0f,
                    PeakH = 1.05f * size + 0.25f,
                    BaseX = rx * 2f * 1.15f,
                    BaseZ = rz * 2f * 1.1f
                });
            }
        }

        /// <summary>
        /// Compact impact splash for a troop striking another unit that is
        /// floating on the water.  It intentionally uses the same pooled
        /// droplets and gravity as a sinking hull, but with a lower launch
        /// envelope so a normal hit reads as displaced spray rather than a
        /// ship-sized explosion.
        /// </summary>
        public void SpawnCombatSplash(Vector3 worldPos, float size = 0.46f)
        {
            EnsureSplashPools();
            size = Mathf.Clamp(size, 0.35f, 1.05f);
            float sq = Mathf.Sqrt(size);
            worldPos.y = 0.03f;

            int count = Mathf.Clamp(Mathf.RoundToInt(24f * size), 9, 30);
            float radius = 0.18f + size * 0.24f;
            for (int i = 0; i < count; i++)
            {
                GameObject go = null;
                foreach (var candidate in _dropletPool)
                {
                    if (!candidate.activeSelf) { go = candidate; break; }
                }
                if (go == null) break;

                float angle = (i / (float)count) * Mathf.PI * 2f +
                    Mathf.Sin(i * 1.91f) * 0.22f;
                float spread = radius * (0.6f + 0.55f * Mathf.Abs(Mathf.Sin(i * 2.37f)));
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float upward = (1.5f + 1.45f * Mathf.Abs(Mathf.Sin(i * 2.11f))) * sq;
                float outward = (0.55f + 0.7f * Mathf.Abs(Mathf.Cos(i * 1.67f))) * sq;
                float dropletSize = (0.035f + 0.055f * Mathf.Abs(Mathf.Sin(i * 1.43f))) *
                    (0.8f + 0.35f * size);

                go.SetActive(true);
                go.transform.position = worldPos + radial * spread;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = new Vector3(
                    dropletSize, dropletSize * 1.45f, dropletSize);
                _droplets.Add(new Droplet
                {
                    Go = go,
                    Vel = radial * outward + Vector3.up * upward,
                    Age = 0f,
                    BaseScale = dropletSize
                });
            }

            // A short-lived low crown sells the contact point and leaves the
            // propagating ripple in WaterSurfaceController to carry the wake.
            GameObject crownGo = null;
            foreach (var candidate in _crownPool)
            {
                if (!candidate.activeSelf) { crownGo = candidate; break; }
            }
            if (crownGo != null)
            {
                crownGo.SetActive(true);
                crownGo.transform.position = worldPos;
                crownGo.transform.rotation = Quaternion.identity;
                _crowns.Add(new SplashCrown
                {
                    Go = crownGo,
                    Age = 0f,
                    PeakH = 0.42f * sq,
                    BaseX = radius * 1.8f,
                    BaseZ = radius * 1.8f
                });
            }
        }

        private void UpdateSplashes(float dt)
        {
            for (int i = _droplets.Count - 1; i >= 0; i--)
            {
                var d = _droplets[i];
                d.Age += dt;
                d.Vel.y -= 9.8f * dt;
                var pos = d.Go.transform.position + d.Vel * dt;
                if (d.Age > 1.4f || pos.y < 0.02f)
                {
                    d.Go.SetActive(false);
                    _droplets.RemoveAt(i);
                    continue;
                }
                d.Go.transform.position = pos;
                float stretch = 1f + Mathf.Min(2.2f, Mathf.Abs(d.Vel.y) * 0.35f);
                d.Go.transform.localScale = new Vector3(d.BaseScale, d.BaseScale * stretch, d.BaseScale);
                _droplets[i] = d;
            }

            for (int i = _crowns.Count - 1; i >= 0; i--)
            {
                var c = _crowns[i];
                c.Age += dt;
                float k = c.Age / 0.85f;
                if (k >= 1f)
                {
                    c.Go.SetActive(false);
                    _crowns.RemoveAt(i);
                    continue;
                }
                float rise = k < 0.3f
                    ? k / 0.3f
                    : 1f - (k - 0.3f) / 0.7f;
                rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(rise));
                float h = Mathf.Max(0.01f, c.PeakH * rise);
                float w = 0.55f + 1.15f * k;
                c.Go.transform.localScale = new Vector3(c.BaseX * w, h, c.BaseZ * w);
                var p = c.Go.transform.position;
                p.y = h * 0.5f;
                c.Go.transform.position = p;
                _crowns[i] = c;
            }
        }

        private void SetProjColor(GameObject go, Projectile p)
        {
            var r = go.GetComponentInChildren<Renderer>();

            if (r == null)
                return;

            Color c = p.ColorKey switch
            {
                "orb" => new Color(0.91f, 0.47f, 0.98f),
                "cannon" => new Color(0.16f, 0.16f, 0.19f),
                "keg" => new Color(0.98f, 0.72f, 0.24f),
                "anchor" => new Color(0.58f, 0.64f, 0.72f),
                "kraken" => new Color(0.75f, 0.52f, 0.99f),
                "arrow" => new Color(0.82f, 0.84f, 0.88f),
                "water_jelly" => new Color(0.22f, 0.86f, 1f),
                "firebreath" => new Color(1f, 0.56f, 0.12f),
                "fireball" => new Color(1f, 0.52f, 0.14f),
                _ => new Color(0.99f, 0.88f, 0.28f)
            };

            r.sharedMaterial = ProjMat(p.ColorKey ?? "bullet", c);
        }

        private readonly Dictionary<GameObject, Vector3> _waveBaseScale =
            new Dictionary<GameObject, Vector3>();

        public void SyncWaves(MatchSim sim)
        {
            int idx = 0;
            // Visual thickness follows the (widened) hit band: the wave
            // prefab's local Z is scaled by halfWidth relative to the
            // original 58, captured once per pooled object.
            float widthScale = sim.Bal.TidalHitHalfWidth / 58f;

            foreach (var w in sim.Waves)
            {
                var go = Take(_wavePool, wavePrefab, ref idx);

                if (go == null)
                    continue;

                if (!_waveBaseScale.TryGetValue(go, out var baseScale))
                {
                    baseScale = go.transform.localScale;
                    _waveBaseScale[go] = baseScale;
                }
                var s = baseScale;
                s.z *= widthScale;
                go.transform.localScale = s;

                var pos = ToUnity(0f, w.Z);

                pos.y = 0.22f + Mathf.Sin(_waveTime * 6f) * 0.05f;

                go.transform.position = pos;
            }

            for (int i = idx; i < _wavePool.Count; i++)
                _wavePool[i].SetActive(false);
        }

        public void SpawnRingFx(
            float htmlX,
            float htmlZ,
            Color color,
            float radiusHtml,
            float dur = 0.45f)
        {
            GameObject go = null;

            foreach (var g in _fxPool)
            {
                if (!g.activeSelf)
                {
                    go = g;
                    break;
                }
            }

            if (go == null)
                return;

            go.SetActive(true);

            var pos = ToUnity(htmlX, htmlZ);
            pos.y = 0.06f;

            go.transform.position = pos;

            float toR = Mathf.Max(0.2f, radiusHtml * 0.01f);

            go.transform.localScale =
                new Vector3(toR * 0.3f, 1f, toR * 0.3f);

            var rend = go.GetComponentInChildren<Renderer>();

            if (rend != null)
                rend.material.color = color;

            _fx.Add(new Fx
            {
                Go = go,
                Age = 0f,
                Dur = dur,
                FromR = toR * 0.3f,
                ToR = toR,
                Rend = rend
            });
        }

        private void UpdateFx(float dt)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i];

                f.Age += dt;

                float t = f.Age / f.Dur;

                if (t >= 1f)
                {
                    f.Go.SetActive(false);
                    _fx.RemoveAt(i);
                    continue;
                }

                float r = Mathf.Lerp(f.FromR, f.ToR, t);

                f.Go.transform.localScale = new Vector3(r, 1f, r);

                _fx[i] = f;
            }
        }

        // Placement ring keeps its prefab/Inspector-assigned material.
        // No runtime material replacement.
        public void ShowPlacement(
            float htmlX,
            float htmlZ,
            float radiusHtml,
            bool valid)
        {
            if (placementRing == null)
                return;

            placementRing.SetActive(true);

            Vector3 pos = ToUnity(htmlX, htmlZ);
            // Island deployments sit ON the island mesh surface (the mesh
            // rises ~0.6 m at the centre) instead of sinking into it.
            pos.y = TryGetIslandHeight(pos.x, pos.z, out var islandY)
                ? islandY + 0.04f
                : 0.04f;

            float d = Mathf.Max(0.4f, radiusHtml * 0.01f * 2f);

            placementRing.transform.position = pos;
            placementRing.transform.localScale =
                new Vector3(d, 1f, d);
        }

        public void HidePlacement()
        {
            if (placementRing != null)
                placementRing.SetActive(false);
        }

        public void ClearDynamic()
        {
            foreach (var g in _projPool)
                g.SetActive(false);

            foreach (var g in _wavePool)
                g.SetActive(false);

            foreach (var g in _fxPool)
                g.SetActive(false);

            _fx.Clear();

            foreach (var b in _fallingBombs) b.Go.SetActive(false);
            _fallingBombs.Clear();
            foreach (var b in _cannonballs) b.Go.SetActive(false);
            _cannonballs.Clear();
            foreach (var g in _fireGlowPool) g.SetActive(false);
            _fireGlowActive = 0;
            foreach (var g in _fireTailPool) g.SetActive(false);
            _fireTailActive = 0;
            foreach (var g in _fireBreathCorePool) g.SetActive(false);
            foreach (var g in _fireBreathOuterPool) g.SetActive(false);
            foreach (var g in _fireBreathMouthGlowPool) g.SetActive(false);
            foreach (var g in _fireBreathGroundGlowPool) g.SetActive(false);
            _fireBreaths.Clear();
            foreach (var p in _puffs) p.Go.SetActive(false);
            _puffs.Clear();

            foreach (var d in _droplets) d.Go.SetActive(false);
            _droplets.Clear();
            foreach (var c in _crowns) c.Go.SetActive(false);
            _crowns.Clear();

            _lockedBlinkT = 0f;
            ActiveLockedBlinkCount = 0;
            foreach (var g in _lockedBlinkPool) g.SetActive(false);

            HidePlacement();
        }
    }
}
