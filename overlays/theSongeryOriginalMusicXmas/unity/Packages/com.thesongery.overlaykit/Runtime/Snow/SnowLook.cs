using System;
using UnityEngine;

namespace TheSongery.OverlayKit
{
    /// <summary>
    /// One look shared by every snow effect (caps, pile, falling clumps, puffs) so they match.
    /// <see cref="intensity"/> is the master "flashiness" knob: it scales sparkle, translucency, contact shadow
    /// and surface lumpiness together. 0 = flat matte snow, 1 = default, 2 = very flashy.
    /// Edits apply live in the editor.
    /// </summary>
    [CreateAssetMenu(menuName = "TheSongery/Snow Look", fileName = "SnowLook")]
    public class SnowLook : ScriptableObject
    {
        [Tooltip("Master flashiness: scales sparkle, translucency, contact shadow and lumpiness together.")]
        [Range(0f, 2f)] public float intensity = 1f;

        [Header("Light")]
        public Color albedo = new Color(0.97f, 0.98f, 1f);
        [Tooltip("Direction the light comes FROM. x right, y up, z toward the camera.")]
        public Vector3 lightDirection = new Vector3(-0.45f, 0.75f, 0.55f);
        public Color sunColor = new Color(1f, 0.97f, 0.92f);
        [Range(0f, 2f)] public float sunIntensity = 1.0f;
        [Tooltip("Ambient light from above; blue gives the snow its cold shadows.")]
        public Color skyColor = new Color(0.72f, 0.8f, 1f);
        [Range(0f, 2f)] public float skyIntensity = 0.5f;
        [Tooltip("Softens the light/shadow terminator (snow scatters light).")]
        [Range(0f, 1f)] public float wrap = 0.55f;

        [Header("Shadow")]
        [Tooltip("Occlusion where the snow meets what it rests on.")]
        [Range(0f, 1f)] public float contactShadow = 0.55f;
        public Color shadowTint = new Color(0.5f, 0.6f, 0.88f);

        [Header("Translucency")]
        public Color rimColor = new Color(0.72f, 0.86f, 1f);
        [Range(0f, 2f)] public float rimStrength = 0.3f;
        [Range(0.5f, 8f)] public float rimPower = 2.5f;

        [Header("Surface")]
        [Tooltip("Bumpiness of the snow surface, px of fake height.")]
        [Range(0f, 4f)] public float lumpiness = 0.7f;
        [Tooltip("Graininess of the silhouette, px.")]
        [Range(0f, 3f)] public float edgeJitter = 0.7f;

        [Header("Sparkle")]
        [Tooltip("Fraction of sparkle cells that hold a glint.")]
        [Range(0f, 1f)] public float sparkleDensity = 0.22f;
        [Range(0f, 6f)] public float sparkleIntensity = 3f;
        public Color sparkleColor = new Color(1f, 1f, 1f);
        [Tooltip("One glint candidate per cell of this size, px.")]
        [Range(1f, 12f)] public float sparkleCellPx = 4f;
        [Tooltip("Twinkle speed, radians per frame. The hold frame is frozen, so this only shows in the intro/outro.")]
        [Range(0f, 1f)] public float sparkleTwinkle = 0.12f;

        /// <summary>Raised when the asset is edited, so effects can refresh live.</summary>
        public static event Action<SnowLook> Changed;
        void OnValidate() => Changed?.Invoke(this);

        static readonly int k_Intensity = Shader.PropertyToID("_SnowIntensity");
        static readonly int k_Albedo = Shader.PropertyToID("_SnowAlbedo");
        static readonly int k_LightDir = Shader.PropertyToID("_SnowLightDir");
        static readonly int k_SunColor = Shader.PropertyToID("_SnowSunColor");
        static readonly int k_SunIntensity = Shader.PropertyToID("_SnowSunIntensity");
        static readonly int k_SkyColor = Shader.PropertyToID("_SnowSkyColor");
        static readonly int k_SkyIntensity = Shader.PropertyToID("_SnowSkyIntensity");
        static readonly int k_Wrap = Shader.PropertyToID("_SnowWrap");
        static readonly int k_ContactShadow = Shader.PropertyToID("_SnowContactShadow");
        static readonly int k_ShadowTint = Shader.PropertyToID("_SnowShadowTint");
        static readonly int k_RimColor = Shader.PropertyToID("_SnowRimColor");
        static readonly int k_RimStrength = Shader.PropertyToID("_SnowRimStrength");
        static readonly int k_RimPower = Shader.PropertyToID("_SnowRimPower");
        static readonly int k_Lumpiness = Shader.PropertyToID("_SnowLumpiness");
        static readonly int k_EdgeJitter = Shader.PropertyToID("_SnowEdgeJitter");
        static readonly int k_SparkleDensity = Shader.PropertyToID("_SnowSparkleDensity");
        static readonly int k_SparkleIntensity = Shader.PropertyToID("_SnowSparkleIntensity");
        static readonly int k_SparkleColor = Shader.PropertyToID("_SnowSparkleColor");
        static readonly int k_SparkleCell = Shader.PropertyToID("_SnowSparkleCell");
        static readonly int k_SparkleTwinkle = Shader.PropertyToID("_SnowSparkleTwinkle");

        public void Apply(MaterialPropertyBlock m)
        {
            m.SetFloat(k_Intensity, intensity);
            m.SetColor(k_Albedo, albedo);
            m.SetVector(k_LightDir, lightDirection.sqrMagnitude > 1e-6f ? lightDirection.normalized : Vector3.up);
            m.SetColor(k_SunColor, sunColor);
            m.SetFloat(k_SunIntensity, sunIntensity);
            m.SetColor(k_SkyColor, skyColor);
            m.SetFloat(k_SkyIntensity, skyIntensity);
            m.SetFloat(k_Wrap, wrap);
            m.SetFloat(k_ContactShadow, contactShadow);
            m.SetColor(k_ShadowTint, shadowTint);
            m.SetColor(k_RimColor, rimColor);
            m.SetFloat(k_RimStrength, rimStrength);
            m.SetFloat(k_RimPower, rimPower);
            m.SetFloat(k_Lumpiness, lumpiness);
            m.SetFloat(k_EdgeJitter, edgeJitter);
            m.SetFloat(k_SparkleDensity, sparkleDensity);
            m.SetFloat(k_SparkleIntensity, sparkleIntensity);
            m.SetColor(k_SparkleColor, sparkleColor);
            m.SetFloat(k_SparkleCell, sparkleCellPx);
            m.SetFloat(k_SparkleTwinkle, sparkleTwinkle);
        }
    }
}
