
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

        /// <summary>HP number drawn on the health bar (child of the bar
        /// group, so it inherits the camera-facing billboard rotation):
        /// black fill, white outline, glyph height = bar height.</summary>
        private TextMeshPro _hpText;
        private string _hpShown = "";
        private bool _hpStyled;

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

        /// <summary>Extra visual scale applied to every ship hull (king,
        /// flank/sideboats and deployed ship cards) so ships read a bit
        /// larger; troops/buildings are unchanged.</summary>
        public const float ShipVisualScale = 1.12f;

        /// <summary>Ship factor included in the currently captured
        /// <see cref="_baseScale"/> (1 for non-ships). Divided back out on
        /// pooled reuse so re-binding never compounds the factor.</summary>
        private float _appliedShipScale = 1f;

        /// <summary>Root scale captured in Bind (prefab/template scale, incl.
        /// sideboat auto-fit and <see cref="ShipVisualScale"/> for ships),
        /// before any depth compensation is applied.</summary>
        private Vector3 _baseScale = Vector3.one;
        private bool _baseScaleCaptured;

        /// <summary>Un-compensated root scale captured by the last Bind.</summary>
        public Vector3 BaseScale => _baseScale;

        /// <summary>Depth-compensation multiplier currently applied on top of
        /// <see cref="_baseScale"/>. Divides back out in Bind so pooled views
        /// don't accumulate scale drift across reuses.</summary>
        private float _depthComp = 1f;

        private static Material s_barBgMat;
        private static Material s_barFgMat;

        private Transform _muzzle;
        private Transform _headBone;
        private bool _duckMuzzlePending;
        private int _duckSyncFrames;
        // Skeletal-model units (e.g. Bomber Parrots FBX): Fly loops while
        // moving; an "Attack" state is played whenever the sim fires (Cd reset).
        private Animator _animator;
        private float _prevCd;
        private bool _hasPrevCd;
        private static readonly int AttackStateHash = Animator.StringToHash("Attack");
        private static readonly int FlyStateHash = Animator.StringToHash("Fly");
        // Water skeletal units (Shark Dragon): the locomotion loop is named
        // "Swim" instead of "Fly"; Bind prefers it when the controller has it.
        private static readonly int SwimStateHash = Animator.StringToHash("Swim");
        // Humanoid skeletal units (Pirate Archer): locomotion switches between
        // "Idle" and "Run" via a Bool "Moving" parameter fed from planar speed.
        private static readonly int IdleStateHash = Animator.StringToHash("Idle");
        private static readonly int MovingParamHash = Animator.StringToHash("Moving");
        private bool _hasMovingParam;

        private bool _isShipLike;
        private bool _snapAttackYaw;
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
        private float _tailSplashCooldown;
        private bool _wasJumping;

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
        // Cached island surface height sample (island troops only): the
        // island mesh rises ~0.6 m, so standing at y=0 buries them in it.
        private float _islandY;
        private float _islandSampleX = float.NaN, _islandSampleZ = float.NaN;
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

            // Reuse a prefab-baked BarGroup when present: Collect (called
            // after EnsureBar in Bind) finds the FIRST BarGroup child, so
            // creating a second one would orphan the rebuilt bar (and the
            // HP text) in a group Sync never rotates/scales.
            if (_barGroup == null)
                _barGroup = transform.Find("BarGroup");

            if (_barGroup == null)
            {
                GameObject go = new GameObject("BarGroup");
                go.transform.SetParent(transform, false);
                _barGroup = go.transform;
            }

            // DestroyImmediate (not deferred Destroy): Collect runs right after
            // in Bind and Find("Fg") would otherwise return the OLD dying Fg —
            // the colour block then lands on a destroyed object (visible bar
            // stays white) and _fg goes fake-null so Sync never resets the fill.
            for (int i = _barGroup.childCount - 1; i >= 0; i--)
                DestroyImmediate(_barGroup.GetChild(i).gameObject);

            _barGroup.localPosition =
                new Vector3(0f, barY, 0f);

            // Rectangular bar like the troop prefab bars (grey track + fill),
            // original proportions: Bg height 0.10, Fg height 0.068 at king width.
            BarBox(
                _barGroup,
                "Bg",
                new Vector3(0f, 0f, 0.002f),
                new Vector3(_barWorldWidth, _barWorldWidth * 0.16f, 0.045f),
                BarMat(
                    ref s_barBgMat,
                    new Color(0.55f, 0.57f, 0.6f)
                )
            );

            GameObject foreground = BarBox(
                _barGroup,
                "Fg",
                new Vector3(0f, 0f, 0.004f),
                new Vector3(_barWorldWidth - 0.055f, _barWorldWidth * 0.11f, 0.05f),
                BarMat(ref s_barFgMat, Color.white)
            );

            _fg = foreground.transform;
            _fgFullW = _barWorldWidth - 0.055f;

            // HP number centred on the bar, on the camera side of the fill.
            // The bar group is billboarded with the camera's rotation, whose
            // local +Z points AWAY from the viewer (into the scene), so the
            // camera-facing side of the boxes is local -Z: Fg's front face
            // towards the viewer is at z = 0.004 - 0.05/2 = -0.021, hence
            // the text plane at z = -0.035.
            // Sizing is deterministic (no auto-sizing): measured TMP glyph
            // (digit) height = fontSize * 0.0737 local units, so with the
            // text at scale 1 inside the bar group (bar-geometry units),
            // fontSize = barHeight / 0.0737 makes glyphs exactly bar-height.
            // (Auto-sizing against a rect proved unusable here: it maxed at
            // fontSizeMax and rendered glyphs at ~7% of the bar height.)
            float barHeight = _barWorldWidth * 0.16f;
            var hpGo = new GameObject("HpText");
            hpGo.transform.SetParent(_barGroup, false);
            hpGo.transform.localPosition = new Vector3(0f, 0f, -0.035f);
            _hpText = hpGo.AddComponent<TextMeshPro>();
            _hpText.rectTransform.sizeDelta = new Vector2(_barWorldWidth * 1.2f, barHeight * 1.2f);
            _hpText.alignment = TextAlignmentOptions.Center;
            _hpText.verticalAlignment = VerticalAlignmentOptions.Middle;
            _hpText.enableWordWrapping = false;
            _hpText.overflowMode = TextOverflowModes.Overflow;
            _hpText.enableAutoSizing = false;
            _hpText.fontSize = barHeight / 0.0737f;
            // Font/colour/outline are applied lazily in Sync (StyleHpText):
            // battle instances are cloned from inactive templates, so at
            // Bind time this TMP hasn't Awake-n yet and has no font
            // material — setting outlineWidth here throws.
            _hpStyled = false;
            _hpShown = "";

            _barGroup.gameObject.SetActive(true);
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

        /// <summary>Applies font + black fill + white outline to the HP text
        /// exactly once, on first Sync — by then the view is active and the
        /// TMP component has Awake-n (font material exists). Prefers the
        /// prefab label's font asset when the unit has one.</summary>
        private void StyleHpText()
        {
            _hpStyled = true;
            if (_hpText == null)
                return;

            if (_label != null && _label.font != null)
                _hpText.font = _label.font;
            else if (_hpText.font == null)
                _hpText.font = TMP_Settings.defaultFontAsset;

            _hpText.color = Color.black;
            _hpText.outlineWidth = 0.3f;
            _hpText.outlineColor = Color.white;
            // Bold via the SDF shader's faux-bold weight (no separate bold
            // font face needed for this font asset).
            _hpText.fontStyle = FontStyles.Bold;
        }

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

            // Constant world size for bar + label whatever the unit root scale
            // is (gunboat auto-fit, prefab visual scale): counter-scale by the
            // root's lossy scale so every bar keeps its class world length.
            // The depth compensation (and ship visual scale) are NOT divided
            // out: the bar should grow with the compensated hull so it keeps
            // the same on-screen proportion (and apparent size) everywhere.
            Vector3 rootScale = transform.lossyScale;
            float avg = (Mathf.Abs(rootScale.x) + Mathf.Abs(rootScale.y) + Mathf.Abs(rootScale.z)) / 3f;
            float inv = avg > 0.0001f ? _depthComp * _appliedShipScale / avg : 1f;
            _barGroup.localScale = Vector3.one * inv;

            _barGroup.position = anchor;
            // Face the camera so the rectangle reads at full height in both
            // the tilted 2.5D view and the top-down view (a world-level bar
            // collapses to a thin blade from above). Rectangular bar, unlike
            // the removed grey capsule tube.
            _barGroup.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;

            // No per-text rotation needed: TMP glyphs face local -Z, which
            // under the group's camera rotation points back at the viewer
            // (and local +X stays screen-right), so the HP text inherits a
            // correct billboard from the bar group.
        }

        // ----------------------------------------------------
        // RENDERER COLLECTION
        // ----------------------------------------------------

        private void Collect()
        {
            // Prefer the BarGroup that contains our HP text (in case a
            // prefab/template carries a second baked BarGroup); Sync drives
            // bar position/rotation/fill through this reference.
            _barGroup = null;
            Transform firstBarGroup = null;
            for (int i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (child.name != "BarGroup")
                    continue;
                if (firstBarGroup == null)
                    firstBarGroup = child;
                if (child.Find("HpText") != null)
                {
                    _barGroup = child;
                    break;
                }
            }
            if (_barGroup == null)
                _barGroup = firstBarGroup;

            if (_barGroup != null)
            {
                var foundFg = _barGroup.Find("Fg");
                if (foundFg != null)
                    _fg = foundFg;

                if (_fg != null)
                {
                    // NEVER recapture the nominal fill width from Fg's current
                    // scale: Sync shrinks Fg with HP, so on pooled redeploy the
                    // captured "full" width would be the previous life's
                    // depleted fraction and the bar would never reset to full.
                    // The Bg track width is constant — derive nominal from it.
                    var bg = _barGroup.Find("Bg");
                    if (bg != null)
                        _fgFullW = Mathf.Abs(bg.localScale.x) - 0.055f;
                    else if (_fgFullW <= 0f)
                        _fgFullW = Mathf.Abs(_fg.localScale.x);
                }
            }

            // The HP text lives under the bar group; the (hidden, unused)
            // prefab label is any other TMP in the hierarchy. Keep them
            // distinct so Bind's label-hiding never hides the HP number.
            _label = null;
            _hpText = null;
            foreach (var t in GetComponentsInChildren<TextMeshPro>(true))
            {
                if (t.gameObject.name == "HpText")
                    _hpText = t;
                else if (_label == null)
                    _label = t;
            }
            // Font is applied in StyleHpText (first Sync, once this view is
            // active); _label's font is preferred there when available.

            _animator = GetComponentInChildren<Animator>(true);
            _hasMovingParam = false;
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                foreach (var p in _animator.parameters)
                    if (p.nameHash == MovingParamHash &&
                        p.type == AnimatorControllerParameterType.Bool)
                        _hasMovingParam = true;
            }

            // No team ring disc under troops (ship rings are kept).
            if (!_isShipLike)
            {
                var ring = transform.Find("Ring");
                if (ring != null)
                    ring.gameObject.SetActive(false);
            }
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
            // Melee strikers (dolphin rider, megalodon) attack head-on. Snap
            // to the Shot target so the attack animation cannot visibly land
            // with their rear fins.
            if (_snapAttackYaw)
                transform.rotation = Quaternion.Euler(0f, _desiredYaw, 0f);
        }

        /// <summary>Set an explicit desired hull yaw (e.g. broadside-on:
        /// side cannons bearing on the target instead of the bow).</summary>
        public void FaceTowardYaw(float yawDeg)
        {
            if (_isSinking) return;
            _desiredYaw = yawDeg;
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

        /// <summary>Returns the live animated mouth world position and
        /// facing direction (synchronized with the head bone & root yaw).</summary>
        public bool TryGetMouthWorld(out Vector3 position, out Vector3 forward)
        {
            if (_isSinking)
            {
                position = transform.position;
                forward = transform.forward;
                return false;
            }
            if (_muzzle != null)
            {
                position = _muzzle.position;
                if (_headBone != null)
                {
                    Vector3 d = _muzzle.position - _headBone.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.0001f)
                    {
                        forward = d.normalized;
                        return true;
                    }
                }
                forward = transform.forward;
                return true;
            }
            position = transform.position + transform.forward * 0.85f + Vector3.up * 0.42f;
            forward = transform.forward;
            return false;
        }

        private void FindMuzzle()
        {
            if (_muzzle != null)
                return;

            // King FBX nodes are muzzle_blue/muzzle_red; gunboat nodes are
            // blue_muzzle/red_muzzle — match both orders, then any "muzzle".
            // Duck Musketeer carries a live MuzzleTip under Chest; fall back to
            // ResolveDuckMuzzle only if a legacy prefab lacks MuzzleTip.
            string[] priority =
            {
                "MouthTip",
                "MuzzleTip",
                "muzzle_blue",
                "muzzle_red",
                "blue_muzzle",
                "red_muzzle",
                "muzzle"
            };

            Transform[] all =
                GetComponentsInChildren<Transform>(true);

            foreach (Transform child in all)
            {
                if (child.name == "Bone02") { _headBone = child; break; }
            }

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
            {
                foreach (var child in all)
                {
                    if (child.name == "Musket")
                    {
                        _duckMuzzlePending = true;
                        _duckSyncFrames = 0;
                        return;
                    }
                }
                return;
            }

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
                // Compute the tip in ROOT-LOCAL space: pooled views can be
                // bound at any yaw, and a world-space tip computed then
                // leaves the marker pointing sideways/backwards from the
                // real barrel for the view's whole life (duck muzzle puff
                // and gun-direction sync were ~66 degrees off this way).
                Vector3 localCentre =
                    transform.InverseTransformPoint(bounds.center);

                Vector3 localDir = localCentre;
                localDir.y = 0f;

                if (localDir.sqrMagnitude < 0.0001f)
                {
                    localDir =
                        transform.InverseTransformDirection(gun.forward);
                    localDir.y = 0f;
                }

                localDir.Normalize();

                float extent = 0f;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        bounds.center.y,
                        (i & 2) == 0 ? bounds.min.z : bounds.max.z);
                    float along = Vector3.Dot(
                        transform.InverseTransformPoint(corner) - localCentre,
                        localDir);
                    if (along > extent) extent = along;
                }

                Vector3 tipLocal = localCentre + localDir * extent;
                tipLocal.y = localCentre.y;

                marker.transform.position =
                    transform.TransformPoint(tipLocal);
            }

            _muzzle = marker.transform;
        }

        /// <summary>Duck Musketeer only: locate the real barrel tip by
        /// baking the skinned musket mesh at bind pose and taking its
        /// foremost vertex (root-local +Z). The marker is parented to the
        /// Chest bone so muzzle FX spawn exactly at the gun mouth through
        /// aim/recoil. Retries each Sync frame until the bake is sane.</summary>
        private bool ResolveDuckMuzzle()
        {
            Transform musketNode = null;
            Transform chestBone = null;
            foreach (var child in GetComponentsInChildren<Transform>(true))
            {
                if (musketNode == null && child.name == "Musket")
                    musketNode = child;
                if (chestBone == null && child.name == "Chest")
                    chestBone = child;
            }
            if (musketNode == null)
                return false;

            var smr = musketNode.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr == null)
                return false;

            // Bind-pose vertices from the shared mesh, transformed by the
            // renderer's local-to-world matrix: exact at rest pose and
            // immune to the bone-matrix blow-ups BakeMesh hits on this
            // prefab. (Resolved a few Sync frames in, when matrices are
            // valid; sanity-checked, retried until plausible.)
            var verts = smr.sharedMesh.vertices;
            if (verts.Length == 0)
                return false;
            var l2w = smr.transform.localToWorldMatrix;
            var world = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
                world[i] = l2w.MultiplyPoint(verts[i]);
            verts = world;

            // Barrel tip = foremost vertex in root-local space (+Z is the
            // unit forward; resolved during Sync when the root matrix is
            // valid). Lateral penalty keeps centred barrel-tip verts ahead
            // of off-axis stock/sight extremes.
            Vector3 bestTip = default;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 w = verts[i];
                float dist = Vector3.Distance(w, transform.position);
                if (dist < 0.15f || dist > 0.9f) continue;
                Vector3 local = transform.InverseTransformPoint(w);
                float score = local.z - Mathf.Abs(local.x) * 0.5f;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestTip = w;
                }
            }
            if (bestScore == float.NegativeInfinity)
                return false; // no plausible tip yet - retry next frame

            // Parent to the root (not the bone chain): the baked tip world
            // position at bind converts to a correct root-local offset, and
            // the marker then rigidly follows the unit. Chest-bone parenting
            // corrupted the offset through the armature/fit transform chain.
            var marker = new GameObject("FrontCannonMuzzle");
            marker.transform.SetParent(transform, false);
            marker.transform.position = bestTip;
            _muzzle = marker.transform;
            return true;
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

            // Recover the raw prefab/template scale: a pooled view still
            // carries the last unit's depth compensation and ship factor,
            // so divide both back out before capturing this bind's base
            // scale. Fresh instances (comp == 1, ship factor == 1, not yet
            // captured) capture their scale as-is (sideboat auto-fit is
            // applied before Bind). Ships then get ShipVisualScale folded
            // into the base scale; depth compensation multiplies on top.
            if (_baseScaleCaptured)
            {
                float undo = _depthComp * _appliedShipScale;
                if (undo > 0.0001f)
                    transform.localScale /= undo;
            }
            _appliedShipScale =
                entity.IsShip || entity.Role == UnitRole.Ship ? ShipVisualScale : 1f;
            _baseScale = transform.localScale * _appliedShipScale;
            transform.localScale = _baseScale;
            _baseScaleCaptured = true;
            _depthComp = 1f;

            _wakeTimer = 0f;
            _hasPrevCd = false;
            _prevCd = 0f;
            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                if (_animator.HasState(0, SwimStateHash))
                    _animator.Play(SwimStateHash, 0, 0f);
                else if (_animator.HasState(0, IdleStateHash))
                    _animator.Play(IdleStateHash, 0, 0f);
                else if (_animator.HasState(0, FlyStateHash))
                    _animator.Play(FlyStateHash, 0, 0f);
            }
            _hasPrev = false;
            _islandY = 0f;
            _islandSampleX = float.NaN;
            _islandSampleZ = float.NaN;
            _duckMuzzlePending = false;
            _duckSyncFrames = 0;
            _hasDesiredYaw = false;
            // Megalodon is NOT in the snap list: it turns smoothly toward its
            // target through the rate-limited desired-yaw branch in Sync,
            // like every other troop, instead of teleporting its heading
            // the instant a Shot fires.
            _snapAttackYaw = entity.CardId == "dolphin_rider" || entity.CardId == "dragon_turtle" || entity.CardId == "duck_musketeer";
            _floatBody.Reset();
            OnWaterNow = false;
            _velSmooth = Vector3.zero;
            _fwdAccelSmooth = 0f;
            _prevSpeedAlong = 0f;
            _prevYawDeg = entity.Side == Side.Player ? 0f : 180f;
            _plungeCooldown = 0f;
            _tailSplashCooldown = 0f;
            _wasJumping = false;
            _floatParams = ShipFloatParams.ForClass(
                entity.Role == UnitRole.King ? ShipFloatClass.King :
                entity.CardId == "sideboat" ? ShipFloatClass.Skiff :
                entity.IsShip ? ShipFloatClass.Ship :
                entity.Role == UnitRole.Ship || entity.CardId == "dragon_turtle" || entity.CardId == "giant_turtle" ? ShipFloatClass.SmallShip :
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
            // the troop bars: king widest, gunboat smaller, flank ships and
            // deployed ships in between, troops per class as before.
            float barWidth =
                isKing ? 1.0f :
                entity.CardId == "sideboat" ? 0.72f :
                entity.IsShip ? 0.85f :
                entity.Role == UnitRole.Ship ? 0.8f :
                entity.Role == UnitRole.Building ? 0.7f :
                entity.Role == UnitRole.Tank ? 0.65f : 0.55f;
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
            else if (entity.CardId == "pirate_archer" || entity.CardId == "duck_musketeer" || entity.CardId == "dragon_turtle")
            {
                // Shots spawn at the weapon/mouth muzzle node (FX there too).
                FindMuzzle();
                if (entity.CardId == "dragon_turtle" && entity.TerrainType == Terrain.Water && _water == null)
                    _water = FindFirstObjectByType<WaterSurfaceController>();
            }
            else if (entity.TerrainType == Terrain.Water &&
                     _water == null)
            {
                _water =
                    FindFirstObjectByType<WaterSurfaceController>();
            }

            EnsureHullGrounding(entity);

            // No text label / HP numbers for now: hide any prefab Label.
            if (_label != null)
                _label.gameObject.SetActive(false);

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

                // Reset the fill to full on every Bind (pooled redeploy/new
                // match): Sync would fix it next frame, but reset here too so
                // no stale depleted fraction can ever show.
                if (_fgFullW > 0f)
                {
                    var fs = _fg.localScale;
                    fs.x = _fgFullW;
                    _fg.localScale = fs;
                    var fp = _fg.localPosition;
                    fp.x = 0f;
                    _fg.localPosition = fp;
                }
            }

            if (_label != null)
                _label.gameObject.SetActive(false);

            if (_barGroup != null)
                _barGroup.gameObject.SetActive(true);

            transform.rotation =
                Quaternion.Euler(0f, _defaultYaw, 0f);

            gameObject.SetActive(true);
        }

        // ----------------------------------------------------
        // DEPTH SIZE COMPENSATION (2.5D readability)
        // ----------------------------------------------------

        /// <summary>Scale multiplier that makes a unit at
        /// <paramref name="groundPos"/> appear the same size on screen as
        /// the same unit at the arena centre: apparent size is
        /// scale/distance, so scaling by distance-to-camera relative to the
        /// centre distance cancels perspective foreshortening. In the tilt
        /// camera the far (enemy) side is scaled up and the near (player)
        /// side down by matching amounts; in the near-top-down camera the
        /// distances barely differ, so the factor stays ~1. Clamped so
        /// extreme positions/camera moves can't blow units up or vanish them.</summary>
        public static float DepthCompensation(Vector3 camPos, Vector3 groundPos)
        {
            float refDist = camPos.magnitude; // arena centre ground point = origin
            if (refDist < 0.001f)
                return 1f;

            groundPos.y = 0f;
            float dist = Vector3.Distance(camPos, groundPos);
            return Mathf.Clamp(dist / refDist, 0.7f, 1.5f);
        }

        private void ApplyDepthCompensation(Vector3 position, Camera cam)
        {
            if (!_baseScaleCaptured)
                return;

            float target = cam != null
                ? DepthCompensation(cam.transform.position, position)
                : 1f;

            // Smooth toward the target so crossing the arena (and camera
            // toggle/shake jitter) scales gradually instead of popping.
            float dt = Time.deltaTime;
            float blend = dt > 0.0001f ? 1f - Mathf.Exp(-dt * 8f) : 1f;
            _depthComp = Mathf.Lerp(_depthComp, target, blend);

            transform.localScale = _baseScale * _depthComp;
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

            // Skeletal attack hook (Bomber Parrots): the sim resets Cd to
            // AtkCd when the unit fires — play the Attack state on that edge.
            if (_animator != null)
            {
                if (_hasPrevCd && entity.Cd > _prevCd + 0.001f && entity.Cd > 0f &&
                    _animator.HasState(0, AttackStateHash))
                    _animator.Play(AttackStateHash, 0, 0f);
                _prevCd = entity.Cd;
                _hasPrevCd = true;
            }

            bool air =
                entity.TerrainType == Terrain.Air;

            // Air units ride the air bob; water units are owned by the
            // ShipFloatBody below (surface-sampled heave), island units stand
            // still — no naive sine bob fighting the physics.
            // Animated air units (Bomber Parrots) carry their flap-synced body
            // bob in the clip itself — adding this sine bob on top fights it.
            float bob = air
                ? (_animator != null
                    ? 0.52f
                    : 0.52f + Mathf.Sin(
                        waveTime * 5f + entity.Id * 1.7f
                    ) * 0.07f)
                : 0f;

            Vector3 position =
                ArenaView.ToUnity(entity.X, entity.Z);

            position.y =
                (entity.IsShip ? 0.05f : 0f) + bob;

            // Island troops stand ON the island mesh surface (raycast
            // against the IslandGroup colliders, re-sampled only when the
            // unit moved >5 cm) instead of being covered by the mesh.
            if (!entity.IsShip && entity.TerrainType == Terrain.Island)
            {
                // _arena is resolved in Bind; no per-frame scene search here.
                if (_arena != null &&
                    (float.IsNaN(_islandSampleX) ||
                     Mathf.Abs(position.x - _islandSampleX) > 0.05f ||
                     Mathf.Abs(position.z - _islandSampleZ) > 0.05f))
                {
                    _islandSampleX = position.x;
                    _islandSampleZ = position.z;
                    _islandY = _arena.TryGetIslandHeight(position.x, position.z, out var h) ? h : 0f;
                }
                position.y = _islandY;
            }

            transform.position = position;

            // Dolphin Rider takeoff spray is view-only; the sim owns the
            // airborne clearance window and X/Z movement below.
            if (entity.CardId == "dolphin_rider" && entity.IsJumping && !_wasJumping &&
                _water != null)
            {
                Vector3 splashPos = position;
                splashPos.y = 0f;
                _water.EmitSplash(splashPos, 0.48f, 1.25f);
                _arena?.SpawnCombatSplash(splashPos, 0.52f);
            }

            // Equalise on-screen size across the arena in the perspective
            // tilt camera (far/enemy units would otherwise read ~1.4x smaller
            // than near/player ones). Hull shadows are children and follow;
            // the health bar divides the compensation back out below.
            ApplyDepthCompensation(position, cam);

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

            // Humanoid locomotion (Pirate Archer): Run while actually moving,
            // Idle when stationary/attacking. Units without the Bool parameter
            // (Bomber Parrots, Shark Dragon) are unaffected.
            if (_animator != null && _hasMovingParam)
                _animator.SetBool(MovingParamHash, _velSmooth.magnitude > 0.15f);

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
                _tailSplashCooldown -= Time.deltaTime;

                if (_wakeTimer <= 0f)
                {
                    float halfLen =
                        entity.Role == UnitRole.King ? 0.8f :
                        entity.IsShip ? 0.6f :
                        entity.CardId == "dragon_turtle" ? 0.48f : 0.45f;

                    float sizeScale =
                        entity.Role == UnitRole.King ? 1.35f :
                        entity.IsShip ? 1.1f :
                        _isShipLike ? 0.9f :
                        entity.CardId == "dragon_turtle" ? 0.85f : 0.55f;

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

                        // Dolphin Rider, Shark Dragon and Megalodon propel
                        // themselves with a visible tail rather than a boat
                        // stern. Give that tail its own wake and a small
                        // ballistic spray so it visibly pushes the surface.
                        if (entity.CardId == "dolphin_rider" ||
                            entity.CardId == "shark_dragon" ||
                            entity.CardId == "megalodon")
                        {
                            float tailReach = entity.CardId == "megalodon" ? 0.78f :
                                entity.CardId == "shark_dragon" ? 0.62f : 0.54f;
                            Vector3 tail = position - fwd * tailReach;
                            tail.y = 0f;
                            _water.EmitWake(tail, 0.28f * sizeScale,
                                strength * 1.35f);
                            if (_tailSplashCooldown <= 0f && _arena != null)
                            {
                                _water.EmitSplash(tail, 0.24f * sizeScale,
                                    0.75f + speedK * 0.8f);
                                _arena.SpawnCombatSplash(tail,
                                    0.30f + speedK * 0.24f);
                                _tailSplashCooldown = 0.22f;
                            }
                        }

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

            if (_hasDesiredYaw &&
                (_isShipLike ||
                 (entity.CardId == "pirate_archer" && _velSmooth.magnitude < 0.08f) ||
                 (entity.CardId == "duck_musketeer" && (_velSmooth.magnitude < 0.35f || entity.Cd > 0f)) ||
                 (entity.CardId == "shark_dragon" && _velSmooth.magnitude < 0.35f) ||
                 (entity.CardId == "dragon_turtle" && (_velSmooth.magnitude < 0.35f || entity.Cd > 0f)) ||
                 // Separation can move large melee water units backward from the
                 // target immediately after an attack. Keep their attack heading
                 // during the cooldown instead of treating that correction as a
                 // 180-degree travel turn.
                 ((entity.CardId == "dolphin_rider" || entity.CardId == "megalodon") &&
                  (_velSmooth.magnitude < 0.35f || entity.Cd > 0f))))
            {
                // Ships always track their aim; the raft archer and the Shark
                // Dragon turn to face their target whenever they are
                // (near-)stationary (e.g. biting/jelly-ing a midway enemy
                // they stopped to clear), and follow travel direction while
                // swimming/gliding between engagements. Without this the
                // dragon kept its last travel heading while attacking.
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

                    if (!air && entity.TerrainType == Terrain.Water)
                    {
                        // Water units turn like vessels: rate-limited smooth
                        // yaw toward the travel heading instead of snapping
                        // to it every frame. Near the island boundary the
                        // per-frame delta direction swings hard (steering
                        // blend + push-out + separation), and the old snap
                        // made hulls visibly jerk/glitch there.
                        float cur = transform.eulerAngles.y;
                        float d = Mathf.DeltaAngle(cur, yaw);
                        float step = Mathf.Clamp01(Time.deltaTime * 7f);
                        transform.rotation =
                            Quaternion.Euler(0f, cur + d * step, 0f);
                    }
                    else
                    {
                        transform.rotation =
                            Quaternion.Euler(0f, yaw, 0f);
                    }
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

            // Duck muzzle tip: resolve once posed (see FindMuzzle).
            if (_duckMuzzlePending)
            {
                _duckSyncFrames++;
                if (_duckSyncFrames > 2 && ResolveDuckMuzzle())
                    _duckMuzzlePending = false;
            }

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
                        _isShipLike || entity.CardId == "dragon_turtle" ? ShipFloatClass.SmallShip : ShipFloatClass.Skiff);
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
                    _isShipLike ? 0.45f :
                    entity.CardId == "dragon_turtle" ? 0.48f : 0.3f;

                float halfW =
                    entity.Role == UnitRole.King ? 0.5f :
                    entity.IsShip ? 0.42f :
                    _isShipLike ? 0.35f :
                    entity.CardId == "dragon_turtle" ? 0.36f : 0.22f;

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
                float jumpOffset = 0f;
                float jumpPitch = 0f;
                if (entity.CardId == "dolphin_rider" && entity.IsJumping &&
                    entity.JumpDuration > 0.01f)
                {
                    float progress = Mathf.Clamp01(1f - entity.JumpT / entity.JumpDuration);
                    float arc = Mathf.Sin(progress * Mathf.PI);
                    jumpOffset = arc * 0.62f;
                    jumpPitch = Mathf.Sin(progress * Mathf.PI * 2f) * 18f;
                }
                tp.y = _floatBody.HeaveY + jumpOffset;
                transform.position = tp;

                // Body pitch + = bow up  -> Unity Euler X is bow-down positive.
                // Body roll  + = starboard down -> Unity Euler Z lifts starboard.
                transform.rotation = Quaternion.Euler(
                    -_floatBody.PitchDeg + jumpPitch,
                    yawDeg,
                    -_floatBody.RollDeg
                );
            }

            _wasJumping = entity.IsJumping;

            _prevPos = transform.position;
            _hasPrev = true;

            // ------------------------------------------------
            // HEALTH BAR POSITION AND HP
            // NO ROTATION OR BILLBOARDING
            // ------------------------------------------------

            if (_barGroup != null)
            {
                UpdateBarAnchor(cam);

                if (_hpText != null)
                {
                    if (!_hpStyled)
                        StyleHpText();

                    string hp = Mathf.CeilToInt(entity.Hp).ToString();
                    if (hp != _hpShown)
                    {
                        _hpShown = hp;
                        _hpText.text = hp;
                    }
                }

                float percentage =
                    entity.MaxHp > 0f
                        ? Mathf.Clamp01(
                            entity.Hp / entity.MaxHp
                        )
                        : 0f;

                if (_fg != null)
                {
                    // Rectangular fill: anchor the left end, shrink from right.
                    float len = _fgFullW * percentage;
                    Vector3 scale = _fg.localScale;
                    scale.x = Mathf.Max(0.001f, len);
                    _fg.localScale = scale;

                    Vector3 localPosition =
                        _fg.localPosition;

                    localPosition.x =
                        -(_fgFullW - len) * 0.5f;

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
