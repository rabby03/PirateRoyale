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

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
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
        }

        public void SyncBeacon(Side? owner)
        {
            Color c = owner == Side.Player ? new Color(0.22f, 0.74f, 0.97f)
                : owner == Side.Enemy ? new Color(0.97f, 0.44f, 0.44f)
                : new Color(0.98f, 0.80f, 0.08f);
            if (_beaconMat != null) _beaconMat.color = c;
            if (beaconRingRenderer != null && beaconRingRenderer.material != null) beaconRingRenderer.material.color = c;
        }

        public void SyncProjectiles(MatchSim sim, BalanceData bal)
        {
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
                    go.transform.localScale = Vector3.one * (p.Kind == ProjKind.Bullet ? 0.7f : 1.1f);
                    go.transform.rotation = Quaternion.identity;
                }
                go.transform.position = pos;
                SetProjColor(go, p);
            }
            for (int i = idx; i < _projPool.Count; i++) _projPool[i].SetActive(false);
        }

        private void SetProjColor(GameObject go, Projectile p)
        {
            var r = go.GetComponentInChildren<Renderer>();
            if (r == null) return;
            Color c = p.ColorKey switch
            {
                "orb" => new Color(0.91f, 0.47f, 0.98f),
                "cannon" => new Color(0.99f, 0.57f, 0.14f),
                "keg" => new Color(0.98f, 0.72f, 0.24f),
                "anchor" => new Color(0.58f, 0.64f, 0.72f),
                "kraken" => new Color(0.75f, 0.52f, 0.99f),
                _ => new Color(0.99f, 0.88f, 0.28f)
            };
            r.GetComponent<Renderer>().material.color = c;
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
