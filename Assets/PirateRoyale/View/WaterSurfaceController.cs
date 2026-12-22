using System;
using System.Collections.Generic;
using PirateRoyale.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace PirateRoyale.View
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WaterSurfaceController : MonoBehaviour
    {
        [Header("Configuration")]
        public WaterConfig profile;
        public bool underwaterEnabled = true;
        [Header("Fallback values")]
        [Min(0f)] public float windSpeed = 0.72f;
        [Min(0f)] public float waveScale = 0.42f;
        [Min(0f)] public float waveHeight = 0.055f;
        [Range(0f, 2f)] public float foamIntensity = 0.28f;
        [Range(0f, 2f)] public float reflectionStrength = 0.55f;
        [Range(0f, 1f)] public float refractionStrength = 0.08f;
        [Min(0f)] public float absorption = 0.35f;
        [Range(0f, 2f)] public float subsurfaceStrength = 0.32f;
        [Range(0f, 2f)] public float causticsStrength = 0f;
        [Range(0f, 1f)] public float glintStrength = 0.14f;
        [Range(0f, 2f)] public float rippleStrength = 0.5f;
        [Range(0f, 1f)] public float sparkleStrength = 0.35f;
        [Min(0.01f)] public float shorelineWidth = 0.8f;
        [Min(0.01f)] public float wakeLifetime = 0.85f;
        [Header("Ship-water physics")]
        [Range(0.2f, 3f)] public float buoyancyResponseScale = 1f;
        [Range(0f, 3f)] public float surfStrength = 1f;
        [Min(0f)] public float wakeWaveHeight = 0.018f;
        [Min(0.01f)] public float wakePropagationSpeed = 1.1f;
        [Min(0.01f)] public float wakeWaveLifetime = 1.6f;

        private readonly List<Wake> _wakes = new List<Wake>(24);
        private readonly List<WaterHullExclusion> _exclusions = new List<WaterHullExclusion>(8);
        private readonly Vector4[] _wakePoints = new Vector4[16];
        private readonly Vector4[] _wakeData = new Vector4[16];
        private MaterialPropertyBlock _propertyBlock;
        private MeshRenderer _renderer;
        private Bounds _localBounds;

        private struct Wake { public Vector3 Position; public float Age, Radius, Strength; }
        private static readonly int WindSpeedId = Shader.PropertyToID("_WaveSpeed");
        private static readonly int WaveScaleId = Shader.PropertyToID("_WaveScale");
        private static readonly int WaveHeightId = Shader.PropertyToID("_WaveHeight");
        private static readonly int FoamIntensityId = Shader.PropertyToID("_FoamStrength");
        private static readonly int ReflectionStrengthId = Shader.PropertyToID("_ReflectionStrength");
        private static readonly int RefractionStrengthId = Shader.PropertyToID("_RefractionStrength");
        private static readonly int AbsorptionId = Shader.PropertyToID("_Absorption");
        private static readonly int SubsurfaceStrengthId = Shader.PropertyToID("_SubsurfaceStrength");
        private static readonly int CausticsStrengthId = Shader.PropertyToID("_CausticsStrength");
        private static readonly int GlintStrengthId = Shader.PropertyToID("_GlintStrength");
        private static readonly int RippleStrengthId = Shader.PropertyToID("_RippleStrength");
        private static readonly int SparkleStrengthId = Shader.PropertyToID("_SparkleStrength");
        private static readonly int ShorelineWidthId = Shader.PropertyToID("_ShorelineWidth");
        private static readonly int WakeCountId = Shader.PropertyToID("_WakeCount");
        private static readonly int WakePointsId = Shader.PropertyToID("_WakePoints");
        private static readonly int WakeDataId = Shader.PropertyToID("_WakeData");
        private static readonly int SurfaceSizeId = Shader.PropertyToID("_SurfaceSize");
        private static readonly int WakeWaveHeightId = Shader.PropertyToID("_WakeWaveHeight");
        private static readonly int WakePropSpeedId = Shader.PropertyToID("_WakePropSpeed");
        private static readonly int WakeWaveLifetimeId = Shader.PropertyToID("_WakeWaveLifetime");

        /// <summary>Resolved ship-physics tuning (profile wins over fallbacks).</summary>
        public float SurfStrength => Value(c => c.surfStrength, surfStrength);
        public float BuoyancyResponseScale => Value(c => c.buoyancyResponseScale, buoyancyResponseScale);
        public float WakeWaveHeight => Value(c => c.wakeWaveHeight, wakeWaveHeight);
        public float WakePropagationSpeed => Value(c => c.wakePropagationSpeed, wakePropagationSpeed);
        public float WakeWaveLifetime => Value(c => c.wakeWaveLifetime, wakeWaveLifetime);

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _propertyBlock = new MaterialPropertyBlock();
            Mesh mesh = GetComponent<MeshFilter>().sharedMesh;
            _localBounds = mesh != null ? mesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        private void Update()
        {
            float pruneAt = Mathf.Max(CurrentWakeLifetime, WakeWaveLifetime);
            for (int i = _wakes.Count - 1; i >= 0; i--)
            {
                Wake wake = _wakes[i]; wake.Age += Time.deltaTime;
                if (wake.Age >= pruneAt) _wakes.RemoveAt(i); else _wakes[i] = wake;
            }
            ApplyShaderParameters();
        }

        private float CurrentWakeLifetime => profile != null ? profile.wakeLifetime : wakeLifetime;
        private float Value(Func<WaterConfig, float> selector, float fallback) => profile != null ? selector(profile) : fallback;

        private void ApplyShaderParameters()
        {
            _renderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetFloat(WindSpeedId, Value(c => c.windSpeed, windSpeed));
            _propertyBlock.SetFloat(WaveScaleId, Value(c => c.waveScale, waveScale));
            _propertyBlock.SetFloat(WaveHeightId, Value(c => c.waveHeight, waveHeight));
            _propertyBlock.SetFloat(FoamIntensityId, Value(c => c.foamIntensity, foamIntensity));
            _propertyBlock.SetFloat(ReflectionStrengthId, Value(c => c.reflectionStrength, reflectionStrength));
            _propertyBlock.SetFloat(RefractionStrengthId, Value(c => c.refractionStrength, refractionStrength));
            _propertyBlock.SetFloat(AbsorptionId, Value(c => c.absorption, absorption));
            _propertyBlock.SetFloat(SubsurfaceStrengthId, Value(c => c.subsurfaceStrength, subsurfaceStrength));
            _propertyBlock.SetFloat(CausticsStrengthId, Value(c => c.causticsStrength, causticsStrength));
            _propertyBlock.SetFloat(GlintStrengthId, Value(c => c.glintStrength, glintStrength));
            _propertyBlock.SetFloat(RippleStrengthId, Value(c => c.rippleStrength, rippleStrength));
            _propertyBlock.SetFloat(SparkleStrengthId, Value(c => c.sparkleStrength, sparkleStrength));
            float shoreline = Value(c => c.shorelineWidth, shorelineWidth);
            float horizontalScale = Mathf.Max(0.01f, Mathf.Max(transform.lossyScale.x, transform.lossyScale.z));
            _propertyBlock.SetFloat(ShorelineWidthId, shoreline / horizontalScale);
            _propertyBlock.SetVector(SurfaceSizeId, new Vector4(_localBounds.size.x, _localBounds.size.z, 0f, 0f));
            _propertyBlock.SetFloat(WakeWaveHeightId, WakeWaveHeight);
            _propertyBlock.SetFloat(WakePropSpeedId, WakePropagationSpeed);
            _propertyBlock.SetFloat(WakeWaveLifetimeId, WakeWaveLifetime);
            int count = Mathf.Min(_wakes.Count, _wakePoints.Length);
            for (int i = 0; i < count; i++)
            {
                Wake wake = _wakes[i];
                _wakePoints[i] = new Vector4(wake.Position.x, wake.Position.z, 0f, 0f);
                // Radius handed to the shader is the *expanded* ring radius so
                // the foam ring travels outward like a real ripple instead of
                // sitting still and fading. .w carries age in seconds for the
                // vertex wake-wave displacement.
                float expanded = wake.Radius + wake.Age * WakePropagationSpeed;
                _wakeData[i] = new Vector4(expanded, wake.Strength,
                    wake.Age / Mathf.Max(0.01f, CurrentWakeLifetime), wake.Age);
            }
            _propertyBlock.SetInt(WakeCountId, count);
            _propertyBlock.SetVectorArray(WakePointsId, _wakePoints);
            _propertyBlock.SetVectorArray(WakeDataId, _wakeData);
            _renderer.SetPropertyBlock(_propertyBlock);
        }

        public float GetSurfaceHeight(Vector3 worldPosition)
        {
            return GetSurfaceHeight(worldPosition, Time.time);
        }

        /// <summary>
        /// Full surface height at a point/time: ambient swell (mirrors
        /// PirateWater.shader WaveHeight exactly) plus the propagating ripple
        /// waves emitted by wakes/splashes, so one hull's wake physically
        /// lifts and rocks another hull that sails through it.
        /// </summary>
        public float GetSurfaceHeight(Vector3 worldPosition, float time)
        {
            float scale = Value(c => c.waveScale, waveScale), height = Value(c => c.waveHeight, waveHeight), speed = Value(c => c.windSpeed, windSpeed);
            Vector2 p = new Vector2(worldPosition.x, worldPosition.z);
            float a = Mathf.Sin(Vector2.Dot(p, new Vector2(1f, .24f).normalized) * scale * 3.1f + time * speed * 1.15f);
            float b = Mathf.Sin(Vector2.Dot(p, new Vector2(-.32f, 1f).normalized) * scale * 5f + time * speed * .78f);
            float c = Mathf.Sin(Vector2.Dot(p, new Vector2(.72f, .68f).normalized) * scale * 8.5f + time * speed * 1.62f);
            float d = Mathf.Sin(Vector2.Dot(p * 1.7f, new Vector2(-.8f, .35f).normalized) * scale * 13f + time * speed * .56f);
            float h = transform.position.y + (a * .32f + b * .30f + c * .22f + d * .16f) * height;
            return h + WakeWaveHeightAt(p, time);
        }

        /// <summary>Height contributed by expanding wake/splash ripple rings.
        /// Mirrors the vertex displacement in PirateWater.shader.</summary>
        private float WakeWaveHeightAt(Vector2 p, float time)
        {
            if (_wakes.Count == 0 || WakeWaveHeight <= 0f) return 0f;
            float life = Mathf.Max(0.01f, WakeWaveLifetime);
            float prop = WakePropagationSpeed;
            float ageOffset = time - Time.time;
            float sum = 0f;
            for (int i = 0; i < _wakes.Count; i++)
            {
                Wake w = _wakes[i];
                float age = w.Age + ageOffset;
                if (age < 0f || age >= life) continue;
                float dx = p.x - w.Position.x, dz = p.y - w.Position.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                float ringR = w.Radius + age * prop;
                float width = 0.16f + age * 0.22f;
                float dd = dist - ringR;
                float envelope = Mathf.Exp(-(dd * dd) / (2f * width * width));
                float fade = 1f - age / life;
                sum += WakeWaveHeight * w.Strength * fade * envelope
                       * Mathf.Sin(dd * 16f - age * 7f);
            }
            return sum;
        }

        /// <summary>Vertical water velocity (m/s) at a point, by centred
        /// finite difference in time. Buoyancy feed-forward: hulls are carried
        /// by rising/falling water instead of lagging behind it.</summary>
        public float GetSurfaceVelocityY(Vector3 worldPosition)
        {
            const float e = 0.03f;
            float t = Time.time;
            return (GetSurfaceHeight(worldPosition, t + e) - GetSurfaceHeight(worldPosition, t - e)) / (2f * e);
        }

        public Vector3 GetSurfaceNormal(Vector3 worldPosition)
        {
            const float epsilon = 0.08f;
            float left = GetSurfaceHeight(worldPosition - Vector3.right * epsilon), right = GetSurfaceHeight(worldPosition + Vector3.right * epsilon);
            float back = GetSurfaceHeight(worldPosition - Vector3.forward * epsilon), front = GetSurfaceHeight(worldPosition + Vector3.forward * epsilon);
            return new Vector3(left - right, epsilon * 2f, back - front).normalized;
        }

        public void EmitWake(Vector3 worldPosition, float radius = 0.35f, float strength = 1f)
        {
            if (_wakes.Count >= _wakePoints.Length) _wakes.RemoveAt(_wakes.Count - 1);
            _wakes.Insert(0, new Wake { Position = worldPosition, Radius = radius, Strength = strength });
        }

        /// <summary>Impact splash: a stronger, faster-expanding ripple than a
        /// trail wake. Used for entries into the water, projectile hits,
        /// deaths, collisions and spell impacts.</summary>
        public void EmitSplash(Vector3 worldPosition, float radius = 0.5f, float strength = 1.4f)
        {
            EmitWake(worldPosition, radius, strength);
        }

        /// <summary>Number of live wakes (diagnostics/tests).</summary>
        public int WakeCount => _wakes.Count;

        public void RegisterExclusion(WaterHullExclusion exclusion) { if (exclusion != null && !_exclusions.Contains(exclusion)) _exclusions.Add(exclusion); }
        public void UnregisterExclusion(WaterHullExclusion exclusion) { _exclusions.Remove(exclusion); }
        public bool IsExcluded(Vector3 worldPosition)
        {
            for (int i = _exclusions.Count - 1; i >= 0; i--)
            {
                if (_exclusions[i] == null) { _exclusions.RemoveAt(i); continue; }
                if (_exclusions[i].Contains(worldPosition)) return true;
            }
            return false;
        }
    }
}
