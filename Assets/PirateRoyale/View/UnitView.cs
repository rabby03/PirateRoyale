
using System;
using PirateRoyale.Core;
using PirateRoyale.Data;
using TMPro;
using UnityEngine;
using Terrain = PirateRoyale.Data.Terrain;

namespace PirateRoyale.View
{
    /// <summary>
    /// Controls the visual representation of a pooled unit.
    /// Preserves original prefab models, materials and textures.
    /// Health bars dynamically position themselves above model bounds.
    /// Health bars and labels are never rotated by this script.
    /// </summary>
    public class UnitView : MonoBehaviour
    {
        public int EntityId;
        public string PrefabKey;

        private Transform _barGroup;
        private Transform _fg;
        private TextMeshPro _label;

        private Vector3 _prevPos;
        private bool _hasPrev;

        private float _fgFullW = 0.54f;
        private bool _barBuilt;

        /// <summary>World-space health-bar length for this unit, set in Bind by
        /// class (king widest, gunboat ~55% of king, troops per-class). The bar
        /// group is counter-scaled by 1/root-lossy-scale each frame so this
        /// length holds whatever the root's scale (gunboat auto-fit, prefab
        /// visual scale, ...). Ships ignore any prefab-baked BarGroup.</summary>
        private float _barWorldWidth = 0.62f;
        private string _labelPrefix = "";
        private int _lastHpShown = -1;

        private static Material s_barBgMat;
        private static Material s_barFgMat;

        private Transform _muzzle;

        private bool _isShipLike;
        private float _desiredYaw;
        private bool _hasDesiredYaw;

        private WaterSurfaceController _water;
        private float _wakeTimer;
        private bool _wakeSide;
        private bool _lapBow;

        // Dynamic hull buoyancy (heave/pitch/roll rigid body). XZ stays owned
        // by the sim; this body owns Y + pitch/roll only.
        private readonly ShipFloatBody _floatBody = new ShipFloatBody();
        private ShipFloatParams _floatParams;
        private bool _floatParamsChosen;
        private readonly float[] _sampleAlong = new float[6];
        private readonly float[] _sampleAcross = new float[6];
        private readonly float[] _sampleHeights = new float[6];
        private readonly float[] _sampleVelY = new float[6];
        private Vector3 _velSmooth;
        private float _prevYawDeg;
        private float _fwdAccelSmooth;
        private float _prevSpeedAlong;
        private float _plungeCooldown;

        /// <summary>True while this unit is floating on water (drives event splashes).</summary>
        public bool OnWaterNow { get; private set; }

        /// <summary>Planar speed (m/s, Unity units) of this unit, smoothed.</summary>
        public float WaterSpeed => _velSmooth.magnitude;

        /// <summary>Velocity of the hull in world space (m/s, XZ).</summary>
        public Vector3 WaterVelocity => _velSmooth;

        /// <summary>Collision/wave-slap impulse into the buoyancy body.</summary>
        public void ApplyWaterImpulse(float heaveVel, float pitchVelDeg, float rollVelDeg)
            => _floatBody.ApplyImpulse(heaveVel, pitchVelDeg, rollVelDeg);

        /// <summary>External splash at a world point on this unit (nosing a
        /// shore, debris, another hull's wake slap).</summary>
        public void SplashAt(Vector3 worldPos, float radius, float strength)
        {
            if (_water != null)
            {
                worldPos.y = 0f;
                _water.EmitSplash(worldPos, radius, strength);
            }
        }

        private Transform _hullShadow;
        private Transform _hullShadowSoft;

        private static Material s_hullShadowMat;
        private static Material s_hullShadowSoftMat;

        private float _defaultYaw;

        [Header("Health Bar")]
        [SerializeField]
        private float _barHeightOffset = 0.18f;

        [Header("Ship Death")]
        [SerializeField]
        private float _sinkDuration = 3f;

        [SerializeField]
        private float _sinkDepth = 2f;

        [SerializeField]
        private float _sinkPitch = 25f;

        [SerializeField]
        private float _sinkRoll = 35f;

        private bool _isSinking;
        private float _sinkTimer;
        private Vector3 _sinkStartPosition;
        private Quaternion _sinkStartRotation;
        private ArenaView _arena;
        private float _sinkSize = 1f;
        private int _sinkSplashStage;

        public bool IsSinking => _isSinking;

        // ----------------------------------------------------
        // HEALTH BAR MATERIALS
        // ----------------------------------------------------

        private static Material BarMat(ref Material slot, Color color)
        {
            if (slot != null)
                return slot;

            Shader shader =
                Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Standard");

            if (shader == null)
                return null;

            slot = new Material(shader);

            if (slot.HasProperty("_BaseColor"))
                slot.SetColor("_BaseColor", color);

            if (slot.HasProperty("_Color"))
                slot.SetColor("_Color", color);

            if (slot.HasProperty("_Cull"))
                slot.SetInt("_Cull", 0);

            return slot;
        }

