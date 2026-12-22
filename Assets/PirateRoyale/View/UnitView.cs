using PirateRoyale.Core;
using PirateRoyale.Data;
using TMPro;
using UnityEngine;
using Terrain = PirateRoyale.Data.Terrain;

namespace PirateRoyale.View
{
    /// <summary>One pooled unit visual. Prefab structure created by the Editor builder:
    /// Shadow, Ring, BodyPart* (team tinted), FixedPart* (untinted), BarGroup(Bg,Fg), Label (TMP 3D).</summary>
    public class UnitView : MonoBehaviour
    {
        public int EntityId;
        public string PrefabKey;
        private Renderer[] _tint;
        private Transform _barGroup;
        private Transform _fg;
        private TextMeshPro _label;
        private Vector3 _prevPos;
        private bool _hasPrev;
        private float _baseBarY = 0.85f;
        private float _fgFullW = 0.34f;

        private bool _barBuilt;
        private static Material s_barBorderMat, s_barBgMat, s_barFgMat;

        private void Awake() => Collect();

        private static Material BarMat(ref Material slot, Color c)
        {
            if (slot != null) return slot;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            slot = new Material(sh);
            if (slot.HasProperty("_BaseColor")) slot.SetColor("_BaseColor", c);
            if (slot.HasProperty("_Color")) slot.SetColor("_Color", c);
            if (slot.HasProperty("_Cull")) slot.SetInt("_Cull", 0);
            return slot;
        }

        private static GameObject BarBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        /// <summary>Builds fresh box health bars at runtime (works even before prefabs are regenerated).</summary>
        private void EnsureBar(float barW, float barY)
        {
            if (_barBuilt) return;
            _barBuilt = true;
            if (_barGroup == null)
            {
                var go = new GameObject("BarGroup");
                go.transform.SetParent(transform, false);
                _barGroup = go.transform;
            }
            for (int i = _barGroup.childCount - 1; i >= 0; i--) Destroy(_barGroup.GetChild(i).gameObject);
            _barGroup.localPosition = new Vector3(0f, barY, 0f);
            BarBox(_barGroup, "Border", Vector3.zero, new Vector3(barW + 0.07f, 0.19f, 0.04f), BarMat(ref s_barBorderMat, new Color(0.04f, 0.04f, 0.05f)));
            BarBox(_barGroup, "Bg", new Vector3(0f, 0f, 0.002f), new Vector3(barW, 0.13f, 0.045f), BarMat(ref s_barBgMat, new Color(0.42f, 0.44f, 0.47f)));
            var fg = BarBox(_barGroup, "Fg", new Vector3(0f, 0f, 0.004f), new Vector3(barW - 0.05f, 0.085f, 0.05f), BarMat(ref s_barFgMat, Color.white));
            _fg = fg.transform;
            _fgFullW = barW - 0.05f;
            _barGroup.gameObject.SetActive(true);
        }

        private void Collect()
        {
            if (_tint != null) return;
            var renders = GetComponentsInChildren<Renderer>(true);
            var tint = new System.Collections.Generic.List<Renderer>();
            foreach (var r in renders)
            {
                string n = r.transform.name;
                if (n == "Shadow" || n == "Ring" || r.transform.IsChildOf(BarGroupOrNull())) continue;
                if (n.StartsWith("Fixed")) continue;
                if (r is SpriteRenderer) continue;
                // TextMeshPro renders are TMP classes, skip by component type name
                if (r.GetType().Name.StartsWith("TextMeshPro")) continue;
                tint.Add(r);
            }
            _tint = tint.ToArray();
            _barGroup = BarGroupOrNull();
            if (_barGroup != null)
            {
                _fg = _barGroup.Find("Fg");
                _baseBarY = _barGroup.localPosition.y;
                if (_fg != null) _fgFullW = Mathf.Abs(_fg.localScale.x);
            }
            _label = GetComponentInChildren<TextMeshPro>(true);
        }

        private Transform BarGroupOrNull()
        {
            var t = transform.Find("BarGroup");
            return t;
        }

