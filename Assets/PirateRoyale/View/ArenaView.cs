using System.Collections.Generic;
using PirateRoyale.Core;
using PirateRoyale.Data;
using UnityEngine;

namespace PirateRoyale.View
{
    /// <summary>Renders arena dressing, pooled projectiles/waves/effect rings, beacon state and the placement ring.</summary>
    public class ArenaView : MonoBehaviour
    {
        public static Vector3 ToUnity(float htmlX, float htmlZ) => new Vector3(htmlX * 0.01f, 0f, -htmlZ * 0.01f);
        public static void ToHtml(Vector3 u, out float x, out float z) { x = u.x * 100f; z = -u.z * 100f; }

        [Header("Scene refs (wired by Editor builder)")]
        public Transform waterBandsRoot;
        public Transform beaconCrystal;
        public Renderer beaconRingRenderer;
        public Renderer beaconCrystalRenderer;
        public Transform palmLeft, palmRight;
        public GameObject placementRing;
        public GameObject projectilePrefab;
        public GameObject wavePrefab;
        public GameObject ringFxPrefab;

        private readonly List<Transform> _bands = new List<Transform>();
        private readonly List<GameObject> _projPool = new List<GameObject>();
        private readonly List<GameObject> _wavePool = new List<GameObject>();
        private Material _beaconMat;
        private float _waveTime;

        private struct Fx { public GameObject Go; public float Age, Dur, FromR, ToR; public Renderer Rend; }
        private readonly List<Fx> _fx = new List<Fx>();
        private readonly List<GameObject> _fxPool = new List<GameObject>();
        private MaterialPropertyBlock _mpb;

        private static Material s_rockMat, s_rockDarkMat, s_snowMat, s_leafMat, s_leafDarkMat, s_trunkMat;
        private static Mesh s_coneMesh;
        private bool _decorated;

        private static Material DecoMat(ref Material slot, Color c)
        {
            if (slot != null) return slot;
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            slot = new Material(sh);
            if (slot.HasProperty("_BaseColor")) slot.SetColor("_BaseColor", c);
            if (slot.HasProperty("_Color")) slot.SetColor("_Color", c);
            return slot;
        }