        // ----------------------------------------------------
        // HULL SHADOW MATERIAL
        // ----------------------------------------------------

        private static Material HullShadowMat(
            ref Material slot,
            float alpha)
        {
            if (slot != null)
                return slot;

            Shader shader =
                Shader.Find("Universal Render Pipeline/Unlit");

            if (shader == null)
                shader = Shader.Find("Unlit/Color");

            if (shader == null)
                return null;

            slot = new Material(shader);

            Color shadowColor = new Color(
                0.12f,
                0.25f,
                0.30f,
                alpha
            );

            if (slot.HasProperty("_BaseColor"))
                slot.SetColor("_BaseColor", shadowColor);

            if (slot.HasProperty("_Color"))
                slot.SetColor("_Color", shadowColor);

            if (slot.HasProperty("_Surface"))
                slot.SetFloat("_Surface", 1f);

            if (slot.HasProperty("_Blend"))
                slot.SetFloat("_Blend", 0f);

            if (slot.HasProperty("_SrcBlend"))
                slot.SetInt(
                    "_SrcBlend",
                    (int)UnityEngine.Rendering.BlendMode.SrcAlpha
                );

            if (slot.HasProperty("_DstBlend"))
                slot.SetInt(
                    "_DstBlend",
                    (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha
                );

            if (slot.HasProperty("_ZWrite"))
                slot.SetInt("_ZWrite", 0);

            if (slot.HasProperty("_Cull"))
                slot.SetInt(
                    "_Cull",
                    (int)UnityEngine.Rendering.CullMode.Off
                );

            slot.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            slot.renderQueue = 3000;

            return slot;
        }

        // ----------------------------------------------------
        // HULL GROUNDING
        // ----------------------------------------------------

        private void EnsureHullGrounding(Entity entity)
        {
            bool onWater =
                _isShipLike &&
                entity.TerrainType != Terrain.Air;

            if (!onWater)
            {
                if (_hullShadow != null)
                    _hullShadow.gameObject.SetActive(false);

                if (_hullShadowSoft != null)
                    _hullShadowSoft.gameObject.SetActive(false);

                return;
            }

            float w, l;

            if (entity.Role == UnitRole.King)
            {
                w = 1.05f;
                l = 1.65f;
            }
            else if (entity.IsShip)
            {
                w = 0.85f;
                l = 1.3f;
            }
            else
            {
                w = 0.7f;
                l = 1.05f;
            }

            if (_hullShadow == null)
            {
                _hullShadowSoft = MakeHullDisc(
                    "HullShadowSoft",
                    0.052f,
                    HullShadowMat(ref s_hullShadowSoftMat, 0.10f)
                );

                _hullShadow = MakeHullDisc(
                    "HullShadow",
                    0.058f,
                    HullShadowMat(ref s_hullShadowMat, 0.20f)
                );
            }

            if (_hullShadowSoft != null)
            {
                _hullShadowSoft.localScale =
                    new Vector3(w * 1.35f, 0.03f, l * 1.3f);

                _hullShadowSoft.gameObject.SetActive(onWater);
            }

            if (_hullShadow != null)
            {
                _hullShadow.localScale =
                    new Vector3(w, 0.035f, l);

                _hullShadow.gameObject.SetActive(onWater);
            }
        }

        private Transform MakeHullDisc(
            string objectName,
            float y,
            Material material)
        {
            GameObject go =
                GameObject.CreatePrimitive(PrimitiveType.Sphere);

            go.name = objectName;

            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.transform.localRotation = Quaternion.identity;

            Collider col = go.GetComponent<Collider>();

            if (col != null)
                Destroy(col);

            Renderer rend = go.GetComponent<Renderer>();

            if (rend != null)
            {
                if (material != null)
                    rend.sharedMaterial = material;

                rend.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;

                rend.receiveShadows = false;
            }

            return go.transform;
        }

        // ----------------------------------------------------
        // HEALTH BAR CREATION
        // ----------------------------------------------------

        private void EnsureBar(float barWidth, float barY)
        {
            if (_barBuilt)
                return;

            _barBuilt = true;

            if (_barGroup == null)
            {
                GameObject go = new GameObject("BarGroup");
                go.transform.SetParent(transform, false);
                _barGroup = go.transform;
            }

            for (int i = _barGroup.childCount - 1; i >= 0; i--)
                Destroy(_barGroup.GetChild(i).gameObject);

            _barGroup.localPosition =
                new Vector3(0f, barY, 0f);

            // Capsule-shaped bar (rounded ends), rotated so its axis lies
            // along local X. Capsule primitive: total height 2, diameter 1,
            // axis Y — scale Y is half the total length (applied pre-rotation).
            BarCapsule(
                _barGroup,
                "Bg",
                new Vector3(0f, 0f, 0.002f),
                _barWorldWidth,
                Mathf.Clamp(_barWorldWidth * 0.09f, 0.07f, 0.13f),
                0.05f,
                BarMat(
                    ref s_barBgMat,
                    new Color(0.55f, 0.57f, 0.6f)
                )
            );

            GameObject foreground = BarCapsule(
                _barGroup,
                "Fg",
                new Vector3(0f, 0f, 0.004f),
                _barWorldWidth - 0.08f,
                Mathf.Clamp(_barWorldWidth * 0.06f, 0.05f, 0.09f),
                0.055f,
                BarMat(ref s_barFgMat, Color.white)
            );

            _fg = foreground.transform;
            _fgFullW = _barWorldWidth - 0.08f;

            // Raw FBX templates (gunboats) have no Label child — create one so
            // every unit shows its short label + remaining HP.
            if (GetComponentInChildren<TextMeshPro>(true) == null)
            {
                var labelGo = new GameObject("Label");
                labelGo.transform.SetParent(transform, false);
                var tmp = labelGo.AddComponent<TextMeshPro>();
                if (TMPro.TMP_Settings.defaultFontAsset != null)
                    tmp.font = TMPro.TMP_Settings.defaultFontAsset;
                tmp.fontSize = 48f;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMax = 64f;
                tmp.fontSizeMin = 12f;
                tmp.alignment = TMPro.TextAlignmentOptions.Center;
                tmp.enableWordWrapping = false;
                tmp.rectTransform.sizeDelta = new Vector2(220f, 50f);
                tmp.color = Color.white;
                tmp.outlineWidth = 0.25f;
                tmp.outlineColor = new Color(0f, 0f, 0f, 0.9f);
            }

            _barGroup.gameObject.SetActive(true);
        }

        private static GameObject BarCapsule(
            Transform parent,
            string objectName,
            Vector3 position,
            float totalLength,
            float thickness,
            float depth,
            Material material)
        {
            GameObject go =
                GameObject.CreatePrimitive(PrimitiveType.Capsule);

            go.name = objectName;

            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            go.transform.localScale =
                new Vector3(thickness, totalLength * 0.5f, depth);

            Collider collider = go.GetComponent<Collider>();

            if (collider != null)
                Destroy(collider);

            Renderer renderer = go.GetComponent<Renderer>();

            if (renderer != null && material != null)
                renderer.sharedMaterial = material;

            return go;
        }

        // ----------------------------------------------------
        // AUTOMATIC MODEL BOUNDS
        // ----------------------------------------------------

        private bool TryGetModelBounds(out Bounds bounds)
        {
            bounds = default;
            bool found = false;

            Renderer[] renderers =
                GetComponentsInChildren<Renderer>(true);

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled)
                    continue;

                if (_barGroup != null &&
                    (renderer.transform == _barGroup ||
                     renderer.transform.IsChildOf(_barGroup)))
                    continue;

                if (_label != null &&
                    (renderer.transform == _label.transform ||
                     renderer.transform.IsChildOf(_label.transform)))
                    continue;

                string objectName = renderer.gameObject.name;

                if (objectName.StartsWith(
                    "HullShadow",
                    StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!(renderer is MeshRenderer) &&
                    !(renderer is SkinnedMeshRenderer))
                    continue;

                Bounds rendererBounds = renderer.bounds;

                if (!found)
                {
                    bounds = rendererBounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(rendererBounds);
                }
            }

            return found;
        }

