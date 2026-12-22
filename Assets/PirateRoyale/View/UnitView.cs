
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

        private float _fgFullW = 0.34f;
        private bool _barBuilt;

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

        private static GameObject BarBox(
            Transform parent,
            string objectName,
            Vector3 position,
            Vector3 scale,
            Material material)
        {
            GameObject go =
                GameObject.CreatePrimitive(PrimitiveType.Cube);

            go.name = objectName;

            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;

            Collider collider = go.GetComponent<Collider>();

            if (collider != null)
                Destroy(collider);

            Renderer renderer = go.GetComponent<Renderer>();

            if (renderer != null && material != null)
                renderer.sharedMaterial = material;

            return go;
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

            BarBox(
                _barGroup,
                "Bg",
                new Vector3(0f, 0f, 0.002f),
                new Vector3(barWidth, 0.1f, 0.045f),
                BarMat(
                    ref s_barBgMat,
                    new Color(0.55f, 0.57f, 0.6f)
                )
            );

            GameObject foreground = BarBox(
                _barGroup,
                "Fg",
                new Vector3(0f, 0f, 0.004f),
                new Vector3(barWidth - 0.055f, 0.068f, 0.05f),
                BarMat(ref s_barFgMat, Color.white)
            );

            _fg = foreground.transform;
            _fgFullW = barWidth - 0.055f;

            _barGroup.gameObject.SetActive(true);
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

        private void UpdateBarAnchor()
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

            _barGroup.position = anchor;

            if (_label != null)
            {
                _label.transform.position =
                    anchor + Vector3.up * 0.24f;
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
                    _fgFullW = Mathf.Abs(_fg.localScale.x);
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

            string[] priority =
            {
                "muzzle_blue",
                "muzzle_red"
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

            if (_muzzle != null)
                _muzzle.gameObject.SetActive(true);

            _isShipLike =
                entity.IsShip ||
                entity.Role == UnitRole.Ship;

            bool isKing =
                entity.Role == UnitRole.King;

            float barWidth =
                isKing ? 0.62f :
                entity.IsShip ? 0.52f :
                entity.Role == UnitRole.Ship ? 0.48f :
                entity.Role == UnitRole.Building ? 0.55f :
                entity.Role == UnitRole.Tank ? 0.5f : 0.42f;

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
                _label.text =
                    definition != null
                        ? definition.ShortLabel
                        : isKing
                            ? "KING"
                            : "SHIP";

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
            // SHIP WAKES
            // ------------------------------------------------

            if (_isShipLike &&
                _water != null &&
                entity.TerrainType != Terrain.Air)
            {
                Vector3 delta =
                    _hasPrev
                        ? position - _prevPos
                        : Vector3.zero;

                delta.y = 0f;

                float speed =
                    Time.deltaTime > 0f
                        ? delta.magnitude / Time.deltaTime
                        : 0f;

                bool moving =
                    _hasPrev && speed > 0.15f;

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

                    if (moving)
                    {
                        _wakeSide = !_wakeSide;

                        Vector3 perp =
                            new Vector3(-fwd.z, 0f, fwd.x);

                        Vector3 stern =
                            position - fwd * halfLen +
                            perp * (_wakeSide ? 0.13f : -0.13f);

                        stern.y = 0f;

                        float r =
                            entity.Role == UnitRole.King
                                ? 0.55f
                                : 0.4f;

                        _water.EmitWake(
                            stern,
                            r,
                            entity.Role == UnitRole.King ? 1f : 0.8f
                        );

                        _wakeTimer = 0.11f;
                    }
                    else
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

            if (!air &&
                _water != null &&
                (entity.TerrainType == Terrain.Water ||
                 _isShipLike))
            {
                if (_isShipLike)
                {
                    float halfLen =
                        entity.Role == UnitRole.King ? 0.8f :
                        entity.IsShip ? 0.6f : 0.45f;

                    float halfW =
                        entity.Role == UnitRole.King ? 0.5f :
                        entity.IsShip ? 0.42f : 0.35f;

                    float yawRad =
                        transform.eulerAngles.y * Mathf.Deg2Rad;

                    Vector3 fwd = new Vector3(
                        Mathf.Sin(yawRad),
                        0f,
                        Mathf.Cos(yawRad)
                    );

                    Vector3 right = new Vector3(
                        fwd.z,
                        0f,
                        -fwd.x
                    );

                    float hBow =
                        _water.GetSurfaceHeight(
                            position + fwd * halfLen
                        );

                    float hStern =
                        _water.GetSurfaceHeight(
                            position - fwd * halfLen
                        );

                    float hStar =
                        _water.GetSurfaceHeight(
                            position + right * halfW
                        );

                    float hPort =
                        _water.GetSurfaceHeight(
                            position - right * halfW
                        );

                    float avgH =
                        (hBow + hStern + hStar + hPort) * 0.25f;

                    float blend =
                        Mathf.Clamp01(Time.deltaTime * 7f);

                    Vector3 tp = transform.position;

                    tp.y = Mathf.Lerp(
                        tp.y,
                        avgH + 0.05f,
                        blend
                    );

                    transform.position = tp;

                    float pitch =
                        -Mathf.Atan2(
                            hBow - hStern,
                            halfLen * 2f
                        ) * Mathf.Rad2Deg;

                    float roll =
                        Mathf.Atan2(
                            hStar - hPort,
                            halfW * 2f
                        ) * Mathf.Rad2Deg;

                    transform.rotation = Quaternion.Euler(
                        Mathf.Clamp(pitch * 0.65f, -6f, 6f),
                        transform.eulerAngles.y,
                        Mathf.Clamp(roll * 0.65f, -6f, 6f)
                    );
                }
                else
                {
                    float h =
                        _water.GetSurfaceHeight(position);

                    float blend =
                        Mathf.Clamp01(Time.deltaTime * 7f);

                    Vector3 tp = transform.position;

                    tp.y = Mathf.Lerp(
                        tp.y,
                        h + 0.02f,
                        blend
                    );

                    transform.position = tp;
                }
            }

            _prevPos = transform.position;
            _hasPrev = true;

            // ------------------------------------------------
            // HEALTH BAR POSITION AND HP
            // NO ROTATION OR BILLBOARDING
            // ------------------------------------------------

            if (_barGroup != null)
            {
                UpdateBarAnchor();

                float percentage =
                    entity.MaxHp > 0f
                        ? Mathf.Clamp01(
                            entity.Hp / entity.MaxHp
                        )
                        : 0f;

                if (_fg != null)
                {
                    Vector3 scale = _fg.localScale;

                    scale.x = Mathf.Max(
                        0.001f,
                        _fgFullW * percentage
                    );

                    _fg.localScale = scale;

                    Vector3 localPosition =
                        _fg.localPosition;

                    localPosition.x =
                        -(_fgFullW - scale.x) * 0.5f;

                    _fg.localPosition = localPosition;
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
