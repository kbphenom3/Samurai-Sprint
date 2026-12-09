using UnityEngine;

namespace Racing
{
    /// <summary>
    /// The numbers behind every upgrade stage (shared by PerformanceBoost / HandlingAssist and the
    /// garage), plus the "what does the next stage do" line the garage shows for the picked car.
    /// </summary>
    public static class UpgradeEffects
    {
        public const float AccelPerEngineStage = 1.4f;     // m/s²
        public const float Stage4EngineBonus = 1.2f;
        public const float TopKmhPerStage = 18f;
        public static readonly float[] TurboBar = { 0f, 0.55f, 0.85f, 1.2f, 1.6f };
        public static readonly float[] ShiftTime = { 1f, 0.75f, 0.55f, 0.4f, 0.2f };
        public static readonly float[] LateralGrip = { 2.4f, 3.1f, 3.8f, 4.6f, 5.8f };
        public static readonly float[] Downforce = { 1.5f, 2.2f, 2.9f, 3.6f, 4.6f };
        public static readonly float[] NosSeconds = { 0f, 2.5f, 3.5f, 4.5f, 6.5f };
        public static readonly float[] NosAccel = { 0f, 6f, 7.5f, 9f, 11.5f };
        public static readonly float[] BrakeDecel = { 0f, 3f, 5f, 7.5f, 10.5f };

        public static float EngineAccel(int lv) => lv * AccelPerEngineStage + (lv >= Upgrades.MaxLevel ? Stage4EngineBonus : 0f);

        /// <summary>The value a part gives at a stage, for car <paramref name="car"/> (CarCatalog index).</summary>
        public static string Value(Part p, int lv, int car)
        {
            lv = Mathf.Clamp(lv, 0, Upgrades.MaxLevel);
            switch (p)
            {
                case Part.Engine: return $"+{EngineAccel(lv):0.0} m/s²";
                case Part.TopSpeed: return $"{CarCatalog.TopKmh[car] + lv * TopKmhPerStage:0} km/h";
                case Part.Turbo: return lv == 0 ? "no turbo" : $"{TurboBar[lv]:0.00} bar";
                case Part.Transmission: return $"{ShiftTime[lv] * 100f:0}% shift time";
                case Part.Tires: return $"{LateralGrip[lv] / LateralGrip[0] * CarCatalog.Handling[car] * 100f:0}% grip";
                case Part.Suspension: return $"{Downforce[lv]:0.0} m/s² downforce";
                case Part.Nos: return lv == 0 ? "no NOS" : $"{NosSeconds[lv]:0.0} s, +{NosAccel[lv]:0.0} m/s²";
                default: return $"+{BrakeDecel[lv]:0.0} m/s² braking";
            }
        }

        /// <summary>"now → next" line for the garage row (just "now" at the last stage).</summary>
        public static string Line(Part p, int equipped, int car)
        {
            string now = Value(p, equipped, car);
            if (equipped >= Upgrades.MaxLevel) return $"<color=#FFD54A>{now}</color>";
            return $"{now}  <color=#8C8CA8>></color>  <color=#7CFF9A>{Value(p, equipped + 1, car)}</color>";
        }
    }
}