        // ----------------------------------------------------
        // HEALTH BAR POSITIONING
        // ----------------------------------------------------

        private void UpdateBarAnchor(Camera cam = null)
        {
            if (_barGroup == null)
                return;

            if (!TryGetModelBounds(out Bounds bounds))
                return;

            Vector3 anchor = new Vector3(
                bounds.center.x,
                bounds.max.y + _barHeightOffset,
                bounds.center.z
            );

            // Ships (king/gunboats): fixed bar behind the hull — shifted toward
            // the stern (away from facing) so it sits clear of the sail/mast
            // from the player's 2.5D camera, like a fixed UI tag on the ship.
            if (_isShipLike)
            {
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f)
                    fwd = Quaternion.Euler(0f, _defaultYaw, 0f) * Vector3.forward;
                fwd.Normalize();
                float hullLen = Mathf.Max(bounds.size.x, bounds.size.z);
                anchor -= fwd * hullLen * 0.22f;
            }

            // Constant world size for bar + label whatever the unit root scale
            // is (gunboat auto-fit, prefab visual scale): counter-scale by the
            // root's lossy scale so every bar keeps its class world length.
            Vector3 rootScale = transform.lossyScale;
            float avg = (Mathf.Abs(rootScale.x) + Mathf.Abs(rootScale.y) + Mathf.Abs(rootScale.z)) / 3f;
            float inv = avg > 0.0001f ? 1f / avg : 1f;
            _barGroup.localScale = Vector3.one * inv;

            _barGroup.position = anchor;
            // Level, fixed orientation like the troop bars (no billboard):
            // stays readable and level even when the hull pitches/rolls.
            _barGroup.rotation = Quaternion.identity;

