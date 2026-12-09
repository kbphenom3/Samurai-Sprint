using System.Text;
using TMPro;
using UnityEngine;

namespace Racing
{
    /// <summary>Opening screen. Hook the buttons to Play / ShowSettings / ShowRecords / ShowMain / Quit.</summary>
    public class MainMenuController : MonoBehaviour
    {
        [SerializeField] GameObject mainPanel;
        [SerializeField] GameObject settingsPanel;
        [SerializeField] GameObject recordsPanel;
        [SerializeField] GameObject garagePanel;
        [SerializeField] GameObject paintPanel;
        [SerializeField] GameObject practicePanel;
        [SerializeField] GameObject profilePanel;
        [SerializeField] TMP_Text driverText;
        [SerializeField] UnityEngine.UI.Button tougeButton;
        [SerializeField] TMP_Text tougeLabel;
        [SerializeField] TMP_Text highScoreText;
        [SerializeField] TMP_Text recordsText;

        void Start()
        {
            Time.timeScale = 1f;
            _ = GameManager.Instance;   // make sure it exists and settings are applied
            RefreshHighScore();
            ShowMain();
        }

        public void Play() => GameManager.Instance.StartChampionship();

        public void ShowMain()
        {
            RefreshHighScore();
            ShowOnly(mainPanel);
        }

        public void ShowSettings() => ShowOnly(settingsPanel);

        public void ShowRecords()
        {
            BuildRecords();
            ShowOnly(recordsPanel);
        }

        public void ShowGarage() => ShowOnly(garagePanel);

        public void ShowPaint() => ShowOnly(paintPanel);

        public void ShowPractice() => ShowOnly(practicePanel);

        public void ShowProfiles() => ShowOnly(profilePanel);

        public void PlayTouge()
        {
            if (GameManager.Instance.TougeUnlocked) GameManager.Instance.StartTouge();
            else Sfx.Play("error");
        }

        void OnEnable() => SaveSystem.ProfileChanged += OnProfileChanged;
        void OnDisable() => SaveSystem.ProfileChanged -= OnProfileChanged;

        void OnProfileChanged()
        {
            RefreshHighScore();
            var paint = FindFirstObjectByType<CarPaint>();
            if (paint != null) { paint.Apply(SaveSystem.Data.paintColor, SaveSystem.Data.paintStyle); paint.ApplyRims(SaveSystem.Data.rimColor); }
            // the new driver's car (and wheels) on the turntable
            var room = FindFirstObjectByType<CarShowroom>();
            if (room != null) room.Show(CarCatalog.Current);
        }

        public void Quit() => GameManager.Instance.QuitGame();

        public void ResetRecords()
        {
            SaveSystem.ResetRecords();
            RefreshHighScore();
            BuildRecords();
        }

        void ShowOnly(GameObject panel)
        {
            if (panel != null && !panel.activeSelf) StartCoroutine(PanelIn(panel));
            if (mainPanel != null) mainPanel.SetActive(panel == mainPanel);
            if (settingsPanel != null) settingsPanel.SetActive(panel == settingsPanel);
            if (recordsPanel != null) recordsPanel.SetActive(panel == recordsPanel);
            if (garagePanel != null) garagePanel.SetActive(panel == garagePanel);
            if (paintPanel != null) paintPanel.SetActive(panel == paintPanel);
            if (practicePanel != null) practicePanel.SetActive(panel == practicePanel);
            if (profilePanel != null) profilePanel.SetActive(panel == profilePanel);
            bool showroom = panel != null && (panel == garagePanel || panel == paintPanel);
            MenuIntro.Showroom = showroom;
            ShowroomLighting.Set(showroom);
        }

        /// <summary>New page: quick fade + slide in from the left with a blade sound.</summary>
        System.Collections.IEnumerator PanelIn(GameObject panel)
        {
            var group = panel.GetComponent<CanvasGroup>();
            if (group == null) group = panel.AddComponent<CanvasGroup>();
            var rt = (RectTransform)panel.transform;
            Vector2 home = rt.anchoredPosition;
            Sfx.Play("whoosh", 0.35f);
            float t = 0f;
            while (t < 0.22f)
            {
                t += Time.unscaledDeltaTime;
                float v = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.22f), 3f);
                group.alpha = v;
                rt.anchoredPosition = home + new Vector2(-60f * (1f - v), 0f);
                yield return null;
            }
            group.alpha = 1f;
            rt.anchoredPosition = home;
        }

        void RefreshHighScore()
        {
            if (highScoreText != null)
                highScoreText.text = $"Championship High Score: {SaveSystem.Data.championshipHighScore:N0}";
            if (driverText != null) driverText.text = $"DRIVER  <color=#FFD54A>{SaveSystem.ActiveName}</color>";
            bool open = GameManager.Instance.TougeUnlocked;
            if (tougeLabel != null) tougeLabel.text = open ? "Touge Showdown" : "Touge  [LOCKED]";
            if (tougeButton != null)
            {
                var img = tougeButton.GetComponent<UnityEngine.UI.Image>();
                if (img != null) img.color = open ? new Color(0.35f, 0.08f, 0.55f, 1f) : new Color(0.1f, 0.1f, 0.14f, 0.8f);
            }
        }

        void BuildRecords()
        {
            if (recordsText == null) return;
            var sb = new StringBuilder();
            var all = new System.Collections.Generic.List<LevelConfig>(GameManager.Instance.Championship);
            if (GameManager.Instance.Touge != null) all.Add(GameManager.Instance.Touge);
            foreach (var lvl in all)
            {
                if (lvl == null) continue;
                sb.AppendLine($"<b>{lvl.displayName}</b>");
                if (SaveSystem.TryGetRecord(lvl.trackId, out var r))
                {
                    sb.AppendLine($"  Best lap   {TimeFormat.Format(r.bestLapTime)}");
                    sb.AppendLine($"  Best race  {TimeFormat.Format(r.bestRaceTime)}");
                    sb.AppendLine($"  Best score {r.bestScore:N0}");
                    if (r.winTimes != null)
                    {
                        var wins = new StringBuilder();
                        for (int i = 0; i < r.winTimes.Length && i < AIDifficulty.Count; i++)
                            if (r.winTimes[i] > 0f) wins.Append($"  {AIDifficulty.Get(i).name} {TimeFormat.Format(r.winTimes[i])}");
                        if (wins.Length > 0) sb.AppendLine($"  <color=#7CFF9A>Wins:</color>{wins}");
                    }
                }
                else
                {
                    sb.AppendLine("  No records yet");
                }
                sb.AppendLine();
            }
            sb.Append($"<b>Championship high score: {SaveSystem.Data.championshipHighScore:N0}</b>");
            recordsText.text = sb.ToString();
        }
    }
}
