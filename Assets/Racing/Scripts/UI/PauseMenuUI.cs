using UnityEngine;

namespace Racing
{
    /// <summary>Shows the pause panel while the race is paused (Esc / P / gamepad Start). Hook buttons to the public methods.</summary>
    public class PauseMenuUI : MonoBehaviour
    {
        [SerializeField] GameObject panel;
        [Tooltip("Optional settings panel (with a SettingsMenu) opened from the pause menu.")]
        [SerializeField] GameObject settingsPanel;

        RaceController race;

        void Start()
        {
            race = RaceController.Current;
            if (panel != null) panel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);
            if (race != null) race.StateChanged += OnStateChanged;
        }

        void OnDestroy()
        {
            if (race != null) race.StateChanged -= OnStateChanged;
        }

        void OnStateChanged(RaceState s)
        {
            bool paused = s == RaceState.Paused;
            if (panel != null) panel.SetActive(paused);
            if (!paused && settingsPanel != null) settingsPanel.SetActive(false);
        }

        public void Resume()
        {
            if (race != null) race.Resume();
        }

        public void Restart() => GameManager.Instance.RestartCurrentRace();

        public void MainMenu() => GameManager.Instance.ReturnToMenu();

        public void OpenSettings()
        {
            if (settingsPanel == null) return;
            settingsPanel.SetActive(true);
            if (panel != null) panel.SetActive(false);
        }

        public void CloseSettings()
        {
            if (settingsPanel != null) settingsPanel.SetActive(false);
            if (panel != null) panel.SetActive(race != null && race.State == RaceState.Paused);
        }
    }
}