            if (_label != null)
            {
                _label.transform.position = anchor + Vector3.up * 0.24f;
                _label.transform.rotation = Quaternion.identity;
                _label.transform.localScale = Vector3.one * (0.0045f * inv);
            }
        }

        // ----------------------------------------------------
        // RENDERER COLLECTION
        // ----------------------------------------------------

        private void Collect()
        {
            _barGroup = transform.Find("BarGroup");

            if (_barGroup != null)
            {
                _fg = _barGroup.Find("Fg");

                if (_fg != null)
                    _fgFullW = Mathf.Abs(_fg.localScale.y) * 2f; // capsule: total length = 2 * scale.y
            }

            _label = GetComponentInChildren<TextMeshPro>(true);
        }

        // ----------------------------------------------------
        // MUZZLE
        // ----------------------------------------------------

        public void FaceToward(Vector3 worldTarget)
        {
            if (_isSinking)
                return;

            Vector3 direction =
                worldTarget - transform.position;

            direction.y = 0f;

            if (direction.sqrMagnitude < 0.0001f)
                return;

            _desiredYaw =
                Mathf.Atan2(direction.x, direction.z) *
                Mathf.Rad2Deg;

            _hasDesiredYaw = true;
        }

        public bool TryGetMuzzleWorld(out Vector3 position)
        {
            if (_isSinking)
            {
                position = transform.position;
                return false;
            }

            if (_muzzle != null)
            {
                position = _muzzle.position;
                return true;
            }

            position =
                transform.position + Vector3.up * 0.45f;

            return false;
        }

