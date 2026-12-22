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

        private bool _modelTried;
        private bool _barBuilt;
        private static Material s_barBorderMat, s_barBgMat, s_barFgMat;

        /// <summary>Arena ships (king + flanks): if this ship has a scene template (ShipTemplates group,
        /// edited visually in the editor), clone its children under a "Model" holder and hide the built-in
        /// primitive parts. Template transforms are preserved exactly as placed in the scene.</summary>
        private Transform _shipTemplate;
        private void EnsureArenaShipModel(Entity e)
        {
            if (_modelTried) return;
            _modelTried = true;
            if (!e.IsShip) return;
            if (transform.Find("Model") != null) return;
            var tmpl = _shipTemplate;
            if (tmpl == null || tmpl.childCount == 0) return;
            bool hasRenderable = false;
            foreach (Transform child in tmpl)
                if (child.GetComponentInChildren<Renderer>(true) != null) { hasRenderable = true; break; }
            if (!hasRenderable) return;
            var holder = new GameObject("Model");
            holder.transform.SetParent(transform, false);
            foreach (Transform child in tmpl)
            {
                var clone = Instantiate(child.gameObject, holder.transform, false);
                clone.SetActive(true);
            }
            foreach (Transform child in transform)
            {
                string n = child.name;
                if (n == "Shadow" || n == "Ring" || n == "BarGroup" || n == "Label" || n == "Model") continue;
                child.gameObject.SetActive(false);
            }
        }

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

        private static Material s_sailMatPlayer, s_sailMatEnemy;

        private static Material SailMat(bool player)
        {
            ref Material slot = ref player ? ref s_sailMatPlayer : ref s_sailMatEnemy;
            if (slot != null) return slot;
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            slot = new Material(sh);
            var tex = GenerateSailTexture(player ? new Color(0.08f, 0.38f, 0.85f) : new Color(0.85f, 0.12f, 0.1f));
            if (slot.HasProperty("_BaseColorMap")) slot.SetTexture("_BaseColorMap", tex);
            if (slot.HasProperty("_MainTex")) slot.SetTexture("_MainTex", tex);
            if (slot.HasProperty("_BaseColor")) slot.SetColor("_BaseColor", Color.white);
            if (slot.HasProperty("_Color")) slot.SetColor("_Color", Color.white);
            if (slot.HasProperty("_Cull")) slot.SetInt("_Cull", 0);
            return slot;
        }

        /// <summary>Procedural 256x256 sail texture: team-colour field, white border stripe, skull + crossbones.</summary>
        private static Texture2D GenerateSailTexture(Color bg)
        {
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "SailTexture", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[N * N];
            var bone = new Color(0.96f, 0.95f, 0.9f);
            var dark = new Color(0.05f, 0.05f, 0.06f);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                Color c = bg;
                // border stripe
                if (x < 10 || x >= N - 10 || y < 10 || y >= N - 10) c = bone;
                float u = x, v = y;
                // crossbones (two diagonal bars through centre, drawn under skull)
                float d1 = Mathf.Abs((v - 128f) - (u - 128f) * 0.7f);
                float d2 = Mathf.Abs((v - 128f) + (u - 128f) * 0.7f);
                if ((d1 < 9f || d2 < 9f) && u > 40 && u < 216 && v > 45 && v < 211) c = bone;
                // skull head (ellipse) + jaw
                float ex = (u - 128f) / 56f, ey = (v - 138f) / 50f;
                if (ex * ex + ey * ey < 1f) c = bone;
                if (u > 102 && u < 154 && v > 76 && v < 108) c = bone;
                // eye sockets + nose
                float l1 = (u - 106f) / 13f, l2 = (v - 142f) / 15f;
                if (l1 * l1 + l2 * l2 < 1f) c = dark;
                float r1 = (u - 150f) / 13f;
                if (r1 * r1 + l2 * l2 < 1f) c = dark;
                if (u > 122 && u < 134 && v > 116 && v < 132) c = dark;
                // teeth lines on jaw
                if (v > 84 && v < 100 && (int)u % 13 < 3 && u > 104 && u < 152) c = dark;
                px[y * N + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static bool MaterialHasTexture(Material m)
        {
            if (m == null) return false;
            if (m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null) return true;
            if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null) return true;
            return false;
        }

        private bool _shipPolished;
        private static Material s_woodMat, s_ironMat, s_goldMat, s_whiteMat;

        /// <summary>Restyles ship parts at runtime (wood hull, team sail + skull, iron cannons, gold trim)
        /// so ships look right even with older prefabs. Runs once per pooled view.</summary>
        private void PolishShips(Entity e, Material playerMat, Material enemyMat)
        {
            if (_shipPolished) return;
            _shipPolished = true;
            var shadow = transform.Find("Shadow");
            if (shadow != null) shadow.localScale = new Vector3(shadow.localScale.x * 0.8f, shadow.localScale.y * 0.8f, 1f);
            if (!(e.IsShip || e.Role == UnitRole.Ship)) { FindMuzzle(); return; }
            var wood = BarMat(ref s_woodMat, new Color(0.52f, 0.34f, 0.17f));
            var iron = BarMat(ref s_ironMat, new Color(0.22f, 0.23f, 0.26f));
            var gold = BarMat(ref s_goldMat, new Color(0.95f, 0.75f, 0.2f));
            var team = e.Side == Side.Player ? playerMat : enemyMat;
            Transform hull = null, sail = null;
            var modelHolder = transform.Find("Model");
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                string n = r.transform.name;
                if (modelHolder != null && r.transform.IsChildOf(modelHolder))
                {
                    // FBX model: keep its materials EXCEPT sails/pennants, which take team colours
                    // (models ship with plain white sails — colouring them is what makes the flag read).
                    bool isSail = n.IndexOf("Sail", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isFlag = n.IndexOf("Pennant", System.StringComparison.OrdinalIgnoreCase) >= 0
                        || (n.IndexOf("Flag", System.StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Flagship", System.StringComparison.OrdinalIgnoreCase) < 0);
                    if (isFlag && team != null) r.sharedMaterial = team;
                    else if (isSail)
                    {
                        // FBX sail slots often carry a plain gold/white material (no usable texture) — that
                        // orange/gold wash is what we must remove. Keep only builder-baked textured mats.
                        bool builderTextured = r.sharedMaterial != null && r.sharedMaterial.name.Contains("SailMat");
                        if (!builderTextured) r.sharedMaterial = SailMat(e.Side == Side.Player);
                    }
                    continue;
                }
                if (n.Contains("Hull") || n.Contains("Bow")) { r.sharedMaterial = wood; if (hull == null) hull = r.transform; }
                else if (n.Contains("Sail")) { if (team != null) r.sharedMaterial = team; sail = r.transform; }
                else if (n.Contains("Cannon") || n.Contains("Turret") || n.Contains("Bow Chaser") || n.Contains("Broadside") || n.Contains("Muzzle")) r.sharedMaterial = iron;
            }
            FindMuzzle();
            if (hull != null && hull.parent == transform)
            {
                var trim = BarBox(transform, "FixedPart_TrimRuntime", new Vector3(hull.localPosition.x, hull.localPosition.y + hull.localScale.y * 0.5f + 0.01f, hull.localPosition.z + 0.04f),
                    new Vector3(hull.localScale.x + 0.04f, 0.045f, hull.localScale.z * 0.85f), gold);
                trim.transform.localRotation = hull.localRotation;
            }
            if (sail != null && sail.parent == transform) // primitive prefabs only; FBX models carry their own sails/ornaments
            {
                float sw = sail.localScale.x;
                float fz = sail.localPosition.z + sail.localScale.z * 0.5f + 0.015f;
                var white = BarMat(ref s_whiteMat, new Color(0.97f, 0.98f, 0.99f));
                var head = BarBox(transform, "FixedPart_SkullHeadRT", new Vector3(sail.localPosition.x, sail.localPosition.y + sw * 0.06f, fz), new Vector3(sw * 0.4f, sw * 0.34f, 0.03f), white);
                head.transform.localRotation = sail.localRotation;
                var jaw = BarBox(transform, "FixedPart_SkullJawRT", new Vector3(sail.localPosition.x, sail.localPosition.y - sw * 0.16f, fz), new Vector3(sw * 0.24f, sw * 0.15f, 0.03f), white);
                jaw.transform.localRotation = sail.localRotation;
                foreach (float sx in new[] { -1f, 1f })
                {
                    var eye = BarBox(transform, "FixedPart_SkullEyeRT", new Vector3(sail.localPosition.x + sx * sw * 0.1f, sail.localPosition.y + sw * 0.08f, fz + 0.02f), new Vector3(sw * 0.09f, sw * 0.09f, 0.02f), iron);
                    eye.transform.localRotation = sail.localRotation;
                }
            }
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
            // no border: light gray track with fill inset by even padding
            BarBox(_barGroup, "Bg", new Vector3(0f, 0f, 0.002f), new Vector3(barW, 0.1f, 0.045f), BarMat(ref s_barBgMat, new Color(0.55f, 0.57f, 0.6f)));
            var fg = BarBox(_barGroup, "Fg", new Vector3(0f, 0f, 0.004f), new Vector3(barW - 0.055f, 0.068f, 0.05f), BarMat(ref s_barFgMat, Color.white));
            _fg = fg.transform;
            _fgFullW = barW - 0.055f;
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

        private Transform _muzzle;
        private bool _isShipLike;
        private float _desiredYaw;
        private bool _hasDesiredYaw;

        /// <summary>Yaw this ship toward a target (used when firing, so the bow gun faces the enemy).</summary>
        public void FaceToward(Vector3 worldTarget)
        {
            var d = worldTarget - transform.position; d.y = 0f;
            if (d.sqrMagnitude < 0.0001f) return;
            _desiredYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            _hasDesiredYaw = true;
        }

        /// <summary>World position of the heavy gun muzzle (FBX "Bow Chaser / Muzzle" node), if this ship has one.</summary>
        public bool TryGetMuzzleWorld(out Vector3 pos)
        {
            if (_muzzle != null) { pos = _muzzle.position; return true; }
            pos = transform.position + Vector3.up * 0.45f;
            return false;
        }

        private void FindMuzzle()
        {
            if (_muzzle != null) return;
            // Fire only from the front cannon (per design); no broadside/other guns.
            string[] priority = { "muzzle_blue", "muzzle_red", "Front_Cannon", "Front Cannon", "Muzzle Brake", "Heavy Bow Gun" };
            var all = GetComponentsInChildren<Transform>(true);
            Transform gun = null;
            foreach (string kw in priority)
            {
                foreach (var t in all)
                {
                    string n = t.name;
                    if (n.Contains("Hoop")) continue;
                    if (n.IndexOf(kw, System.StringComparison.OrdinalIgnoreCase) >= 0) { gun = t; break; }
                }
                if (gun != null) break;
            }
            if (gun == null) return;
            // Attach an explicit muzzle marker at the barrel tip (farthest point of the gun's bounds
            // from the ship centre), so shots/puffs/flashes originate at the muzzle and track yaw.
            var marker = new GameObject("FrontCannonMuzzle");
            marker.transform.SetParent(gun, false);
            var bounds = default(Bounds); bool has = false;
            foreach (var r in gun.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { bounds = r.bounds; has = true; } else bounds.Encapsulate(r.bounds);
            }
            if (has)
            {
                Vector3 dir = bounds.center - transform.position; dir.y = 0f;
                if (dir.sqrMagnitude < 0.0001f) dir = gun.forward;
                dir.Normalize();
                float ext = bounds.extents.x * Mathf.Abs(dir.x) + bounds.extents.z * Mathf.Abs(dir.z);
                Vector3 tip = bounds.center + dir * ext;
                tip.y = bounds.center.y;
                marker.transform.position = tip;
            }
            _muzzle = marker.transform;
        }

        public void Bind(Entity e, CardData def, Material playerMat, Material enemyMat, Material ringPlayerMat, Material ringEnemyMat, string prefabKey = null, Transform shipTemplate = null)
        {
            Collect();
            float barW = e.Role == UnitRole.King ? 0.62f : e.IsShip ? 0.52f : e.Role == UnitRole.Ship ? 0.48f : e.Role == UnitRole.Building ? 0.55f : e.Role == UnitRole.Tank ? 0.5f : 0.42f;
            float barY = e.Role == UnitRole.King ? 2.18f : e.IsShip ? 2.08f : e.Role == UnitRole.Ship ? 1.38f : e.Role == UnitRole.Building ? 1.18f : e.Role == UnitRole.Tank ? 1.32f : 1.02f;
            _isShipLike = e.IsShip || e.Role == UnitRole.Ship;
            EnsureBar(barW, barY);
            _shipTemplate = shipTemplate;
            EnsureArenaShipModel(e); // clone template BEFORE tint/polish so sail tint + muzzle search see the model
            if (_label != null)
            {
                _label.transform.localPosition = new Vector3(0f, barY + 0.24f, 0f);
                _label.transform.localScale = Vector3.one * 0.0045f;
            }
            EntityId = e.Id;
            PrefabKey = !string.IsNullOrEmpty(prefabKey) ? prefabKey : e.CardId;
            var mat = e.Side == Side.Player ? playerMat : enemyMat;
            if (mat != null) foreach (var r in _tint) r.sharedMaterial = mat;
            PolishShips(e, playerMat, enemyMat); // after tint so wood/iron/sail-team overrides stick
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

            if (_isShipLike && _hasDesiredYaw)
            {
                float cur = transform.eulerAngles.y;
                float delta = Mathf.DeltaAngle(cur, _desiredYaw);
                float step = Mathf.Clamp01(Time.deltaTime * 7f);
                transform.rotation = Quaternion.Euler(0f, cur + delta * step, 0f);
            }
            else if (_hasPrev)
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