        public void Bind(Entity e, CardData def, Material playerMat, Material enemyMat, Material ringPlayerMat, Material ringEnemyMat)
        {
            Collect();
            float barW = e.Role == UnitRole.King ? 0.9f : e.IsShip ? 0.75f : e.Role == UnitRole.Ship ? 0.8f : e.Role == UnitRole.Tank ? 0.65f : 0.55f;
            float barY = e.Role == UnitRole.King ? 2.4f : e.IsShip ? 2.3f : e.Role == UnitRole.Ship ? 1.6f : e.Role == UnitRole.Building ? 1.3f : e.Role == UnitRole.Tank ? 1.5f : 1.2f;
            EnsureBar(barW, barY);
            if (_label != null)
            {
                _label.transform.localPosition = new Vector3(0f, barY + 0.32f, 0f);
                _label.transform.localScale = Vector3.one * 0.006f;
            }
            EntityId = e.Id;
            PrefabKey = e.IsShip ? e.CardId : e.CardId;
            var mat = e.Side == Side.Player ? playerMat : enemyMat;
            if (mat != null) foreach (var r in _tint) r.sharedMaterial = mat;
            var ring = transform.Find("Ring");
            if (ring != null)
            {
                var rr = ring.GetComponent<Renderer>();
                var rm = e.Side == Side.Player ? ringPlayerMat : ringEnemyMat;
                if (rr != null && rm != null) rr.sharedMaterial = rm;
            }
            if (_fg != null)
            {
                var fr = _fg.GetComponent<Renderer>();
                if (fr != null)
                {
                    var mpb = new MaterialPropertyBlock();
                    fr.GetPropertyBlock(mpb);
                    mpb.SetColor("_Color", e.Side == Side.Player ? new Color(0.2f, 0.85f, 0.32f) : new Color(0.95f, 0.35f, 0.3f));
                    if (fr.sharedMaterial != null && fr.sharedMaterial.HasProperty("_BaseColor")) mpb.SetColor("_BaseColor", e.Side == Side.Player ? new Color(0.2f, 0.85f, 0.32f) : new Color(0.95f, 0.35f, 0.3f));
                    fr.SetPropertyBlock(mpb);
                }
            }
            if (_label != null) { _label.text = def != null ? def.ShortLabel : (e.Role == UnitRole.King ? "KING" : "SHIP"); _label.gameObject.SetActive(true); }
            if (_barGroup != null) _barGroup.gameObject.SetActive(true);
            _hasPrev = false;
            gameObject.SetActive(true);
        }

        public void Sync(Entity e, float waveTime, Camera cam)
        {
            bool air = e.TerrainType == Terrain.Air;
            float bob = air ? 0.52f + Mathf.Sin(waveTime * 5f + e.Id * 1.7f) * 0.07f : Mathf.Sin(waveTime * 3f + e.Id) * 0.02f;
            var pos = ArenaView.ToUnity(e.X, e.Z);
            pos.y = (e.IsShip ? 0.05f : 0f) + bob;
            if (e.Hp <= 0f && e.IsShip)
            {
                // Sinking animation for arena ships.
                pos.y = Mathf.Max(-0.5f, pos.y - 0.35f);
                transform.rotation = Quaternion.Euler(18f, transform.rotation.eulerAngles.y, 24f);
            }
            transform.position = pos;

            if (_hasPrev)
            {
                var d = pos - _prevPos; d.y = 0f;
                if (d.sqrMagnitude > 0.0000001f)
                {
                    float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                }
            }
            else
            {
                transform.rotation = Quaternion.Euler(0f, e.Side == Side.Player ? 0f : 180f, 0f);
            }
            _prevPos = pos; _hasPrev = true;

            var billboardCam = cam != null ? cam : Camera.main;
            if (_barGroup != null)
            {
                if (billboardCam != null) _barGroup.LookAt(billboardCam.transform.position);
                else _barGroup.rotation = Quaternion.Euler(-50f, 0f, 0f);
                float pct = e.MaxHp > 0f ? Mathf.Clamp01(e.Hp / e.MaxHp) : 0f;
                if (_fg != null)
                {
                    var s = _fg.localScale;
                    s.x = Mathf.Max(0.001f, _fgFullW * pct);
                    _fg.localScale = s;
                    var lp = _fg.localPosition;
                    lp.x = -(_fgFullW - s.x) * 0.5f;
                    _fg.localPosition = lp;
                }
                _barGroup.gameObject.SetActive(e.Hp > 0f); // always visible while alive (Clash-style)
            }
            if (_label != null && billboardCam != null)
            {
                _label.transform.LookAt(billboardCam.transform.position);
            }
        }
    }
}
