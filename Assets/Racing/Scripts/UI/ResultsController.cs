using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>Closing screen shown after every race. Hook buttons to Next / Retry / MainMenu / Quit.</summary>
    public class ResultsController : MonoBehaviour
    {
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text detailsText;
        [SerializeField] TMP_Text totalText;
        [SerializeField] GameObject nextButton;
        [SerializeField] GameObject newRecordBadge;

        [Header("Style")]
        [SerializeField] RectTransform panel;
        [SerializeField] CanvasGroup panelGroup;
        [SerializeField] TMP_Text rankText;
        [SerializeField] TMP_Text rankWordText;
        [SerializeField] Image backdrop;          // full-screen tint: deep violet on a win, blood red on a loss
        [SerializeField] RectTransform slash;

        // style rank, worst to best (points thresholds)
        static readonly string[] Ranks = { "D", "C", "B", "A", "S", "SS", "SSS" };
        static readonly string[] RankWords = { "DULL", "CLEAN", "BRUTAL", "ATOMIC", "SAVAGE", "SHOGUN", "SAMURAI!!" };
        static readonly int[] RankPoints = { 0, 1100, 1700, 2300, 2900, 3500, 4200 };
        static readonly Color[] RankColors =
        {
            new Color(0.6f, 0.6f, 0.65f), new Color(0.45f, 0.8f, 1f), new Color(0.4f, 1f, 0.5f), new Color(1f, 0.85f, 0.25f),
            new Color(1f, 0.45f, 0.15f), new Color(1f, 0.15f, 0.25f), new Color(0.85f, 0.3f, 1f)
        };

        void Start()
        {
            Time.timeScale = 1f;
            var gm = GameManager.Instance;
            if (gm.LastResult != null) Sfx.Play(gm.LastResult.finished ? "finish" : "error", 0.8f);
            var r = gm.LastResult;

            if (nextButton != null) nextButton.SetActive(gm.HasNextLevel);

            if (r == null)
            {
                Set(titleText, "No race yet");
                Set(detailsText, "");
                Set(totalText, "");
                if (newRecordBadge != null) newRecordBadge.SetActive(false);
                return;
            }

            if (!r.finished) Set(titleText, string.IsNullOrEmpty(r.failReason) ? "Out of Time!" : "Off the Mountain!");
            else if (gm.IsPractice) Set(titleText, "Practice Complete!");
            else if (gm.IsTouge) Set(titleText, r.position == 1 || r.totalRacers <= 1 ? "Pass of Apostasy Conquered!" : "Showdown Lost");
            else if (gm.RunOver) Set(titleText, "Championship Complete!");
            else Set(titleText, $"{r.trackName} Complete!");

            var sb = new StringBuilder();
            sb.AppendLine($"Track: {r.trackName}");
            sb.AppendLine($"Race time: {TimeFormat.Format(r.raceTime)}" + Flag(r, RecordFlags.BestRace));
            sb.AppendLine($"Best lap: {TimeFormat.Format(r.bestLap)}" + Flag(r, RecordFlags.BestLap));
            if (r.totalRacers > 1) sb.AppendLine($"Position: {r.position} of {r.totalRacers}");
            sb.AppendLine();
            sb.AppendLine($"Checkpoints & laps: {r.checkpointPoints:N0}");
            if (r.finished)
            {
                sb.AppendLine($"Finish bonus: {r.points - r.checkpointPoints - r.timeBonus - r.positionBonus:N0}");
                sb.AppendLine($"Time bonus: {r.timeBonus:N0}");
                if (r.positionBonus > 0) sb.AppendLine($"Position bonus: {r.positionBonus:N0}");
            }
            if (r.perfectLaunch) sb.AppendLine("<color=#7CFF9A>Perfect launch!</color>");
            foreach (var u in r.newUnlocks) sb.AppendLine($"<color=#FF5A5A>UNLOCKED  {u}</color>");
            sb.AppendLine($"<b>Race points: {r.points:N0}</b>" + Flag(r, RecordFlags.BestScore));
            sb.Append($"Garage credits: <color=#FFD54A>+{r.creditsEarned:N0}</color>  (total {SaveSystem.Data.credits:N0})");
            if (r.difficultyBonus != 0)
                sb.Append(r.difficultyBonus > 0
                    ? $"\n<color=#7CFF9A>{AIDifficulty.Current.name} rivals beaten: +{r.difficultyBonus:N0} credits</color>"
                    : $"\n<color=#8C8CA8>{AIDifficulty.Current.name} rivals: {r.difficultyBonus:N0} credits</color>");
            Set(detailsText, sb.ToString());

            string total = $"Championship points: {gm.ChampionshipPoints:N0}";
            if (gm.IsTouge || gm.IsPractice)
            {
                total = gm.IsTouge ? "TOUGE SHOWDOWN" : "PRACTICE";
            }
            else if (gm.RunOver)
            {
                total += $"\nHigh score: {SaveSystem.Data.championshipHighScore:N0}";
                if (gm.NewChampionshipRecord) total += "  <color=#FFD54A>NEW HIGH SCORE!</color>";
            }
            else
            {
                total += $"\nNext: race {gm.CurrentLevelIndex + 2} of {gm.Championship.Count}";
            }
            Set(totalText, total);

            if (newRecordBadge != null)
                newRecordBadge.SetActive(r.records != RecordFlags.None || gm.NewChampionshipRecord);

            ShowStandings(r);
            StartCoroutine(Present(r));
        }

        /// <summary>Final classification (with the rivals' names and cars) in the right-hand column.</summary>
        void ShowStandings(RaceResult r)
        {
            if (r.standings == null || r.standings.Count < 2 || detailsText == null) return;
            var canvas = detailsText.canvas != null ? detailsText.canvas.rootCanvas : null;
            if (canvas == null) return;
            var go = new GameObject("Leaderboard", typeof(RectTransform));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f); rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-20f, 30f); rt.sizeDelta = new Vector2(560f, 300f);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = detailsText.font; t.fontSharedMaterial = detailsText.fontSharedMaterial;
            t.fontSize = 24; t.richText = true; t.alignment = TextAlignmentOptions.BottomLeft; t.lineSpacing = 8f;
            t.outlineWidth = 0.2f; t.outlineColor = new Color32(0, 0, 0, 200);
            var sb = new StringBuilder("<size=120%><color=#FFD54A>RACE RESULT</color></size>\n");
            foreach (var line in r.standings) sb.AppendLine(line);
            t.text = sb.ToString();
        }

        // ------------------------------------------------------------------ win / loss presentation

        IEnumerator Present(RaceResult r)
        {
            bool win = r.finished;
            int rank = 0;
            for (int i = 0; i < RankPoints.Length; i++) if (r.points >= RankPoints[i]) rank = i;
            if (!win) rank = 0;
            if (r.finished && r.totalRacers > 1 && r.position == 1) rank = Mathf.Max(rank, 3);   // a win is at least A

            if (backdrop != null) backdrop.color = win ? new Color(0.1f, 0.02f, 0.22f, 0.9f) : new Color(0.3f, 0.0f, 0.02f, 0.92f);
            if (rankText != null) { rankText.text = win ? Ranks[rank] : "X"; rankText.color = win ? RankColors[rank] : new Color(1f, 0.15f, 0.15f); rankText.alpha = 0f; }
            if (rankWordText != null) { rankWordText.text = win ? RankWords[rank] : "DISHONORED"; rankWordText.alpha = 0f; }
            if (detailsText != null) detailsText.maxVisibleCharacters = 0;

            // panel slams up into place
            Vector2 home = panel != null ? panel.anchoredPosition : Vector2.zero;
            float t = 0f;
            while (t < 0.35f)
            {
                t += Time.unscaledDeltaTime;
                float v = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.35f), 3f);
                if (panel != null) panel.anchoredPosition = home + new Vector2(0f, -160f * (1f - v));
                if (panelGroup != null) panelGroup.alpha = v;
                yield return null;
            }
            if (panel != null) panel.anchoredPosition = home;

            // slash across the screen
            if (slash != null) StartCoroutine(Slash());

            // title shake on a loss
            if (!win && titleText != null) StartCoroutine(Shake(titleText.rectTransform, 0.5f, 14f));

            yield return new WaitForSecondsRealtime(0.25f);

            // rank stamp
            Sfx.Play(win ? "rank" : "fail", 1f);
            t = 0f;
            while (t < 0.32f)
            {
                t += Time.unscaledDeltaTime;
                float v = Mathf.Clamp01(t / 0.32f);
                float e = 1f - Mathf.Pow(1f - v, 4f);
                if (rankText != null)
                {
                    rankText.alpha = v;
                    rankText.rectTransform.localScale = Vector3.one * Mathf.Lerp(3.2f, 1f, e);
                    rankText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-35f, -10f, e));
                }
                yield return null;
            }
            if (rankText != null) StartCoroutine(Shake(rankText.rectTransform, 0.25f, 10f));
            if (rankWordText != null)
            {
                t = 0f;
                while (t < 0.2f) { t += Time.unscaledDeltaTime; rankWordText.alpha = t / 0.2f; yield return null; }
            }

            // type the breakdown out line by line
            if (detailsText != null)
            {
                detailsText.ForceMeshUpdate();
                int total = detailsText.textInfo.characterCount;
                float c = 0f;
                while (detailsText.maxVisibleCharacters < total)
                {
                    c += Time.unscaledDeltaTime * 240f;
                    detailsText.maxVisibleCharacters = Mathf.Min(total, (int)c);
                    yield return null;
                }
                detailsText.maxVisibleCharacters = 99999;
            }
        }

        IEnumerator Slash()
        {
            slash.gameObject.SetActive(true);
            Sfx.Play("whoosh", 0.8f);
            float w = ((RectTransform)slash.parent).rect.width + 800f;
            float t = 0f;
            while (t < 0.3f)
            {
                t += Time.unscaledDeltaTime;
                slash.anchoredPosition = new Vector2(Mathf.Lerp(-w * 0.5f, w * 0.5f, t / 0.3f), 120f);
                yield return null;
            }
            slash.gameObject.SetActive(false);
        }

        static IEnumerator Shake(RectTransform rt, float time, float amount)
        {
            Vector2 home = rt.anchoredPosition;
            float t = 0f;
            while (t < time)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - t / time;
                rt.anchoredPosition = home + Random.insideUnitCircle * amount * k;
                yield return null;
            }
            rt.anchoredPosition = home;
        }

        public void Next() => GameManager.Instance.NextLevel();
        public void Retry() => GameManager.Instance.RetryRace();
        public void WatchReplay() => GameManager.Instance.WatchReplay();
        public void MainMenu() => GameManager.Instance.ReturnToMenu();
        public void Quit() => GameManager.Instance.QuitGame();

        static string Flag(RaceResult r, RecordFlags f) =>
            (r.records & f) != 0 ? "  <color=#FFD54A>NEW!</color>" : "";

        static void Set(TMP_Text t, string s)
        {
            if (t != null) t.text = s;
        }
    }
}
