using System;
using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Tracks every racer's lap and checkpoint progress, enforces checkpoint order,
    /// and keeps a live race ranking.
    ///
    /// Setup: Checkpoint objects as children, in driving order. Child 0 is the start/finish line.
    /// Cars start on the grid just PAST child 0, so the first lap ends when they cross it again.
    /// </summary>
    public class CheckpointManager : MonoBehaviour
    {
        [Tooltip("Leave empty to use the Checkpoint children in hierarchy order.")]
        [SerializeField] List<Checkpoint> checkpoints = new List<Checkpoint>();
        [Tooltip("Seconds between ranking re-sorts.")]
        [SerializeField] float rankingInterval = 0.2f;

        class Progress
        {
            public Racer racer;
            public int lapsDone;
            public int nextIndex;
            public int passedThisLap;
            public float lapStart;
            public float bestLap = -1f;
            public bool finished;
            public int finishOrder;
            public float sortValue;
            public AIRacer ai;
            public float roadDist;
            public bool roadKnown;
            public float finishTime = -1f;
        }

        float raceStart;

        WaypointPath road;
        float[] cpRoad;   // each checkpoint's distance along the road

        readonly Dictionary<Racer, Progress> progress = new Dictionary<Racer, Progress>();
        readonly List<Progress> ranking = new List<Progress>();
        int laps = 1;
        int finishCount;
        bool active;
        float rankTimer;

        /// <summary>(racer, checkpoint index) — a correct, in-order checkpoint (not the finish line).</summary>
        public event Action<Racer, int> CheckpointPassed;
        /// <summary>(racer, laps completed, lap time)</summary>
        public event Action<Racer, int, float> LapCompleted;
        public event Action<Racer> RacerFinished;
        /// <summary>(racer, expected index) — hit a checkpoint out of order.</summary>
        public event Action<Racer, int> WrongCheckpoint;

        public int Count => checkpoints.Count;
        /// <summary>Checkpoints per lap, not counting the finish line.</summary>
        public int IntermediateCount => Mathf.Max(0, checkpoints.Count - 1);
        public int Laps => laps;
        public int RacerCount => ranking.Count;

        void Awake()
        {
            if (checkpoints.Count == 0) GetComponentsInChildren(checkpoints);
            checkpoints.RemoveAll(c => c == null);
            for (int i = 0; i < checkpoints.Count; i++) checkpoints[i].Init(this, i);
            if (checkpoints.Count == 0) Debug.LogError("[CheckpointManager] No checkpoints found.");
        }

        public void BeginRace(IEnumerable<Racer> racers, int lapCount)
        {
            laps = Mathf.Max(1, lapCount);
            progress.Clear();
            ranking.Clear();
            finishCount = 0;

            foreach (var r in racers)
            {
                if (r == null || progress.ContainsKey(r)) continue;
                var p = new Progress { racer = r, nextIndex = FirstIndexOfLap(), lapStart = Time.time, ai = r.GetComponent<AIRacer>() };
                progress[r] = p;
                ranking.Add(p);
            }
            raceStart = Time.time;
            road = FindFirstObjectByType<WaypointPath>(FindObjectsInactive.Include);
            cpRoad = null;
            if (road != null && road.Length > 1f)
            {
                cpRoad = new float[checkpoints.Count];
                for (int i = 0; i < checkpoints.Count; i++) cpRoad[i] = road.ClosestDistance(checkpoints[i].transform.position);
            }
            active = true;
            UpdateRanking();
        }

        public void StopRace() => active = false;

        int FirstIndexOfLap() => checkpoints.Count > 1 ? 1 : 0;

        internal void OnCheckpointHit(Racer racer, Checkpoint cp)
        {
            if (!active || !progress.TryGetValue(racer, out var p) || p.finished) return;

            if (cp.Index == p.nextIndex)
            {
                if (cp.Index == 0)
                    CompleteLap(p);
                else
                {
                    p.passedThisLap++;
                    p.nextIndex = (cp.Index + 1) % checkpoints.Count;
                    CheckpointPassed?.Invoke(racer, cp.Index);
                }
            }
            else
            {
                // Re-touching the checkpoint you just passed is fine; anything else is out of order.
                int previous = (p.nextIndex - 1 + checkpoints.Count) % checkpoints.Count;
                if (cp.Index != previous) WrongCheckpoint?.Invoke(racer, p.nextIndex);
            }
        }

        void CompleteLap(Progress p)
        {
            float lapTime = Time.time - p.lapStart;
            p.lapStart = Time.time;
            p.lapsDone++;
            p.passedThisLap = 0;
            p.nextIndex = FirstIndexOfLap();
            if (p.bestLap < 0f || lapTime < p.bestLap) p.bestLap = lapTime;

            LapCompleted?.Invoke(p.racer, p.lapsDone, lapTime);

            if (p.lapsDone >= laps)
            {
                p.finished = true;
                p.finishOrder = ++finishCount;
                p.finishTime = Time.time - raceStart;
                UpdateRanking();
                RacerFinished?.Invoke(p.racer);
            }
        }

        void Update()
        {
            if (!active) return;
            rankTimer -= Time.deltaTime;
            if (rankTimer <= 0f)
            {
                rankTimer = rankingInterval;
                UpdateRanking();
            }
        }

        // ---------------- Ranking ----------------

        /// <summary>
        /// Continuous progress: whole checkpoints done + fraction of the way to the next one.
        /// </summary>
        float ProgressValue(Progress p)
        {
            int n = checkpoints.Count;
            if (n == 0) return 0f;
            if (cpRoad != null)
            {
                // along the road (not straight-line), so hairpins rank correctly
                float d;
                if (p.ai != null) d = p.ai.PathDistance;
                else if (p.racer.isPlayer) d = road.PlayerDistance(p.racer.transform);
                else d = p.roadKnown ? road.ClosestDistanceNear(p.racer.transform.position, p.roadDist) : road.ClosestDistance(p.racer.transform.position);
                p.roadDist = d; p.roadKnown = true;
                float a = cpRoad[(p.nextIndex - 1 + n) % n], b = cpRoad[p.nextIndex];
                if (!road.Loop && a > b) a = 0f;   // sprint: the first stretch starts at the start of the road, not at the finish gate
                float seg = Forward(a, b), along = Forward(a, d);
                if (road.Loop && along > seg + (road.Length - seg) * 0.5f) along = 0f;   // just behind the last checkpoint
                float f = seg > 0.5f ? Mathf.Clamp01(along / seg) : 0f;
                return p.lapsDone * n + p.passedThisLap + f;
            }
            Vector3 next = checkpoints[p.nextIndex].transform.position;
            Vector3 prev = checkpoints[(p.nextIndex - 1 + n) % n].transform.position;
            float segment = Vector3.Distance(prev, next);
            float toNext = Vector3.Distance(p.racer.transform.position, next);
            float fraction = segment > 0.01f ? 1f - Mathf.Clamp01(toNext / segment) : 0f;
            return p.lapsDone * n + p.passedThisLap + fraction;
        }

        float Forward(float from, float to) => road.Loop ? Mathf.Repeat(to - from, road.Length) : to - from;

        static int CompareProgress(Progress a, Progress b)
        {
            if (a.finished || b.finished)
            {
                if (a.finished && b.finished) return a.finishOrder.CompareTo(b.finishOrder);
                return a.finished ? -1 : 1;
            }
            return b.sortValue.CompareTo(a.sortValue);   // higher progress first
        }

        void UpdateRanking()
        {
            for (int i = 0; i < ranking.Count; i++)
                if (!ranking[i].finished) ranking[i].sortValue = ProgressValue(ranking[i]);
            ranking.Sort(CompareProgress);
        }

        // ---------------- Queries ----------------

        public int GetPosition(Racer racer)
        {
            for (int i = 0; i < ranking.Count; i++)
                if (ranking[i].racer == racer) return i + 1;
            return 0;
        }

        /// <summary>The racers in race order (finished ones first, by finishing order).</summary>
        public IEnumerable<Racer> Ranking { get { for (int i = 0; i < ranking.Count; i++) yield return ranking[i].racer; } }

        /// <summary>Race time at which the racer finished, or -1.</summary>
        public float FinishTime(Racer r) => progress.TryGetValue(r, out var p) && p.finished ? p.finishTime : -1f;

        /// <summary>Metres covered along the road since the start (laps included), for gaps between racers.</summary>
        public float RoadMeters(Racer r)
        {
            if (!progress.TryGetValue(r, out var p)) return 0f;
            if (road == null || cpRoad == null) return p.sortValue * 100f;
            float d = p.roadKnown ? p.roadDist : road.ClosestDistance(r.transform.position);
            if (!road.Loop) return d;
            float line = cpRoad[0];
            float into = Mathf.Repeat(d - line, road.Length);
            if (into > road.Length * 0.75f && p.passedThisLap == 0) into -= road.Length;   // just short of the line
            return p.lapsDone * road.Length + into;
        }

        public int LapsCompleted(Racer r) => progress.TryGetValue(r, out var p) ? p.lapsDone : 0;
        public int PassedThisLap(Racer r) => progress.TryGetValue(r, out var p) ? p.passedThisLap : 0;
        public float BestLap(Racer r) => progress.TryGetValue(r, out var p) ? p.bestLap : -1f;
        public bool HasFinished(Racer r) => progress.TryGetValue(r, out var p) && p.finished;

        /// <summary>Editor testing helper: counts the racer's next checkpoint as passed.</summary>
        public void DebugAdvance(Racer r)
        {
            if (progress.TryGetValue(r, out var p) && checkpoints.Count > 0)
                OnCheckpointHit(r, checkpoints[p.nextIndex]);
        }

        public float CurrentLapTime(Racer r) =>
            active && progress.TryGetValue(r, out var p) && !p.finished ? Time.time - p.lapStart : 0f;

        /// <summary>The last checkpoint this racer passed (used to respawn there).</summary>
        public Transform LastCheckpoint(Racer r)
        {
            if (!progress.TryGetValue(r, out var p) || checkpoints.Count == 0) return null;
            return checkpoints[(p.nextIndex - 1 + checkpoints.Count) % checkpoints.Count].transform;
        }

        public Transform NextCheckpoint(Racer r)
        {
            if (!progress.TryGetValue(r, out var p) || checkpoints.Count == 0) return null;
            return checkpoints[p.nextIndex].transform;
        }

        void OnDrawGizmos()
        {
            var list = new List<Checkpoint>();
            GetComponentsInChildren(list);
            Gizmos.color = Color.cyan;
            for (int i = 0; i < list.Count; i++)
                Gizmos.DrawLine(list[i].transform.position + Vector3.up,
                                list[(i + 1) % list.Count].transform.position + Vector3.up);
        }
    }
}
