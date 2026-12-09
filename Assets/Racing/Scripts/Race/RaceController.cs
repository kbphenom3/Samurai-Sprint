using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    public enum RaceState { Countdown, Racing, Paused, Finished, Failed }

    /// <summary>
    /// One per track scene. Runs the race as a state machine:
    /// Countdown → Racing ⇄ Paused → Finished / Failed, then hands the result to GameManager.
    /// UI scripts listen to its events instead of polling.
    /// </summary>
    [DefaultExecutionOrder(5000)]   // after MVC's own input handling, so the grid throttle sticks
    public class RaceController : MonoBehaviour
    {
        public static RaceController Current { get; private set; }

        [Header("Setup")]
        [SerializeField] LevelConfig level;
        [SerializeField] CheckpointManager checkpoints;
        [Tooltip("The player's Racer. If empty, the Racer with 'Is Player' ticked is used.")]
        [SerializeField] Racer player;
        [Tooltip("Scripts that drive the player car (e.g. the MVC vehicle controller / input). Disabled during the countdown and after the race.")]
        [SerializeField] Behaviour[] playerControlScripts = Array.Empty<Behaviour>();
        [SerializeField] GhostRecorder ghostRecorder;
        [SerializeField] GhostPlayer ghostPlayer;
        [Tooltip("Rivals used in the championship; practice mode can pick 0-3 (the scene holds 3).")]
        [SerializeField] int championshipRivals;
        [Tooltip("Sprint (A to B): CP0 is the finish line rather than the start line.")]
        [SerializeField] bool pointToPoint;
        [Tooltip("Leaving the road (over the edge) ends the race – the touge rule.")]
        [SerializeField] bool fallOffIsLoss;
        [Tooltip("Sideways distance from the centre line that counts as off the road.")]
        [SerializeField] float offRoadDistance = 12f;

        [Header("Rules")]
        [SerializeField] float countdownSeconds = 3f;
        [SerializeField] int pointsPerCheckpoint = 25;
        [SerializeField] int pointsPerLap = 100;
        [Tooltip("Bonus points for finishing 1st, 2nd, 3rd, 4th (only when AI rivals are in the race).")]
        [SerializeField] int[] positionBonus = { 500, 300, 150, 50 };
        [SerializeField] float wrongWayDelay = 1.2f;
        [Tooltip("Real-time seconds to show FINISH / TIME UP before loading Results.")]
        [SerializeField] float resultsDelay = 2.5f;

        [Header("Launch")]
        [Tooltip("Perfect-launch window as a fraction of the gauge's maximum RPM.")]
        [SerializeField, Range(0f, 1f)] float launchBandMin = 0.58f;
        [SerializeField, Range(0f, 1f)] float launchBandMax = 0.72f;
        [SerializeField] float perfectLaunchAccel = 9f;
        [SerializeField] float perfectLaunchSeconds = 1.6f;
        [SerializeField] float perfectLaunchInstant = 4f;

        readonly List<Racer> racers = new List<Racer>();
        readonly List<AIRacer> aiRacers = new List<AIRacer>();

        RaceTimer timer;
        RaceState state = RaceState.Countdown;
        float countdown;
        int lastCountdownShown;
        int raceScore;
        float wrongWayTimer;
        bool wrongWay;
        GhostData bestGhost;
        RigidbodyConstraints savedConstraints;
        bool frozen;
        MvcBridge bridge;
        PerformanceBoost boost;
        float simRpm;
        bool perfectLaunch;
        Vector3 startPos;
        Quaternion startRot;
        WaypointPath roadPath;
        float offRoadTimer;
        string failReason;
        int laps = 1;
        float maxKmh;
        WallAssist wallAssist;
        float limiterCut, goBlend;   // grid rev limiter bounce; needle hand-over to the real engine after GO

        public RaceState State => state;
        public RaceTimer Timer => timer;
        public LevelConfig Level => level;
        public int Laps => laps;
        public bool IsPractice => GameManager.Instance.IsPractice;
        public bool PointToPoint => pointToPoint;

        // ---- read by MusicManager
        /// <summary>Seconds until GO while the lights are counting (0 otherwise / during the flyover).</summary>
        public float CountdownRemaining => state == RaceState.Countdown && !IntroPlaying ? Mathf.Max(0f, countdown) : 0f;
        public int PlayerPosition => checkpoints != null && player != null ? Mathf.Max(1, checkpoints.GetPosition(player)) : 1;
        public int RacerCount => checkpoints != null ? Mathf.Max(1, checkpoints.RacerCount) : 1;
        /// <summary>Last lap of a circuit, or the final 15% of a sprint.</summary>
        public bool FinalStretch
        {
            get
            {
                if (state != RaceState.Racing || player == null) return false;
                if (pointToPoint)
                {
                    if (roadPath == null) roadPath = FindFirstObjectByType<WaypointPath>(FindObjectsInactive.Include);
                    return roadPath != null && RemainingDistance() < roadPath.Length * 0.15f;
                }
                return checkpoints != null && checkpoints.LapsCompleted(player) >= laps - 1;
            }
        }

        /// <summary>Metres of road left to the finish (point-to-point tracks).</summary>
        public float RemainingDistance()
        {
            if (roadPath == null) roadPath = FindFirstObjectByType<WaypointPath>(FindObjectsInactive.Include);
            if (roadPath == null || player == null) return 0f;
            return Mathf.Max(0f, roadPath.Length - roadPath.PlayerDistance(player.transform));
        }
        public Racer Player => player;
        public CheckpointManager Checkpoints => checkpoints;
        public int RaceScore => raceScore;
        public int TotalScore => GameManager.Instance.ChampionshipPoints + raceScore;

        // ---- gauge data (read by the HUD) ----
        public float GaugeRpm { get; private set; }
        public float GaugeMaxRpm { get; private set; } = 8000f;
        public float GaugeRedlineRpm { get; private set; } = 7000f;
        public string Gear => state == RaceState.Countdown ? "N" : bridge != null ? bridge.Gear : "";
        public float LaunchBandMin => launchBandMin;
        public float LaunchBandMax => launchBandMax;
        public PerformanceBoost Boost => boost;
        public bool PerfectLaunch => perfectLaunch;

        public event Action<RaceState> StateChanged;
        /// <summary>3, 2, 1, then 0 for GO.</summary>
        public event Action<int> CountdownTick;
        public event Action<int> ScoreChanged;
        public event Action<bool> WrongWayChanged;
        public event Action<string> Message;

        // ---------------- Lifecycle ----------------

        void Awake()
        {
            Current = this;
            if (checkpoints == null) checkpoints = FindFirstObjectByType<CheckpointManager>();
            var gm = GameManager.Instance;
            laps = level != null ? gm.LapsFor(level) : 1;
            float start = level != null ? level.startTime * laps / Mathf.Max(1, level.laps) : 60f;
            timer = new RaceTimer(start);

            // keep as many rivals as this race needs, before anyone collects the racers
            var allAi = new List<AIRacer>(FindObjectsByType<AIRacer>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            allAi.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int want = gm.RivalsFor(championshipRivals);
            for (int i = 0; i < allAi.Count; i++) allAi[i].gameObject.SetActive(i < want);
            timer.Expired += OnTimeExpired;

            racers.AddRange(FindObjectsByType<Racer>(FindObjectsSortMode.None));
            aiRacers.AddRange(FindObjectsByType<AIRacer>(FindObjectsSortMode.None));
            if (player == null) player = racers.Find(r => r.isPlayer);
            if (player != null) { startPos = player.transform.position; startRot = player.transform.rotation; }
        }

        void Start()
        {
            if (level == null || checkpoints == null || player == null)
            {
                Debug.LogError("[RaceController] Assign a LevelConfig, a CheckpointManager and a player Racer.");
                enabled = false;
                return;
            }

            GameManager.Instance.NotifyLevelLoaded(level);

            checkpoints.CheckpointPassed += OnCheckpointPassed;
            checkpoints.LapCompleted += OnLapCompleted;
            checkpoints.RacerFinished += OnRacerFinished;
            checkpoints.WrongCheckpoint += OnWrongCheckpoint;

            bridge = MvcBridge.For(player.gameObject);
            boost = player.GetComponent<PerformanceBoost>();
            wallAssist = player.GetComponent<WallAssist>();
            if (bridge != null)
            {
                GaugeMaxRpm = Mathf.Ceil(bridge.MaxRpm / 1000f) * 1000f;
                GaugeRedlineRpm = bridge.RedlineRpm;
                simRpm = bridge.IdleRpm;
            }
            else simRpm = 900f;

            if (GameManager.Instance.ReplayMode && ReplayData.Last != null && ReplayData.Last.trackId == level.trackId)
            {
                // playing back the last race instead of racing
                if (ghostPlayer != null) ghostPlayer.gameObject.SetActive(false);
                ReplayDirector.Run(this, racers);
                enabled = false;
                return;
            }

            bestGhost = SaveSystem.LoadGhost(level.trackId);
            if (ghostPlayer != null) ghostPlayer.SetGhost(bestGhost);

            EnterState(RaceState.Countdown);
            if (level != null && RaceIntro.ShouldPlay(level.trackId)) intro = RaceIntro.Play(this);
        }

        RaceIntro intro;
        /// <summary>True while the pre-race flyover plays (countdown and revving wait for it).</summary>
        public bool IntroPlaying => intro != null && !intro.Done;

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (checkpoints != null)
            {
                checkpoints.CheckpointPassed -= OnCheckpointPassed;
                checkpoints.LapCompleted -= OnLapCompleted;
                checkpoints.RacerFinished -= OnRacerFinished;
                checkpoints.WrongCheckpoint -= OnWrongCheckpoint;
            }
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        void Update()
        {
            HoldOnGrid();
            UpdateGauge();

            if (PausePressed())
            {
                if (state == RaceState.Racing) Pause();
                else if (state == RaceState.Paused) Resume();
            }

            switch (state)
            {
                case RaceState.Countdown:
                    if (IntroPlaying) break;   // flyover first, then the lights
                    countdown -= Time.deltaTime;
                    int shown = Mathf.Max(0, Mathf.CeilToInt(countdown));
                    if (shown != lastCountdownShown)
                    {
                        lastCountdownShown = shown;
                        CountdownTick?.Invoke(shown);
                    }
                    if (countdown <= 0f) EnterState(RaceState.Racing);
                    break;

                case RaceState.Racing:
#if UNITY_EDITOR
                    // Editor-only test shortcut: F9 = pass the next checkpoint.
                    if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame)
                        checkpoints.DebugAdvance(player);
#endif
                    if (ResetPressed()) RespawnAtCheckpoint();
                    maxKmh = Mathf.Max(maxKmh, player.SpeedKmh);
                    timer.Tick(Time.deltaTime);
                    if (state == RaceState.Racing) UpdateWrongWay();
                    if (state == RaceState.Racing && fallOffIsLoss) CheckFallOff();
                    break;
            }
        }

        void FixedUpdate()
        {
            HoldOnGrid();
            CoastToStop(true);
        }

        /// <summary>After the flag (or time-up): throttle cut, brakes on, car brought smoothly to a stop.</summary>
        void CoastToStop(bool physicsStep)
        {
            if (state != RaceState.Finished && state != RaceState.Failed) return;
            if (bridge != null) { bridge.SetFuel(0f); bridge.SetBrake(1f); }
            var body = player != null ? player.Body : null;
            if (!physicsStep || body == null || body.isKinematic) return;
            Vector3 v = body.linearVelocity;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            float speed = flat.magnitude;
            if (speed < 0.05f) return;
            float decel = Mathf.Min(speed, 9f * Time.fixedDeltaTime);   // ~0.9 g
            body.AddForce(-flat / speed * decel, ForceMode.VelocityChange);
        }

        /// <summary>
        /// Launch control: on the grid the engine is cut just above the middle of the green band, so
        /// holding the throttle flat keeps the needle bouncing inside the band. Timing is still on
        /// you: be on the throttle at GO (too early off = bog, no throttle = slow start).
        /// </summary>
        float LaunchLimiter()
        {
            float t = GaugeRpm / Mathf.Max(1f, GaugeMaxRpm);
            float cut = Mathf.Lerp(launchBandMin, launchBandMax, 0.75f);
            return t >= cut ? 0f : 1f;
        }
        void LateUpdate()
        {
            HoldOnGrid();
            CoastToStop(false);
        }

        /// <summary>During the countdown: gearbox in neutral, fuel pedal = player's throttle, so the
        /// real engine (sound + RPM) idles and revs under the player's control.</summary>
        void HoldOnGrid()
        {
            if (state != RaceState.Countdown || bridge == null) return;
            float throttle = IntroPlaying ? 0f : MvcBridge.RawThrottle();
            float fuel;
            if (bridge.HasRpm)
            {
                // the real engine (sound) chases the gauge smoothly instead of slamming the limiter
                float err = (simRpm - bridge.Rpm) / Mathf.Max(1f, GaugeMaxRpm);
                fuel = throttle > 0.1f ? Mathf.Clamp01(0.18f + err * 4f) : 0f;
            }
            else fuel = throttle * LaunchLimiter();
            bridge.HoldInNeutral(fuel);
        }

        // ---------------- State machine ----------------

        void EnterState(RaceState next)
        {
            RaceState previous = state;
            state = next;

            switch (next)
            {
                case RaceState.Countdown:
                    Time.timeScale = 1f;
                    countdown = countdownSeconds;
                    lastCountdownShown = -1;
                    Sfx.Play("engine_start", 0.7f);
                    SetPlayerControl(false);
                    FreezePlayer(true);
                    SetAIDriving(false);
                    break;

                case RaceState.Racing:
                    Time.timeScale = 1f;
                    AudioListener.pause = false;
                    if (previous == RaceState.Paused) break;   // resuming, nothing else to start
                    EvaluateLaunch();
                    Dev.Log($"[Race] GO - gauge {GaugeRpm:0} rpm");
                    if (bridge != null) bridge.EngageDrive();
                    FreezePlayer(false);
                    if (boost != null) boost.Active = true;
                    SetPlayerControl(true);
                    SetAIDriving(true);
                    timer.Running = true;
                    checkpoints.BeginRace(racers, laps);
                    if (!TryGetComponent(out ReplayRecorder rec)) rec = gameObject.AddComponent<ReplayRecorder>();
                    rec.Begin(level.trackId, racers);
                    if (ghostRecorder != null) ghostRecorder.BeginLap();
                    if (ghostPlayer != null) ghostPlayer.PlayFromStart();
                    break;

                case RaceState.Paused:
                    Time.timeScale = 0f;
                    AudioListener.pause = true;
                    break;

                case RaceState.Finished:
                case RaceState.Failed:
                    Time.timeScale = 1f;
                    timer.Running = false;
                    if (boost != null) boost.Active = false;
                    SetPlayerControl(false);
                    SetAIDriving(false);
                    checkpoints.StopRace();
                    if (ghostRecorder != null) ghostRecorder.Stop();
                    if (ghostPlayer != null) ghostPlayer.StopPlayback();
                    if (wrongWay) { wrongWay = false; WrongWayChanged?.Invoke(false); }
                    StartCoroutine(EndRaceRoutine(next == RaceState.Finished));
                    break;
            }

            StateChanged?.Invoke(next);
        }

        public void Pause()
        {
            if (state == RaceState.Racing) EnterState(RaceState.Paused);
        }

        public void Resume()
        {
            if (state == RaceState.Paused) EnterState(RaceState.Racing);
        }

        static bool PausePressed()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)) return true;
            var pad = Gamepad.current;
            return pad != null && pad.startButton.wasPressedThisFrame;
        }

        // ---------------- Gauge & launch ----------------

        /// <summary>
        /// Gauge RPM: MVC's engine RPM, combined during the countdown with a simulated rev
        /// (throttle revs it up, releasing lets it fall) so the launch is a skill on any car setup.
        /// </summary>
        void UpdateGauge()
        {
            // MVC finishes fitting the car's engine (rev range) after our Start, so keep the dial in sync
            if (bridge != null && state == RaceState.Countdown)
            {
                GaugeMaxRpm = Mathf.Ceil(bridge.MaxRpm / 1000f) * 1000f;
                GaugeRedlineRpm = bridge.RedlineRpm;
            }
            // The grid rev is our own model so it behaves the same on every car and upgrade:
            // throttle revs it up to a soft limiter just above the middle of the green band, where it
            // bounces in a clean rhythm (cut, dip ~400 rpm, climb back); off the throttle it falls.
            float throttle = IntroPlaying ? 0f : MvcBridge.RawThrottle();
            float idle = bridge != null ? bridge.IdleRpm : 900f;
            float limiter = GaugeMaxRpm * Mathf.Lerp(launchBandMin, launchBandMax, 0.75f);
            float dt = Time.unscaledDeltaTime;
            if (state == RaceState.Countdown)
            {
                limiterCut -= dt;
                if (limiterCut > 0f) simRpm -= GaugeMaxRpm * 0.75f * dt;                 // fuel cut: needle dips
                else if (throttle > 0.1f)
                {
                    simRpm = Mathf.MoveTowards(simRpm, limiter, GaugeMaxRpm * 0.9f * throttle * dt);
                    if (simRpm >= limiter - 1f) limiterCut = 0.07f;                       // hit the limiter
                }
                else simRpm = Mathf.MoveTowards(simRpm, idle, GaugeMaxRpm * 0.55f * dt);
                simRpm = Mathf.Max(idle, simRpm);
                GaugeRpm = simRpm;
                goBlend = 0f;
                return;
            }

            // after GO: hand the needle over to the real engine over a short blend (no jump)
            float engine = bridge != null && bridge.HasRpm ? bridge.Rpm : simRpm;
            goBlend = Mathf.MoveTowards(goBlend, 1f, dt / 0.5f);
            GaugeRpm = Mathf.Lerp(simRpm, engine, goBlend);
        }

        void EvaluateLaunch()
        {
            float t = GaugeRpm / Mathf.Max(1f, GaugeMaxRpm);
            perfectLaunch = false;
            if (t >= launchBandMin && t <= launchBandMax)
            {
                perfectLaunch = true;
                if (boost != null) boost.Launch(perfectLaunchAccel, perfectLaunchSeconds, perfectLaunchInstant);
                Sfx.Play("perfect");
                Rumble.Pulse(0.3f, 0.7f, 0.4f);
                AddScore(150);
                Message?.Invoke("PERFECT LAUNCH!  +150");
            }
            else if (t > launchBandMax + 0.1f)
            {
                Message?.Invoke("Too many revs - wheelspin!");
            }
            else if (t >= launchBandMin - 0.15f)
            {
                if (boost != null) boost.Launch(perfectLaunchAccel * 0.5f, 0.6f, 1f);
                Message?.Invoke("Good start");
            }
        }

        static bool ResetPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.rKey.wasPressedThisFrame) return true;
            var pad = Gamepad.current;
            return pad != null && pad.buttonNorth.wasPressedThisFrame;
        }

        /// <summary>Puts the player back on the track at the last checkpoint, facing forward, stopped.</summary>
        public void RespawnAtCheckpoint()
        {
            Transform cp = checkpoints.LastCheckpoint(player);
            var body = player.Body;
            if (cp == null || body == null) return;

            Vector3 pos = cp.position + cp.forward * 4f + Vector3.up * 0.8f;
            Quaternion rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(cp.forward, Vector3.up).normalized, Vector3.up);
            if (pointToPoint && cp.name.StartsWith("CP0"))   // sprint: nothing passed yet, so back to the start grid
            {
                pos = startPos + Vector3.up * 0.3f;
                rot = startRot;
            }
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = pos;
            body.rotation = rot;
            player.transform.SetPositionAndRotation(pos, rot);
            Message?.Invoke("Back on track!");
        }

        // ---------------- Race events ----------------

        void OnCheckpointPassed(Racer r, int index)
        {
            if (r != player) return;
            timer.Add(level.checkpointBonus);
            AddScore(pointsPerCheckpoint);
        }

        void OnLapCompleted(Racer r, int lapsDone, float lapTime)
        {
            if (r != player) return;
            AddScore(pointsPerLap);
            if (boost != null) boost.RefillNos(0.35f);

            bool moreLaps = lapsDone < laps;
            if (moreLaps) timer.Add(level.lapBonus);

            string msg = $"Lap {lapsDone}: {TimeFormat.Format(lapTime)}";

            if (ghostRecorder != null)
            {
                GhostData lap = ghostRecorder.EndLap(level.trackId, lapTime);
                if (bestGhost == null || lapTime < bestGhost.lapTime)
                {
                    bestGhost = lap;
                    SaveSystem.SaveGhost(lap);
                    msg += "  NEW BEST LAP!";
                }
                if (moreLaps) ghostRecorder.BeginLap();
            }

            if (ghostPlayer != null)
            {
                ghostPlayer.SetGhost(bestGhost);
                if (moreLaps) ghostPlayer.PlayFromStart();
            }

            Message?.Invoke(msg);
        }

        void OnRacerFinished(Racer r)
        {
            if (r == player && state == RaceState.Racing) EnterState(RaceState.Finished);
        }

        void OnWrongCheckpoint(Racer r, int expected)
        {
            if (r == player) Message?.Invoke("Missed a checkpoint! Go back.");
        }

        /// <summary>Touge rule: over the edge (too far from the road, or well below it) = race over.</summary>
        void CheckFallOff()
        {
            if (roadPath == null) roadPath = FindFirstObjectByType<WaypointPath>(FindObjectsInactive.Include);
            if (roadPath == null || player.Body == null) return;
            Vector3 p = player.Body.position;
            Vector3 near = roadPath.GetPoint(roadPath.ClosestDistance(p));
            float side = new Vector2(p.x - near.x, p.z - near.z).magnitude;
            bool off = side > offRoadDistance || p.y < near.y - 4f;
            offRoadTimer = off ? offRoadTimer + Time.deltaTime : 0f;
            if (offRoadTimer > 0.6f)
            {
                failReason = "OFF THE MOUNTAIN!";
                Sfx.Play("fail", 0.9f);
                EnterState(RaceState.Failed);
            }
        }

        void OnTimeExpired()
        {
            if (state == RaceState.Racing) EnterState(RaceState.Failed);
        }

        void AddScore(int amount)
        {
            if (amount == 0) return;
            raceScore += amount;
            ScoreChanged?.Invoke(TotalScore);
        }

        void UpdateWrongWay()
        {
            if (player.Body == null) return;
            Transform next = checkpoints.NextCheckpoint(player);
            if (next == null) return;

            Vector3 velocity = player.Body.linearVelocity;
            velocity.y = 0f;
            bool backwards = false;
            if (velocity.sqrMagnitude > 4f)   // moving faster than 2 m/s
            {
                // Compare against the road's own direction where the car is, not the straight line
                // to the next checkpoint: on a hairpin that line points back the way you came.
                if (roadPath == null) roadPath = FindFirstObjectByType<WaypointPath>(FindObjectsInactive.Include);
                Vector3 ahead;
                if (roadPath != null)
                    ahead = roadPath.GetDirection(roadPath.ClosestDistance(player.Body.position));
                else
                    ahead = next.position - player.transform.position;
                ahead.y = 0f;
                backwards = Vector3.Dot(velocity.normalized, ahead.normalized) < -0.5f;
            }

            wrongWayTimer = backwards ? wrongWayTimer + Time.deltaTime : 0f;
            bool isWrong = wrongWayTimer > wrongWayDelay;
            if (isWrong != wrongWay)
            {
                wrongWay = isWrong;
                WrongWayChanged?.Invoke(isWrong);
            }
        }

        // ---------------- End of race ----------------

        IEnumerator EndRaceRoutine(bool finished)
        {
            int position = checkpoints.GetPosition(player);
            int total = racers.Count;
            int checkpointPoints = raceScore;
            int timeBonus = finished ? Mathf.RoundToInt(timer.Remaining * level.pointsPerSecondLeft) : 0;
            int posBonus = finished && total > 1 && position >= 1 && position <= positionBonus.Length
                ? positionBonus[position - 1] : 0;
            int basePts = finished ? level.basePoints : 0;
            int points = checkpointPoints + basePts + timeBonus + posBonus;

            AddScore(points - raceScore);

            float bestLap = checkpoints.BestLap(player);
            // practice: lap times always count; race time and score only over the championship distance
            bool standard = !IsPractice || laps == level.laps;
            RecordFlags records = SaveSystem.SubmitRace(level.trackId, timer.Elapsed, bestLap, (finished && standard) ? points : 0, finished && standard);
            // wins against rivals: best time per rival skill level (the records board shows each)
            if (finished && standard && total > 1 && position == 1)
                SaveSystem.SubmitWinTime(level.trackId, SaveSystem.Settings.aiDifficulty, timer.Elapsed);

            var result = new RaceResult
            {
                trackId = level.trackId,
                trackName = level.displayName,
                finished = finished,
                raceTime = timer.Elapsed,
                bestLap = bestLap,
                position = position,
                totalRacers = total,
                checkpointPoints = checkpointPoints,
                timeBonus = timeBonus,
                positionBonus = posBonus,
                points = points,
                perfectLaunch = perfectLaunch,
                topSpeedKmh = maxKmh,
                failReason = failReason ?? "",
                wallHits = wallAssist != null ? wallAssist.Hits : 0,
                records = records
            };

            Message?.Invoke(finished ? "FINISH!" : failReason ?? "TIME UP!");
            yield return new WaitForSecondsRealtime(resultsDelay);
            if (total > 1) result.standings = Standings.Build(this, true);   // after the delay: rivals had time to cross too
            GameManager.Instance.ReportRaceResult(result);
        }

        // ---------------- Helpers ----------------

        void SetPlayerControl(bool on)
        {
            foreach (var b in playerControlScripts)
                if (b != null) b.enabled = on;
        }

        void SetAIDriving(bool on)
        {
            foreach (var ai in aiRacers)
                if (ai != null) ai.SetDriving(on);
        }

        void FreezePlayer(bool freeze)
        {
            var body = player != null ? player.Body : null;
            if (body == null || frozen == freeze) return;
            if (freeze)
            {
                savedConstraints = body.constraints;
                body.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ |
                                   RigidbodyConstraints.FreezeRotation;
            }
            else
            {
                body.constraints = savedConstraints;
            }
            frozen = freeze;
        }
    }
}