        private void FindMuzzle()
        {
            if (_muzzle != null)
                return;

            // King FBX nodes are muzzle_blue/muzzle_red; gunboat nodes are
            // blue_muzzle/red_muzzle — match both orders, then any "muzzle".
            string[] priority =
            {
                "muzzle_blue",
                "muzzle_red",
                "blue_muzzle",
                "red_muzzle",
                "muzzle"
            };

            Transform[] all =
                GetComponentsInChildren<Transform>(true);

            Transform gun = null;

            foreach (string keyword in priority)
            {
                foreach (Transform child in all)
                {
                    string objectName = child.name;

                    if (objectName.IndexOf(
                        "Hoop",
                        StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    if (objectName.IndexOf(
                        keyword,
                        StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        gun = child;
                        break;
                    }
                }

                if (gun != null)
                    break;
            }

            if (gun == null)
                return;

            GameObject marker =
                new GameObject("FrontCannonMuzzle");

            marker.transform.SetParent(gun, false);

            Bounds bounds = default;
            bool hasBounds = false;

            foreach (Renderer renderer in
                gun.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            if (hasBounds)
            {
                Vector3 direction =
                    bounds.center - transform.position;

                direction.y = 0f;

                if (direction.sqrMagnitude < 0.0001f)
                    direction = gun.forward;

                direction.Normalize();

                float extent =
                    bounds.extents.x * Mathf.Abs(direction.x) +
                    bounds.extents.z * Mathf.Abs(direction.z);

                Vector3 tip =
                    bounds.center + direction * extent;

                tip.y = bounds.center.y;
                marker.transform.position = tip;
            }

            _muzzle = marker.transform;
        }

        // ----------------------------------------------------
        // SHIP SINKING
        // ----------------------------------------------------

        private void BeginSinking()
        {
            if (_isSinking)
                return;

            _isSinking = true;
            _sinkTimer = 0f;

            _sinkStartPosition = transform.position;
            _sinkStartRotation = transform.rotation;

            _hasDesiredYaw = false;
            _hasPrev = false;
            _sinkSplashStage = 0;

            // Sinking splash: displaced water erupts up around the hull —
            // tall crown + droplet burst scaled to hull size, plus a strong
            // expanding ripple. Smaller churn bursts follow as it rolls under
            // (see UpdateSinking stages).
            Vector3 splashPos = transform.position;
            splashPos.y = 0.03f;
            if (_arena != null)
                _arena.SpawnShipSplash(splashPos, _sinkSize);
            if (_water != null)
                _water.EmitSplash(splashPos, 1.0f * _sinkSize, 3.4f * _sinkSize);

            _wakeTimer = 999f;

            if (_barGroup != null)
                _barGroup.gameObject.SetActive(false);

            if (_label != null)
                _label.gameObject.SetActive(false);

            if (_hullShadow != null)
                _hullShadow.gameObject.SetActive(false);

            if (_hullShadowSoft != null)
                _hullShadowSoft.gameObject.SetActive(false);

            // Hide the muzzle marker. This is visual only;
            // the combat system must also reject dead attackers.
            if (_muzzle != null)
                _muzzle.gameObject.SetActive(false);
        }

        private void UpdateSinking()
        {
            _sinkTimer += Time.deltaTime;

            float t = Mathf.Clamp01(
                _sinkTimer / Mathf.Max(0.01f, _sinkDuration)
            );

            float smoothT = t * t * (3f - 2f * t);

            Vector3 targetPosition =
                _sinkStartPosition + Vector3.down * _sinkDepth;

            transform.position = Vector3.Lerp(
                _sinkStartPosition,
                targetPosition,
                smoothT
            );

            Quaternion deathRotation =
                _sinkStartRotation *
                Quaternion.Euler(
                    _sinkPitch,
                    0f,
                    _sinkRoll
                );

            transform.rotation = Quaternion.Slerp(
                _sinkStartRotation,
                deathRotation,
                smoothT
            );

            // Churn bursts as air escapes and the hull rolls under: stern
            // first, then bow, each smaller than the initial eruption.
            if ((_sinkSplashStage == 0 && t >= 0.3f) ||
                (_sinkSplashStage == 1 && t >= 0.6f))
            {
                int stage = _sinkSplashStage;
                _sinkSplashStage++;
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                float along = (stage == 0 ? -0.85f : 0.85f) * _sinkSize;
                Vector3 burstPos = transform.position + fwd * along;
                burstPos.y = 0.03f;
                float burstSize = _sinkSize * (stage == 0 ? 0.5f : 0.38f);
                if (_arena != null)
                    _arena.SpawnShipSplash(burstPos, burstSize);
                if (_water != null)
                    _water.EmitSplash(burstPos, 0.8f * burstSize, 2.2f * burstSize);
            }

            if (t >= 1f)
                gameObject.SetActive(false);
        }

        // ----------------------------------------------------
        // BIND
        // ----------------------------------------------------

        public void Bind(
            Entity entity,
            CardData definition,
            string prefabKey = null)
        {
            // Reset death animation for pooled reuse.
            _isSinking = false;
            _sinkTimer = 0f;

            _wakeTimer = 0f;
            _hasPrev = false;
            _hasDesiredYaw = false;
            _floatBody.Reset();
            OnWaterNow = false;
            _velSmooth = Vector3.zero;
            _fwdAccelSmooth = 0f;
            _prevSpeedAlong = 0f;
            _prevYawDeg = entity.Side == Side.Player ? 0f : 180f;
            _plungeCooldown = 0f;
            _floatParams = ShipFloatParams.ForClass(
                entity.Role == UnitRole.King ? ShipFloatClass.King :
                entity.CardId == "sideboat" ? ShipFloatClass.Skiff :
                entity.IsShip ? ShipFloatClass.Ship :
                entity.Role == UnitRole.Ship ? ShipFloatClass.SmallShip :
                ShipFloatClass.Skiff);
            _floatParamsChosen = true;

            // Sinking splash size by hull class (king biggest, skiff smallest).
            _sinkSize =
                entity.Role == UnitRole.King ? 1.6f :
                entity.CardId == "sideboat" ? 0.85f :
                entity.IsShip ? 1.3f :
                entity.Role == UnitRole.Ship ? 1.15f * (definition != null ? definition.VisualScale : 1f) :
                0.55f;
            _sinkSplashStage = 0;
            if (_arena == null)
                _arena = FindFirstObjectByType<ArenaView>();

            if (_muzzle != null)
                _muzzle.gameObject.SetActive(true);

            _isShipLike =
                entity.IsShip ||
                entity.Role == UnitRole.Ship;

            bool isKing =
                entity.Role == UnitRole.King;

            // Bar length in world units, proportional to hull/unit size like
            // the troop bars: king widest, gunboat ~55% of king, flank ships
            // and deployed ships in between, troops per class as before.
            float barWidth =
                isKing ? 1.35f :
                entity.CardId == "sideboat" ? 0.8f :
                entity.IsShip ? 1.1f :
                entity.Role == UnitRole.Ship ? 1.05f :
                entity.Role == UnitRole.Building ? 0.55f :
                entity.Role == UnitRole.Tank ? 0.5f : 0.42f;
            _barWorldWidth = barWidth;

            float barY =
                isKing ? 2.18f :
                entity.IsShip ? 2.08f :
                entity.Role == UnitRole.Ship ? 1.38f :
                entity.Role == UnitRole.Building ? 1.18f :
                entity.Role == UnitRole.Tank ? 1.32f : 1.02f;

            EnsureBar(barWidth, barY);
            Collect();

            EntityId = entity.Id;

            PrefabKey = !string.IsNullOrEmpty(prefabKey)
                ? prefabKey
                : entity.CardId;

            _defaultYaw =
                entity.Side == Side.Player ? 0f : 180f;

            if (_isShipLike)
            {
                FindMuzzle();

                if (_water == null)
                {
                    _water =
                        FindFirstObjectByType<WaterSurfaceController>();
                }
            }
            else if (entity.TerrainType == Terrain.Water &&
                     _water == null)
            {
                _water =
                    FindFirstObjectByType<WaterSurfaceController>();
            }

            EnsureHullGrounding(entity);

            if (_label != null)
            {
                _label.transform.localPosition =
                    new Vector3(0f, barY + 0.24f, 0f);

                _label.transform.localScale =
                    Vector3.one * 0.0045f;
            }

            // Preserve original troop materials.
            // Only change the health bar foreground color.
            if (_fg != null)
            {
                Renderer foregroundRenderer =
                    _fg.GetComponent<Renderer>();

                if (foregroundRenderer != null)
                {
                    Color barColor =
                        entity.Side == Side.Player
                            ? new Color(0.2f, 0.85f, 0.32f)
                            : new Color(0.95f, 0.35f, 0.3f);

                    MaterialPropertyBlock propertyBlock =
                        new MaterialPropertyBlock();

                    foregroundRenderer.GetPropertyBlock(
                        propertyBlock
                    );

                    propertyBlock.SetColor("_Color", barColor);
                    propertyBlock.SetColor("_BaseColor", barColor);

                    foregroundRenderer.SetPropertyBlock(
                        propertyBlock
                    );
                }
            }

            if (_label != null)
            {
                _labelPrefix =
                    definition != null
                        ? definition.ShortLabel
                        : isKing
                            ? "KING"
                            : entity.CardId == "sideboat"
                                ? "GUNBOAT"
                                : "SHIP";
                _lastHpShown = Mathf.CeilToInt(Mathf.Max(0f, entity.Hp));
                _label.text = _labelPrefix + " " + _lastHpShown;

                _label.gameObject.SetActive(true);
            }

            if (_barGroup != null)
                _barGroup.gameObject.SetActive(true);

            transform.rotation =
                Quaternion.Euler(0f, _defaultYaw, 0f);

            gameObject.SetActive(true);
        }

        // ----------------------------------------------------
        // SYNC
        // ----------------------------------------------------

        public void Sync(Entity entity, float waveTime, Camera cam)
        {
            // A dead ship must not return to normal movement,
            // floating, wake generation or health-bar updates.
            if (_isShipLike && entity.Hp <= 0f)
            {
                BeginSinking();
                UpdateSinking();
                return;
            }

            if (_isSinking)
            {
                UpdateSinking();
                return;
            }

            bool air =
                entity.TerrainType == Terrain.Air;

            float bob = air
                ? 0.52f + Mathf.Sin(
                    waveTime * 5f + entity.Id * 1.7f
                ) * 0.07f
                : Mathf.Sin(
                    waveTime * 3f + entity.Id
                ) * 0.02f;

            Vector3 position =
                ArenaView.ToUnity(entity.X, entity.Z);

            position.y =
                (entity.IsShip ? 0.05f : 0f) + bob;

            transform.position = position;

            // ------------------------------------------------
            // PLANAR VELOCITY (shared by wakes + buoyancy surf terms)
            // ------------------------------------------------

            float frameDt = Time.deltaTime;
            Vector3 planarDelta = _hasPrev ? position - _prevPos : Vector3.zero;
            planarDelta.y = 0f;

            if (_hasPrev && frameDt > 0.0001f)
            {
                Vector3 rawVel = planarDelta / frameDt;
                float blend = 1f - Mathf.Exp(-frameDt * 6f);
                _velSmooth = Vector3.Lerp(_velSmooth, rawVel, blend);
            }
            else
            {
                _velSmooth = Vector3.zero;
            }

            _plungeCooldown -= frameDt;

            // ------------------------------------------------
            // WAKES / SPLASHES for anything moving on the water
            // ------------------------------------------------

            if (_water != null &&
                !air &&
                (entity.TerrainType == Terrain.Water || _isShipLike))
            {
                Vector3 delta = planarDelta;
                float speed = _velSmooth.magnitude;
                bool moving = _hasPrev && speed > 0.12f;

                Vector3 fwd;

                if (delta.sqrMagnitude > 0.000001f)
                {
                    fwd = delta.normalized;
                }
                else if (_hasDesiredYaw)
                {
                    float rad =
                        _desiredYaw * Mathf.Deg2Rad;

                    fwd = new Vector3(
                        Mathf.Sin(rad),
                        0f,
                        Mathf.Cos(rad)
                    );
                }
                else
                {
                    fwd = transform.forward;
                }

                _wakeTimer -= Time.deltaTime;

                if (_wakeTimer <= 0f)
                {
                    float halfLen =
                        entity.Role == UnitRole.King ? 0.8f :
                        entity.IsShip ? 0.6f : 0.45f;

                    float sizeScale =
                        entity.Role == UnitRole.King ? 1.35f :
                        entity.IsShip ? 1.1f :
                        _isShipLike ? 0.9f : 0.55f;

                    // Shore/island lap line: pressed against the centre-island
                    // sand ellipse or the side shores, water laps the hull on
                    // the shore side even when stationary.
                    Vector3 shoreLap = Vector3.zero;
                    bool hasShoreLap = false;
                    {
                        float ex = position.x / 2.0f, ez = position.z / 1.05f;
                        float e = Mathf.Sqrt(ex * ex + ez * ez);
                        if (e > 0.9f && e < 1.45f)
                        {
                            Vector3 toCentre = new Vector3(-position.x, 0f, -position.z);
                            if (toCentre.sqrMagnitude > 0.0001f)
                            {
                                shoreLap = position + toCentre.normalized * halfLen * 0.8f;
                                hasShoreLap = true;
                            }
                        }
                        else if (Mathf.Abs(position.x) > 3.6f)
                        {
                            shoreLap = position + new Vector3(position.x > 0f ? 0.4f : -0.4f, 0f, 0f);
                            hasShoreLap = true;
                        }
                    }

                    if (moving)
                    {
                        _wakeSide = !_wakeSide;

                        Vector3 perp =
                            new Vector3(-fwd.z, 0f, fwd.x);

                        float speedK = Mathf.Clamp01(speed / 1.4f);
                        // Surfing down a face digs the stern in: stronger wake.
                        float surfBoost = 1f + Mathf.Max(0f, _floatBody.SurfFactor) * 0.8f;
                        float strength = (0.35f + 0.75f * speedK) * sizeScale * surfBoost;

                        Vector3 stern =
                            position - fwd * halfLen +
                            perp * (_wakeSide ? 0.13f : -0.13f) * sizeScale;

                        stern.y = 0f;
                        _water.EmitWake(stern, 0.42f * sizeScale, strength);

                        // Bow wave: hulls push a V of water aside at the bow;
                        // skiffs/sharks throw a small splash instead.
                        if (_isShipLike && speed > 0.45f)
                        {
                            _wakeSide = !_wakeSide;
                            Vector3 bow = position + fwd * halfLen * 0.9f +
                                          perp * (_wakeSide ? 0.28f : -0.28f) * sizeScale;
                            bow.y = 0f;
                            _water.EmitWake(bow, 0.3f * sizeScale,
                                strength * 0.55f * speedK);
                        }

                        // Plunging bow (dropping off a wave face / landing a
                        // surf): spray splash at the bow.
                        if (_floatBody.HeaveVel < -0.38f && _plungeCooldown <= 0f)
                        {
                            Vector3 bow = position + fwd * halfLen * 0.85f;
                            bow.y = 0f;
                            _water.EmitSplash(bow, 0.45f * sizeScale, 1.2f * sizeScale);
                            _plungeCooldown = 0.5f;
                        }

                        _wakeTimer = _isShipLike ? 0.1f : 0.16f;
                    }
                    else if (hasShoreLap)
                    {
                        shoreLap.y = 0f;
                        _water.EmitWake(shoreLap, 0.3f * sizeScale, 0.45f);
                        _wakeTimer = 0.4f;
                    }
                    else if (_isShipLike)
                    {
                        _lapBow = !_lapBow;

                        Vector3 lap =
                            position +
                            fwd * (_lapBow
                                ? halfLen * 0.85f
                                : -halfLen * 0.85f);

                        lap.y = 0f;

                        _water.EmitWake(lap, 0.3f, 0.3f);

                        _wakeTimer = 0.55f;
                    }
                    else
                    {
                        _wakeTimer = 0.3f;
                    }
                }
            }

            // ------------------------------------------------
            // UNIT ROTATION
            // ------------------------------------------------

            if (_isShipLike && _hasDesiredYaw)
            {
                float currentYaw =
                    transform.eulerAngles.y;

                float delta =
                    Mathf.DeltaAngle(
                        currentYaw,
                        _desiredYaw
                    );

                float step =
                    Mathf.Clamp01(Time.deltaTime * 7f);

                transform.rotation = Quaternion.Euler(
                    0f,
                    currentYaw + delta * step,
                    0f
                );
            }
            else if (_hasPrev)
            {
                Vector3 direction =
                    position - _prevPos;

                direction.y = 0f;

                if (direction.sqrMagnitude > 0.0000001f)
                {
                    float yaw =
                        Mathf.Atan2(
                            direction.x,
                            direction.z
                        ) * Mathf.Rad2Deg;

                    transform.rotation =
                        Quaternion.Euler(0f, yaw, 0f);
                }
            }
            else
            {
                transform.rotation =
                    Quaternion.Euler(0f, _defaultYaw, 0f);
            }

            // ------------------------------------------------
            // WATER FLOATING
            // ------------------------------------------------

            OnWaterNow = !air &&
                (entity.TerrainType == Terrain.Water || _isShipLike);

            if (!air &&
                _water != null &&
                (entity.TerrainType == Terrain.Water ||
                 _isShipLike))
            {
                if (!_floatParamsChosen)
                {
                    _floatParams = ShipFloatParams.ForClass(
                        _isShipLike ? ShipFloatClass.SmallShip : ShipFloatClass.Skiff);
                    _floatParamsChosen = true;
                }

                ShipFloatParams p = _floatParams;
                p.SurfStrength *= _water.SurfStrength;
                float respScale = _water.BuoyancyResponseScale;
                p.HeaveHz *= respScale;
                p.PitchHz *= respScale;
                p.RollHz *= respScale;

                float halfLen =
                    entity.Role == UnitRole.King ? 0.8f :
                    entity.IsShip ? 0.6f :
                    _isShipLike ? 0.45f : 0.3f;

                float halfW =
                    entity.Role == UnitRole.King ? 0.5f :
                    entity.IsShip ? 0.42f :
                    _isShipLike ? 0.35f : 0.22f;

                float yawDeg = transform.eulerAngles.y;
                float yawRad = yawDeg * Mathf.Deg2Rad;

                Vector3 fwd = new Vector3(
                    Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));

                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

                // Six hull sample points: bow, stern and both quarters. The
                // quarters couple pitch/roll the way a real hull does.
                _sampleAlong[0] = halfLen; _sampleAcross[0] = 0f;
                _sampleAlong[1] = -halfLen; _sampleAcross[1] = 0f;
                _sampleAlong[2] = halfLen * 0.6f; _sampleAcross[2] = -halfW;
                _sampleAlong[3] = halfLen * 0.6f; _sampleAcross[3] = halfW;
                _sampleAlong[4] = -halfLen * 0.6f; _sampleAcross[4] = -halfW;
                _sampleAlong[5] = -halfLen * 0.6f; _sampleAcross[5] = halfW;

                for (int i = 0; i < 6; i++)
                {
                    Vector3 wp = position +
                        fwd * _sampleAlong[i] +
                        right * _sampleAcross[i];
                    _sampleHeights[i] = _water.GetSurfaceHeight(wp);
                    _sampleVelY[i] = _water.GetSurfaceVelocityY(wp);
                }

                float slopeAlong = (_sampleHeights[0] - _sampleHeights[1]) /
                                   Mathf.Max(0.01f, halfLen * 2f);

                float speedAlong = Vector3.Dot(_velSmooth, fwd);
                if (frameDt > 0.0001f && _hasPrev)
                {
                    float rawAccel = (speedAlong - _prevSpeedAlong) / frameDt;
                    float ab = 1f - Mathf.Exp(-frameDt * 3f);
                    _fwdAccelSmooth = Mathf.Lerp(_fwdAccelSmooth,
                        Mathf.Clamp(rawAccel, -3f, 3f), ab);
                }
                _prevSpeedAlong = speedAlong;

                float yawRateRad = 0f;
                if (frameDt > 0.0001f && _hasPrev)
                {
                    yawRateRad = Mathf.DeltaAngle(_prevYawDeg, yawDeg) *
                                 Mathf.Deg2Rad / frameDt;
                    yawRateRad = Mathf.Clamp(yawRateRad, -3f, 3f);
                }
                _prevYawDeg = yawDeg;

                _floatBody.Step(
                    frameDt > 0f ? frameDt : 0.016f,
                    _sampleAlong, _sampleAcross,
                    _sampleHeights, _sampleVelY,
                    slopeAlong, speedAlong, _fwdAccelSmooth, yawRateRad, p);

                Vector3 tp = transform.position;
                tp.y = _floatBody.HeaveY;
                transform.position = tp;

                // Body pitch + = bow up  -> Unity Euler X is bow-down positive.
                // Body roll  + = starboard down -> Unity Euler Z lifts starboard.
                transform.rotation = Quaternion.Euler(
                    -_floatBody.PitchDeg,
                    yawDeg,
                    -_floatBody.RollDeg
                );
            }

            _prevPos = transform.position;
            _hasPrev = true;

            // ------------------------------------------------
            // HEALTH BAR POSITION AND HP
            // NO ROTATION OR BILLBOARDING
            // ------------------------------------------------

            if (_barGroup != null)
            {
                UpdateBarAnchor(cam);

                float percentage =
                    entity.MaxHp > 0f
                        ? Mathf.Clamp01(
                            entity.Hp / entity.MaxHp
                        )
                        : 0f;

                if (_fg != null)
                {
                    // Capsule axis is local Y (rotated to bar X): length is
                    // scale.y * 2. Anchor the left end, shrink from the right.
                    float len = _fgFullW * percentage;
                    Vector3 scale = _fg.localScale;
                    scale.y = Mathf.Max(0.02f, len * 0.5f);
                    _fg.localScale = scale;

                    Vector3 localPosition =
                        _fg.localPosition;

                    localPosition.x =
                        -(_fgFullW - len) * 0.5f;

                    _fg.localPosition = localPosition;
                }

                // Remaining HP numbers next to the short label (updated only
                // when the integer HP changes, no per-frame allocation).
                int hpShown = Mathf.CeilToInt(Mathf.Max(0f, entity.Hp));
                if (_label != null && hpShown != _lastHpShown)
                {
                    _lastHpShown = hpShown;
                    _label.text = _labelPrefix + " " + hpShown;
                }

                _barGroup.gameObject.SetActive(
                    entity.Hp > 0f
                );
            }

            // No label rotation.
            // No camera-facing behavior.
            // No LookAt().
            // No Quaternion.LookRotation().
        }
    }
}
