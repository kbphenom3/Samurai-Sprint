using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Per-track rules. One asset per track lets all three tracks share the same scripts.
    /// Create via Assets > Create > Racing > Level Config.
    /// </summary>
    [CreateAssetMenu(menuName = "Racing/Level Config", fileName = "LevelConfig")]
    public class LevelConfig : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Unique key used for save data and ghost files.")]
        public string trackId = "track1";
        public string displayName = "Track 1";
        [Tooltip("Exact scene name; the scene must be in Build Profiles > Scene List.")]
        public string sceneName = "Track1";

        [Header("Race rules")]
        [Min(1)] public int laps = 2;
        [Tooltip("Point-to-point sprint: always one run, laps can't be changed in Practice.")]
        public bool sprint;
        [Tooltip("Seconds on the clock when the race starts.")]
        [Min(5f)] public float startTime = 45f;
        [Tooltip("Seconds added for each checkpoint passed in order.")]
        [Min(0f)] public float checkpointBonus = 4f;
        [Tooltip("Seconds added for each completed lap (except the last).")]
        [Min(0f)] public float lapBonus = 10f;

        [Header("Scoring")]
        public int basePoints = 1000;
        [Tooltip("Points per second left on the clock at the finish.")]
        public int pointsPerSecondLeft = 20;
    }
}
