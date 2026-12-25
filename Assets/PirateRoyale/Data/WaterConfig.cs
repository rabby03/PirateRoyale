using UnityEngine;

namespace PirateRoyale.Data
{
    [CreateAssetMenu(menuName = "Pirate Royale/Water Config", fileName = "WaterConfig")]
    public sealed class WaterConfig : ScriptableObject
    {
        [Header("Large swells")]
        [Min(0f)] public float windSpeed = 0.72f;
        [Min(0f)] public float waveScale = 0.42f;
        [Min(0f)] public float waveHeight = 0.055f;
        [Header("Foam")]
        [Range(0f, 2f)] public float foamIntensity = 0.28f;
        [Min(0.01f)] public float shorelineWidth = 0.8f;
        [Min(0.01f)] public float wakeLifetime = 0.85f;
        [Header("Water optics")]
        [Range(0f, 2f)] public float reflectionStrength = 0.55f;
        [Range(0f, 1f)] public float refractionStrength = 0.08f;
        [Min(0f)] public float absorption = 0.35f;
        [Range(0f, 2f)] public float subsurfaceStrength = 0.32f;
        [Range(0f, 2f)] public float causticsStrength = 0.28f;
        [Range(0f, 1f)] public float glintStrength = 0.14f;
        [Range(0f, 2f)] public float rippleStrength = 0.5f;
        [Range(0f, 1f)] public float sparkleStrength = 0.35f;
        [Range(0.1f, 1f)] public float opacity = 0.64f;
        [Header("Ship-water physics")]
        [Range(0.2f, 3f)] public float buoyancyResponseScale = 1f;
        [Range(0f, 3f)] public float surfStrength = 1f;
        [Min(0f)] public float wakeWaveHeight = 0.018f;
        [Min(0.01f)] public float wakePropagationSpeed = 1.1f;
        [Min(0.01f)] public float wakeWaveLifetime = 1.6f;
        [Header("Underwater")]
        public bool underwaterEnabled = true;
        public Color underwaterTint = new Color(0.03f, 0.25f, 0.3f, 0.28f);
    }
}