        private static Mesh ConeMesh()
        {
            if (s_coneMesh != null) return s_coneMesh;
            const int seg = 10;
            var verts = new System.Collections.Generic.List<Vector3> { new Vector3(0, 0.5f, 0) };
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, -0.5f, Mathf.Sin(a) * 0.5f));
            }
            int bc = verts.Count; verts.Add(new Vector3(0, -0.5f, 0));
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i < seg; i++)
            {
                tris.Add(0); tris.Add(1 + i + 1); tris.Add(1 + i);
                tris.Add(bc); tris.Add(1 + i); tris.Add(1 + i + 1);
            }
            s_coneMesh = new Mesh { name = "DecoCone", vertices = verts.ToArray(), triangles = tris.ToArray() };
            s_coneMesh.RecalculateNormals();
            return s_coneMesh;
        }

        private GameObject DecoPart(PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, float rotY = 0f)
        {
            // PrimitiveType.Cube is used as the "cone mountain" marker (no cone primitive in Unity 6).
            GameObject go;
            if (type == PrimitiveType.Cube)
            {
                go = new GameObject("DecoCone");
                go.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
                go.AddComponent<MeshRenderer>();
            }
            else go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null) { if (mat != null) r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            return go;
        }

        private void DecoTree(float x, float z, float s, System.Random rng)
        {
            float tx = x + (float)(rng.NextDouble() - 0.5) * 0.3f;
            DecoPart(PrimitiveType.Cylinder, new Vector3(tx, 0.32f * s, z), new Vector3(0.09f * s, 0.65f * s, 0.09f * s), DecoMat(ref s_trunkMat, new Color(0.4f, 0.26f, 0.15f)));
            var leaf = DecoMat(ref s_leafMat, new Color(0.16f, 0.52f, 0.26f));
            var leafD = DecoMat(ref s_leafDarkMat, new Color(0.1f, 0.4f, 0.2f));
            DecoPart(PrimitiveType.Sphere, new Vector3(tx, 0.85f * s, z), new Vector3(0.75f * s, 0.65f * s, 0.75f * s), leaf);
            DecoPart(PrimitiveType.Sphere, new Vector3(tx + 0.28f * s, 0.68f * s, z + 0.15f * s), new Vector3(0.5f * s, 0.42f * s, 0.5f * s), leafD);
            DecoPart(PrimitiveType.Sphere, new Vector3(tx - 0.26f * s, 0.7f * s, z - 0.12f * s), new Vector3(0.48f * s, 0.4f * s, 0.48f * s), leafD);
        }

        private void DecoBush(float x, float z, float s, System.Random rng)
        {
            var leaf = DecoMat(ref s_leafMat, new Color(0.16f, 0.52f, 0.26f));
            var leafD = DecoMat(ref s_leafDarkMat, new Color(0.1f, 0.4f, 0.2f));
            for (int i = 0; i < 3; i++)
            {
                float bx = x + (float)(rng.NextDouble() - 0.5) * 0.5f * s;
                float bz = z + (float)(rng.NextDouble() - 0.5) * 0.5f * s;
                float bs = (0.4f + (float)rng.NextDouble() * 0.25f) * s;
                DecoPart(PrimitiveType.Sphere, new Vector3(bx, bs * 0.35f, bz), new Vector3(bs, bs * 0.65f, bs), i == 1 ? leafD : leaf);
            }
        }

        /// <summary>Mountains, trees and bushes along both arena sides (runtime dressing, like the reference).</summary>
        private void DecorateSides()
        {
            if (_decorated) return;
            _decorated = true;
            var rng = new System.Random(20261222);
            var rock = DecoMat(ref s_rockMat, new Color(0.47f, 0.49f, 0.54f));
            var rockD = DecoMat(ref s_rockDarkMat, new Color(0.36f, 0.38f, 0.42f));
            var snow = DecoMat(ref s_snowMat, new Color(0.95f, 0.97f, 1f));
            for (int s = -1; s <= 1; s += 2)
            {
                int idx = 0;
                for (float z = -7f; z <= 7f; z += 1.35f, idx++)
                {
                    float zz = z + (float)(rng.NextDouble() - 0.5) * 0.5f;
                    float xx = s * (4.85f + (float)rng.NextDouble() * 0.5f);
                    int kind = (idx + (s > 0 ? 1 : 0)) % 3;
                    if (kind == 0)
                    {
                        float mw = 1.7f + (float)rng.NextDouble() * 0.9f;
                        float mh = 1.5f + (float)rng.NextDouble() * 1.2f;
                        DecoPart(PrimitiveType.Cube, new Vector3(xx, mh * 0.38f, zz), new Vector3(mw, mh, mw), idx % 2 == 0 ? rock : rockD, (float)rng.NextDouble() * 180f);
                        float capH = mh * 0.36f;
                        DecoPart(PrimitiveType.Cube, new Vector3(xx, mh * 0.38f + mh * 0.5f - capH * 0.5f + 0.02f, zz), new Vector3(mw * 0.42f, capH, mw * 0.42f), snow, (float)rng.NextDouble() * 180f);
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
                        DecoPart(PrimitiveType.Sphere, new Vector3(xx + s * 0.35f, rs * 0.3f, zz - 0.45f), new Vector3(rs * 1.3f, rs * 0.75f, rs * 1.2f), rockD);
                    }
                }
            }
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            DecorateSides();
            if (waterBandsRoot != null) foreach (Transform t in waterBandsRoot) _bands.Add(t);
            if (beaconCrystalRenderer != null) _beaconMat = beaconCrystalRenderer.material;
            if (placementRing != null) placementRing.SetActive(false);
            EnsurePool(_projPool, projectilePrefab, 48);
            EnsurePool(_wavePool, wavePrefab, 4);
            EnsurePool(_fxPool, ringFxPrefab, 24);
        }

        private void EnsurePool(List<GameObject> pool, GameObject prefab, int count)
        {
            if (prefab == null) return;
            for (int i = 0; i < count; i++)
            {
                var go = Instantiate(prefab, transform);
                go.SetActive(false);
                pool.Add(go);
            }
        }

        private GameObject Take(List<GameObject> pool, GameObject prefab, ref int idx)
        {
            if (idx < pool.Count) { var go = pool[idx++]; go.SetActive(true); return go; }
            if (prefab == null) return null;
            var n = Instantiate(prefab, transform);
            pool.Add(n); idx++;
            return n;
        }

        public void UpdateArena(float dt)
        {
            _waveTime += dt;
            for (int i = 0; i < _bands.Count; i++)
            {
                var b = _bands[i];
                float z = -6.5f + Mathf.Repeat(i * 1.05f + _waveTime * 0.28f, 13f);
                b.position = new Vector3(0f, 0.02f, z);
            }
            float sway = Mathf.Sin(_waveTime * 2.4f) * 3f;
            if (palmLeft != null) palmLeft.rotation = Quaternion.Euler(0f, 0f, sway);
            if (palmRight != null) palmRight.rotation = Quaternion.Euler(0f, 0f, -sway);
            if (beaconCrystal != null)
            {
                beaconCrystal.Rotate(0f, 60f * dt, 0f, Space.Self);
                var p = beaconCrystal.position;
                p.y = 0.55f + Mathf.Sin(_waveTime * 2f) * 0.06f;
                beaconCrystal.position = p;
            }
            UpdateFx(dt);
            UpdateTracers(dt);
            UpdatePuffs(dt);
        }

        public void SyncBeacon(Side? owner)
        {
            Color c = owner == Side.Player ? new Color(0.22f, 0.74f, 0.97f)
                : owner == Side.Enemy ? new Color(0.97f, 0.44f, 0.44f)
                : new Color(0.98f, 0.80f, 0.08f);
            if (_beaconMat != null) _beaconMat.color = c;
            if (beaconRingRenderer != null && beaconRingRenderer.material != null) beaconRingRenderer.material.color = c;
        }

        /// <summary>Builds all effect pools if empty (call after prefab fields are assigned; safe anytime).</summary>
        public void EnsurePools()
        {
            if (_projPool.Count == 0 && projectilePrefab != null) EnsurePool(_projPool, projectilePrefab, 48);
            if (_wavePool.Count == 0 && wavePrefab != null) EnsurePool(_wavePool, wavePrefab, 4);
            if (_fxPool.Count == 0 && ringFxPrefab != null) EnsurePool(_fxPool, ringFxPrefab, 24);
            if (_tracerPool.Count == 0 && projectilePrefab != null) EnsurePool(_tracerPool, projectilePrefab, 16);
            if (_puffPool.Count == 0 && projectilePrefab != null) EnsurePool(_puffPool, projectilePrefab, 24);
            if (projectilePrefab == null) Debug.LogWarning("[ArenaView] projectilePrefab is null — cannonballs/tracers/puffs cannot spawn. Check BattleController.Library assignment.");
        }

        /// <summary>Visible projectile/tracer/puff count (diagnostics + tests).</summary>
        public int ActiveEffectsCount
        {
            get
            {
                int n = _tracers.Count + _puffs.Count;
                foreach (var g in _projPool) if (g.activeSelf) n++;
                return n;
            }
        }

        public void SyncProjectiles(MatchSim sim, BalanceData bal)
        {
            if (_projPool.Count == 0 && projectilePrefab != null) EnsurePool(_projPool, projectilePrefab, 48);
            int idx = 0;
            foreach (var p in sim.Projectiles)
            {
                var go = Take(_projPool, projectilePrefab, ref idx);
                if (go == null) continue;
                var pos = ToUnity(p.X, p.Z);
                if (p.SpellKind == SpellProjKind.Anchor || p.SpellKind == SpellProjKind.Keg)
                {
                    float total = bal != null && bal.FixSpellFallDelay ? bal.SpellFallDelay : 0.4f;
                    float k = total > 0f ? Mathf.Clamp01(p.FallT / total) : 0f;
                    pos.y = 0.15f + 2.1f * k;
                    go.transform.localScale = Vector3.one * 2.2f;
                    go.transform.rotation = Quaternion.Euler(20f, _waveTime * 40f, 0f);
                }
                else if (p.SpellKind == SpellProjKind.KrakenTentacle)
                {
                    pos.y = 0.5f;
                    float s = 1f + Mathf.Sin(_waveTime * 10f + p.Tx) * 0.15f;
                    go.transform.localScale = new Vector3(1f, 1.1f * s, 1f);
                    go.transform.rotation = Quaternion.identity;
                }
                else
                {
                    pos.y = p.Kind == ProjKind.Bullet ? 0.28f : 0.38f;
                    go.transform.localScale = Vector3.one * (p.Kind == ProjKind.Bullet ? 0.9f : p.Kind == ProjKind.Orb ? 1.4f : 2.0f);
                    go.transform.rotation = Quaternion.identity;
                }
                go.transform.position = pos;
                SetProjColor(go, p);
            }
            for (int i = idx; i < _projPool.Count; i++) _projPool[i].SetActive(false);
        }

        private static readonly Dictionary<string, Material> s_projMats = new Dictionary<string, Material>();
        private static Material ProjMat(string key, Color c)
        {
            if (s_projMats.TryGetValue(key, out var m)) return m;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            m = new Material(sh);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Cull")) m.SetInt("_Cull", 0);
            s_projMats[key] = m;
            return m;
        }

        private readonly List<GameObject> _tracerPool = new List<GameObject>();
        private struct Tracer { public GameObject Go; public float Age, Dur; public Vector3 From, To; }
        private readonly List<Tracer> _tracers = new List<Tracer>();

        /// <summary>Client-side tracer for instant-hit ship shots (muzzle-visible cannon fire).</summary>
        public void SpawnTracer(float fx, float fz, float tx, float tz, Color color)
        {
            var a = ToUnity(fx, fz); a.y = 0.45f;
            var b = ToUnity(tx, tz); b.y = 0.3f;
            SpawnTracerWorld(a, b, color);
        }

        public void SpawnTracerWorld(Vector3 from, Vector3 to, Color color)
        {
            if (_tracerPool.Count == 0 && projectilePrefab != null) EnsurePool(_tracerPool, projectilePrefab, 16);
            GameObject go = null;
            foreach (var g in _tracerPool) if (!g.activeSelf) { go = g; break; }
            if (go == null) return;
            go.SetActive(true);
            var r = go.GetComponentInChildren<Renderer>();
            if (r != null) r.sharedMaterial = ProjMat("tracer" + color.GetHashCode(), color);
            go.transform.position = from;
            go.transform.LookAt(to);
            go.transform.localScale = new Vector3(0.16f, 0.16f, 0.9f);
            _tracers.Add(new Tracer { Go = go, Age = 0f, Dur = 0.34f, From = from, To = to });
        }

        private void UpdateTracers(float dt)
        {
            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                var t = _tracers[i];
                t.Age += dt;
                float k = t.Age / t.Dur;
                if (k >= 1f) { t.Go.SetActive(false); _tracers.RemoveAt(i); continue; }
                t.Go.transform.position = Vector3.Lerp(t.From, t.To, k) + new Vector3(0f, Mathf.Sin(k * Mathf.PI) * 0.25f, 0f);
                _tracers[i] = t;
            }
        }

        private readonly List<GameObject> _puffPool = new List<GameObject>();
        private struct Puff { public GameObject Go; public float Age; }
        private readonly List<Puff> _puffs = new List<Puff>();

        /// <summary>Soft muzzle-smoke puff (expanding translucent sphere) at a world position.</summary>
        public void SpawnMuzzlePuff(Vector3 worldPos)
        {
            if (_puffPool.Count == 0 && projectilePrefab != null) EnsurePool(_puffPool, projectilePrefab, 24);
            GameObject go = null;
            foreach (var g in _puffPool) if (!g.activeSelf) { go = g; break; }
            if (go == null) return;
            go.SetActive(true);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.35f;
            var r = go.GetComponentInChildren<Renderer>();
            if (r != null)
            {
                var m = ProjMat("puff", new Color(0.85f, 0.86f, 0.88f));
                r.sharedMaterial = m;
            }
            _puffs.Add(new Puff { Go = go, Age = 0f });
        }

        private void UpdatePuffs(float dt)
        {
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var pf = _puffs[i];
                pf.Age += dt;
                if (pf.Age >= 0.65f) { pf.Go.SetActive(false); _puffs.RemoveAt(i); continue; }
                float sc = 0.4f + pf.Age * 1.5f;
                pf.Go.transform.localScale = Vector3.one * sc;
                pf.Go.transform.position += new Vector3(0f, dt * 0.35f, 0f);
                _puffs[i] = pf;
            }
        }

        private void SetProjColor(GameObject go, Projectile p)
        {
            var r = go.GetComponentInChildren<Renderer>();
            if (r == null) return;
            Color c = p.ColorKey switch
            {
                "orb" => new Color(0.91f, 0.47f, 0.98f),
                "cannon" => new Color(0.16f, 0.16f, 0.19f),
                "keg" => new Color(0.98f, 0.72f, 0.24f),
                "anchor" => new Color(0.58f, 0.64f, 0.72f),
                "kraken" => new Color(0.75f, 0.52f, 0.99f),
                _ => new Color(0.99f, 0.88f, 0.28f)
            };
            r.sharedMaterial = ProjMat(p.ColorKey ?? "bullet", c);
        }

        public void SyncWaves(MatchSim sim)
        {
            int idx = 0;
            foreach (var w in sim.Waves)
            {
                var go = Take(_wavePool, wavePrefab, ref idx);
                if (go == null) continue;
                var pos = ToUnity(0f, w.Z);
                pos.y = 0.22f + Mathf.Sin(_waveTime * 6f) * 0.05f;
                go.transform.position = pos;
            }
            for (int i = idx; i < _wavePool.Count; i++) _wavePool[i].SetActive(false);
        }

        public void SpawnRingFx(float htmlX, float htmlZ, Color color, float radiusHtml, float dur = 0.45f)
        {
            int idx = 0;
            GameObject go = null;
            // reuse inactive first
            foreach (var g in _fxPool) if (!g.activeSelf) { go = g; break; }
            if (go == null) return;
            go.SetActive(true);
            var pos = ToUnity(htmlX, htmlZ); pos.y = 0.06f;
            go.transform.position = pos;
            float toR = Mathf.Max(0.2f, radiusHtml * 0.01f);
            go.transform.localScale = new Vector3(toR * 0.3f, 1f, toR * 0.3f);
            var rend = go.GetComponentInChildren<Renderer>();
            if (rend != null) { rend.material.color = color; }
            _fx.Add(new Fx { Go = go, Age = 0f, Dur = dur, FromR = toR * 0.3f, ToR = toR, Rend = rend });
            _ = idx;
        }

        private void UpdateFx(float dt)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i];
                f.Age += dt;
                float t = f.Age / f.Dur;
                if (t >= 1f) { f.Go.SetActive(false); _fx.RemoveAt(i); continue; }
                float r = Mathf.Lerp(f.FromR, f.ToR, t);
                f.Go.transform.localScale = new Vector3(r, 1f, r);
                _fx[i] = f;
            }
        }

        public void ShowPlacement(float htmlX, float htmlZ, float radiusHtml, bool valid, Material okMat, Material badMat)
        {
            if (placementRing == null) return;
            placementRing.SetActive(true);
            var pos = ToUnity(htmlX, htmlZ); pos.y = 0.04f;
            float d = Mathf.Max(0.4f, radiusHtml * 0.01f * 2f);
            placementRing.transform.position = pos;
            placementRing.transform.localScale = new Vector3(d, 1f, d);
            var r = placementRing.GetComponentInChildren<Renderer>();
            if (r != null) r.sharedMaterial = valid ? okMat : badMat;
        }

        public void HidePlacement() { if (placementRing != null) placementRing.SetActive(false); }

        public void ClearDynamic()
        {
            foreach (var g in _projPool) g.SetActive(false);
            foreach (var g in _wavePool) g.SetActive(false);
            foreach (var g in _fxPool) g.SetActive(false);
            _fx.Clear();
            HidePlacement();
        }
    }
}
