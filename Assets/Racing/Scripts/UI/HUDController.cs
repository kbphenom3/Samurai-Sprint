using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Racing HUD. Discrete values (laps, checkpoints, score, messages) update from RaceController
    /// events; continuous values (time, lap time, speed, position) are only rewritten when the
    /// shown value changes. Every field is optional.
    /// </summary>
    [DefaultExecutionOrder(100)]   // after RaceController, so the gauge range is known
    public class HUDController : MonoBehaviour
    {
        [Header("Race info")]
        [SerializeField] TMP_Text timeText;
        [SerializeField] TMP_Text lapText;
        [SerializeField] TMP_Text lapTimeText;
        [SerializeField] TMP_Text bestLapText;
        [SerializeField] TMP_Text checkpointText;
        [SerializeField] TMP_Text scoreText;
        [SerializeField] TMP_Text positionText;
        [SerializeField] GameObject positionGroup;

        [Header("Speedometer")]
        [SerializeField] TMP_Text speedText;
        [SerializeField] Image speedFill;
        [SerializeField] float maxSpeedKmh = 260f;
        [SerializeField] Gradient speedColors;

        [Header("Tachometer")]
        [SerializeField] RectTransform rpmNeedle;
        [SerializeField] RectTransform dialMarks;     // ticks + numbers are generated in here
        [SerializeField] float dialRadius = 150f;
        [SerializeField] Image redlineArc;
        [SerializeField] Image launchArc;
        [SerializeField] TMP_Text gearText;
        [SerializeField] GameObject turboGroup;
        [SerializeField] Image turboFill;
        [SerializeField] TMP_Text boostText;
        [SerializeField] GameObject nosGroup;
        [SerializeField] Image nosFill;

        [Header("Centre")]
        [SerializeField] TMP_Text countdownText;
        [SerializeField] TMP_Text messageText;
        [SerializeField] TMP_Text timeBonusText;
        [SerializeField] GameObject wrongWayBanner;

        [Header("Style")]
        [SerializeField] float messageDuration = 2.5f;
        [SerializeField] float lowTimeWarning = 10f;
        [SerializeField] Color normalTimeColor = Color.white;
        [SerializeField] Color lowTimeColor = new Color(1f, 0.3f, 0.25f);

        RaceController race;
        int lastTenths = int.MinValue, lastLapCs = -1, lastSpeed = -1, lastPosition = -1;
        float needleT;
        string lastGear;
        float messageTimer, bonusTimer, countdownHideTimer;

        void Start()
        {
            race = RaceController.Current;
            if (race == null)
            {
                Debug.LogWarning("[HUD] No RaceController in the scene.");
                enabled = false;
                return;
            }

            var hudCanvas = GetComponentInParent<Canvas>();
            if (hudCanvas != null) Standings.AttachTo(hudCanvas.rootCanvas);
            race.StateChanged += OnStateChanged;
            race.CountdownTick += OnCountdownTick;
            race.ScoreChanged += OnScoreChanged;
            race.WrongWayChanged += OnWrongWay;
            race.Message += ShowMessage;
            race.Timer.TimeAdded += OnTimeAdded;
            race.Checkpoints.CheckpointPassed += OnCheckpoint;
            race.Checkpoints.LapCompleted += OnLap;

            if (speedColors == null || speedColors.colorKeys.Length < 2)
            {
                speedColors = new Gradient();
                speedColors.SetKeys(
                    new[] { new GradientColorKey(new Color(0.3f, 0.9f, 1f), 0f), new GradientColorKey(new Color(1f, 0.85f, 0.2f), 0.6f), new GradientColorKey(new Color(1f, 0.25f, 0.2f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            }

            Show(messageText, false);
            Show(timeBonusText, false);
            if (wrongWayBanner != null) wrongWayBanner.SetActive(false);
            if (positionGroup != null) positionGroup.SetActive(false);

            BuildDial();
            // RaceController.Start (later execution order) fills race.Boost, so decide on the first Update
            if (turboGroup != null) turboGroup.SetActive(false);
            if (nosGroup != null) nosGroup.SetActive(false);
            followCam = FindFirstObjectByType<FollowCamera>();
            if (followCam != null) followCam.ViewChanged += OnViewChanged;

            RefreshLap();
            RefreshCheckpoints();
            RefreshBestLap();
            OnScoreChanged(race.TotalScore);
            Set(lapTimeText, TimeFormat.Format(0f));
        }

        FollowCamera followCam;
        void OnViewChanged(string view) => ShowMessage("CAMERA: " + view);

        void OnDestroy()
        {
            if (followCam != null) followCam.ViewChanged -= OnViewChanged;
            if (race == null) return;
            race.StateChanged -= OnStateChanged;
            race.CountdownTick -= OnCountdownTick;
            race.ScoreChanged -= OnScoreChanged;
            race.WrongWayChanged -= OnWrongWay;
            race.Message -= ShowMessage;
            if (race.Timer != null) race.Timer.TimeAdded -= OnTimeAdded;
            if (race.Checkpoints != null)
            {
                race.Checkpoints.CheckpointPassed -= OnCheckpoint;
                race.Checkpoints.LapCompleted -= OnLap;
            }
        }

        bool metersChecked;

        float builtMax, builtRedline;

        void Update()
        {
            if (race.GaugeMaxRpm != builtMax || race.GaugeRedlineRpm != builtRedline) BuildDial();
            if (!metersChecked && race.Boost != null)
            {
                metersChecked = true;
                if (turboGroup != null) turboGroup.SetActive(race.Boost.HasTurbo);
                if (nosGroup != null) nosGroup.SetActive(race.Boost.HasNos);
            }

            // time left
            float remaining = race.Timer.Remaining;
            int tenths = Mathf.CeilToInt(remaining * 10f);
            if (tenths != lastTenths)
            {
                lastTenths = tenths;
                if (timeText != null)
                {
                    timeText.text = TimeFormat.Format(remaining);
                    timeText.color = remaining <= lowTimeWarning ? lowTimeColor : normalTimeColor;
                }
            }

            if (race.PointToPoint && (sprintTimer -= Time.deltaTime) <= 0f) { sprintTimer = 0.25f; RefreshLap(); }

            // current lap time
            float lapTime = race.Checkpoints.CurrentLapTime(race.Player);
            int cs = Mathf.FloorToInt(lapTime * 100f);
            if (cs != lastLapCs)
            {
                lastLapCs = cs;
                Set(lapTimeText, TimeFormat.Format(lapTime));
            }

            // speedometer
            float kmh = race.Player != null ? race.Player.SpeedKmh : 0f;
            int speed = Mathf.RoundToInt(kmh);
            if (speed != lastSpeed)
            {
                lastSpeed = speed;
                Set(speedText, speed.ToString("000"));
                if (speedFill != null)
                {
                    float t = Mathf.Clamp01(kmh / maxSpeedKmh);
                    speedFill.fillAmount = t;
                    speedFill.color = speedColors.Evaluate(t);
                }
            }

            // tachometer
            float max = Mathf.Max(1f, race.GaugeMaxRpm);
            needleT = Mathf.Lerp(needleT, Mathf.Clamp01(race.GaugeRpm / max), 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            if (rpmNeedle != null) rpmNeedle.localEulerAngles = new Vector3(0f, 0f, 135f - 270f * needleT);
            string gear = race.Gear;
            if (gear != lastGear) { lastGear = gear; Set(gearText, gear); }
            if (launchArc != null)
            {
                bool countdown = race.State == RaceState.Countdown;
                bool inBand = needleT >= race.LaunchBandMin && needleT <= race.LaunchBandMax;
                launchArc.enabled = countdown;
                launchArc.color = inBand ? new Color(0.3f, 1f, 0.45f, 1f) : new Color(0.3f, 1f, 0.45f, 0.45f);
            }
            if (nosFill != null && race.Boost != null && race.Boost.HasNos)
            {
                nosFill.fillAmount = race.Boost.NosFraction;
                nosFill.color = race.Boost.NosActive ? new Color(1f, 0.45f, 1f) : new Color(0.75f, 0.3f, 1f, 0.9f);
            }
            if (turboFill != null && race.Boost != null && race.Boost.HasTurbo)
            {
                turboFill.fillAmount = race.Boost.TurboFraction;
                turboFill.color = race.Boost.Boosting ? new Color(0.4f, 0.9f, 1f) : new Color(0.25f, 0.6f, 1f, 0.85f);
                if (boostText != null)
                    boostText.text = $"{race.Boost.BoostBar:+0.00;-0.00;+0.00}<size=60%> bar</size>";
            }

            // race position (only when there are rivals)
            if (race.Checkpoints.RacerCount > 1)
            {
                int pos = race.Checkpoints.GetPosition(race.Player);
                if (pos != lastPosition && pos > 0)
                {
                    lastPosition = pos;
                    if (positionGroup != null) positionGroup.SetActive(true);
                    Set(positionText, $"{pos}<size=45%>{Suffix(pos)}</size><size=40%><color=#BBBBBB> / {race.Checkpoints.RacerCount}</color></size>");
                }
            }

            TickHide(ref messageTimer, messageText);
            TickHide(ref bonusTimer, timeBonusText);
            TickHide(ref countdownHideTimer, countdownText);
        }

        // ---------------- Event handlers ----------------

        void OnStateChanged(RaceState s)
        {
            if (s == RaceState.Countdown) Show(countdownText, true);
        }

        void OnCountdownTick(int n)
        {
            if (countdownText == null) return;
            Show(countdownText, true);
            countdownText.text = n > 0 ? n.ToString() : "GO!";
            Sfx.Play(n > 0 ? "beep" : "go", 0.8f);
            if (n > 0) Rumble.Pulse(0.1f, 0.25f, 0.12f); else Rumble.Pulse(0.55f, 0.6f, 0.45f);
            countdownHideTimer = n > 0 ? 0f : 0.8f;
        }

        void OnScoreChanged(int total) => Set(scoreText, total.ToString("N0"));

        void OnWrongWay(bool wrong)
        {
            if (wrongWayBanner != null) wrongWayBanner.SetActive(wrong);
        }

        void OnTimeAdded(float seconds)
        {
            if (timeBonusText == null) return;
            timeBonusText.text = $"+{seconds:0.#}s";
            Show(timeBonusText, true);
            bonusTimer = 1.2f;
        }

        void OnCheckpoint(Racer r, int index)
        {
            if (r != race.Player) return;
            RefreshCheckpoints();
            Sfx.Play("checkpoint", 0.3f);
        }

        void OnLap(Racer r, int lapsDone, float lapTime)
        {
            if (r != race.Player) return;
            RefreshLap();
            RefreshCheckpoints();
            RefreshBestLap();
            Sfx.Play("lap", 0.8f);
        }

        void ShowMessage(string msg)
        {
            if (messageText == null) return;
            messageText.text = msg;
            Show(messageText, true);
            messageTimer = messageDuration;
        }

        // ---------------- Tachometer dial ----------------

        /// <summary>Generates tick marks and 0..N (x1000 rpm) numbers for this car's rev range.</summary>
        void BuildDial()
        {
            builtMax = race.GaugeMaxRpm;
            builtRedline = race.GaugeRedlineRpm;
            if (dialMarks != null)
                for (int i = dialMarks.childCount - 1; i >= 0; i--) Destroy(dialMarks.GetChild(i).gameObject);
            float max = Mathf.Max(1000f, race.GaugeMaxRpm);
            SetArc(redlineArc, race.GaugeRedlineRpm / max, 1f);
            SetArc(launchArc, race.LaunchBandMin, race.LaunchBandMax);
            if (dialMarks == null) return;

            for (int rpm = 0; rpm <= max + 1f; rpm += 500)
            {
                bool major = rpm % 1000 == 0;
                float t = rpm / max;
                float a = (-135f + 270f * t) * Mathf.Deg2Rad;   // clockwise from 12 o'clock
                Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));

                var tick = new GameObject("Tick", typeof(RectTransform), typeof(Image));
                tick.transform.SetParent(dialMarks, false);
                var trt = (RectTransform)tick.transform;
                trt.sizeDelta = new Vector2(major ? 5f : 3f, major ? 22f : 12f);
                trt.anchoredPosition = dir * (dialRadius - (major ? 13f : 8f));
                trt.localEulerAngles = new Vector3(0f, 0f, -(-135f + 270f * t));
                var img = tick.GetComponent<Image>();
                img.color = rpm >= race.GaugeRedlineRpm ? new Color(1f, 0.3f, 0.25f) : Color.white;
                img.raycastTarget = false;

                if (!major) continue;
                var label = new GameObject("Num", typeof(RectTransform));
                label.transform.SetParent(dialMarks, false);
                var lrt = (RectTransform)label.transform;
                lrt.sizeDelta = new Vector2(50f, 34f);
                lrt.anchoredPosition = dir * (dialRadius - 44f);
                var txt = label.AddComponent<TextMeshProUGUI>();
                txt.text = (rpm / 1000).ToString();
                txt.fontSize = 26f;
                txt.fontStyle = FontStyles.Normal;
                if (gearText != null) txt.font = gearText.font;
                txt.alignment = TextAlignmentOptions.Center;
                txt.color = rpm >= race.GaugeRedlineRpm ? new Color(1f, 0.35f, 0.3f) : Color.white;
                txt.raycastTarget = false;
            }
        }

        /// <summary>Shows the part of a radial-filled ring between gauge fractions t0..t1.</summary>
        static void SetArc(Image img, float t0, float t1)
        {
            if (img == null) return;
            t0 = Mathf.Clamp01(t0); t1 = Mathf.Clamp01(t1);
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Top;
            img.fillClockwise = true;
            img.fillAmount = 270f * Mathf.Max(0f, t1 - t0) / 360f;
            img.rectTransform.localEulerAngles = new Vector3(0f, 0f, -(-135f + 270f * t0));
        }

        // ---------------- Refresh helpers ----------------

        float sprintTimer;

        void RefreshLap()
        {
            if (race.PointToPoint)
            {
                // a sprint has no laps: show the road left to the finish instead
                if (lapText != null && lapText.transform.parent != null)
                {
                    var label = lapText.transform.parent.Find("LapLabel");
                    if (label != null && label.TryGetComponent(out TMP_Text lt)) lt.text = "TO FINISH";
                }
                float km = race.RemainingDistance() / 1000f;
                Set(lapText, $"{km:0.00}<size=55%><color=#BBBBBB> KM</color></size>");
                return;
            }
            int laps = race.Laps;
            int current = Mathf.Min(race.Checkpoints.LapsCompleted(race.Player) + 1, laps);
            Set(lapText, $"{current}<size=55%><color=#BBBBBB> / {laps}</color></size>");
        }

        void RefreshCheckpoints()
        {
            int total = race.Checkpoints.IntermediateCount;
            if (checkpointText == null) return;
            checkpointText.text = $"{race.Checkpoints.PassedThisLap(race.Player)} / {total}";
        }

        void RefreshBestLap()
        {
            float raceBest = race.Checkpoints.BestLap(race.Player);
            float saved = -1f;
            if (race.Level != null && SaveSystem.TryGetRecord(race.Level.trackId, out var rec)) saved = rec.bestLapTime;
            float best = raceBest < 0f ? saved : (saved < 0f ? raceBest : Mathf.Min(raceBest, saved));
            Set(bestLapText, TimeFormat.Format(best));
        }

        static void TickHide(ref float timer, TMP_Text text)
        {
            if (timer <= 0f) return;
            timer -= Time.unscaledDeltaTime;
            if (timer <= 0f) Show(text, false);
        }

        static void Set(TMP_Text t, string s)
        {
            if (t != null) t.text = s;
        }

        static void Show(TMP_Text t, bool on)
        {
            if (t != null) t.gameObject.SetActive(on);
        }

        static string Suffix(int n)
        {
            if (n % 100 >= 11 && n % 100 <= 13) return "TH";
            switch (n % 10)
            {
                case 1: return "ST";
                case 2: return "ND";
                case 3: return "RD";
                default: return "TH";
            }
        }
    }
}
