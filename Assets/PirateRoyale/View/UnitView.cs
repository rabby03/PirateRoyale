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

        private void Awake() => Collect();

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
                _barGroup.rotation = billboardCam != null ? billboardCam.transform.rotation : Quaternion.Euler(-50f, 0f, 0f);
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
                _label.transform.rotation = billboardCam.transform.rotation;
            }
        }
    }
}
