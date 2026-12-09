using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Settings: four volume sliders (master, car, effects, music), graphics quality, ghost toggle,
    /// rival difficulty and catch-up strength.
    /// Settings are shared by every profile; changes apply instantly and are saved on close.
    /// </summary>
    public class SettingsMenu : MonoBehaviour
    {
        static readonly string[] Names = { "Master", "Car", "Effects", "Music" };

        [SerializeField] Slider[] volumeSliders = new Slider[4];
        [SerializeField] TMP_Text[] volumeLabels = new TMP_Text[4];
        [SerializeField] TMP_Dropdown qualityDropdown;
        [SerializeField] Toggle ghostToggle;
        [SerializeField] TMP_Text difficultyText;
        [SerializeField] TMP_Text catchUpText;

        bool loading;
        bool dirty;

        void Awake()
        {
            for (int i = 0; i < volumeSliders.Length; i++)
            {
                var s = volumeSliders[i];
                if (s == null) continue;
                s.minValue = 0f; s.maxValue = 1f;
                int idx = i;
                s.onValueChanged.AddListener(v => OnVolume(idx, v));
            }
            if (qualityDropdown != null)
            {
                qualityDropdown.ClearOptions();
                qualityDropdown.AddOptions(new List<string>(QualitySettings.names));
                qualityDropdown.onValueChanged.AddListener(OnQualityChanged);
            }
            if (ghostToggle != null) ghostToggle.onValueChanged.AddListener(OnGhostChanged);
        }

        void OnEnable()
        {
            loading = true;
            var st = SaveSystem.Settings;
            for (int i = 0; i < volumeSliders.Length; i++)
            {
                float v = Get(st, i);
                if (volumeSliders[i] != null) volumeSliders[i].value = v;
                Label(i, v);
            }
            if (qualityDropdown != null)
            {
                qualityDropdown.value = st.qualityLevel >= 0 ? st.qualityLevel : QualitySettings.GetQualityLevel();
                qualityDropdown.RefreshShownValue();
            }
            if (ghostToggle != null) ghostToggle.isOn = st.showGhost;
            RefreshAI();
            // rival skill and catch-up are chosen before a race, not changed halfway through one
            bool inRace = RaceController.Current != null;
            for (int i = 0; i < 2; i++)
            {
                var row = transform.Find($"AIOption{i}");
                if (row != null) row.gameObject.SetActive(!inRace);
            }
            loading = false;
        }

        void OnDisable()
        {
            if (!dirty) return;
            SaveSystem.SaveSettings();
            dirty = false;
        }

        static float Get(GameSettings s, int i) => i == 0 ? s.masterVolume : i == 1 ? s.carVolume : i == 2 ? s.sfxVolume : s.musicVolume;

        void OnVolume(int i, float v)
        {
            Label(i, v);
            if (loading) return;
            var s = SaveSystem.Settings;
            if (i == 0) s.masterVolume = v; else if (i == 1) s.carVolume = v; else if (i == 2) s.sfxVolume = v; else s.musicVolume = v;
            ApplyNow();
        }

        void OnQualityChanged(int index)
        {
            if (loading) return;
            SaveSystem.Settings.qualityLevel = index;
            ApplyNow();
        }

        void OnGhostChanged(bool on)
        {
            if (loading) return;
            SaveSystem.Settings.showGhost = on;
            ApplyNow();
        }

        /// <summary>Rival skill (how well they brake, corner and race – not a faster car).</summary>
        public void ChangeDifficulty(int delta)
        {
            var s = SaveSystem.Settings;
            s.aiDifficulty = (s.aiDifficulty + delta + AIDifficulty.Count) % AIDifficulty.Count;
            RefreshAI(); dirty = true;
        }

        /// <summary>Catch-up (rubber-banding) strength, independent of difficulty.</summary>
        public void ChangeCatchUp(int delta)
        {
            var s = SaveSystem.Settings;
            s.catchUp = (s.catchUp + delta + AIDifficulty.CatchUpNames.Length) % AIDifficulty.CatchUpNames.Length;
            RefreshAI(); dirty = true;
        }

        void RefreshAI()
        {
            var s = SaveSystem.Settings;
            var d = AIDifficulty.Get(s.aiDifficulty);
            if (difficultyText != null) difficultyText.text = $"{d.name} <size=70%><color=#7CFF9A>x{d.creditMultiplier:0.##}</color></size>";
            if (catchUpText != null) catchUpText.text = AIDifficulty.CatchUpNames[Mathf.Clamp(s.catchUp, 0, AIDifficulty.CatchUpNames.Length - 1)];
        }

        void ApplyNow()
        {
            SettingsApplier.Apply(SaveSystem.Settings);
            dirty = true;
        }

        void Label(int i, float v)
        {
            if (i < volumeLabels.Length && volumeLabels[i] != null)
                volumeLabels[i].text = $"{Names[i]} {Mathf.RoundToInt(v * 100f)}%";
        }
    }
}
