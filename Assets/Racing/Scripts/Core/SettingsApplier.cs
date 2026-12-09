using UnityEngine;

namespace Racing
{
    /// <summary>Applies saved settings to the engine. Called at startup and whenever a setting changes.</summary>
    public static class SettingsApplier
    {
        public static void Apply(GameSettings s)
        {
            if (s == null) return;
            AudioListener.volume = Mathf.Clamp01(s.masterVolume);
            if (s.qualityLevel >= 0 && s.qualityLevel < QualitySettings.names.Length)
                QualitySettings.SetQualityLevel(s.qualityLevel, true);
            // the lowest preset also drops detail sooner
            // Low / Medium / High: detail drops off sooner on the cheaper presets
            int n = QualitySettings.names.Length, q = QualitySettings.GetQualityLevel();
            float t = n > 1 ? q / (float)(n - 1) : 1f;
            QualitySettings.lodBias = t < 0.34f ? 0.6f : t < 0.67f ? 1.0f : 1.5f;
        }
    }
}
