using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Rival skill levels. A harder rival is a better driver, not a faster car: it uses more of the
    /// available grip in corners, brakes later, reacts sooner, makes fewer mistakes and races
    /// smarter (defends, times its nitrous). Top speed only changes a little.
    /// </summary>
    public struct AIDifficulty
    {
        public string name;
        public float topSpeed;        // m/s on a straight before personality
        public float accel;           // m/s²
        public float brakeDecel;      // m/s² it plans its braking with
        public float gripUse;         // share of the grip limit used in corners (0.7 .. 0.98)
        public float reaction;        // seconds between lane re-plans
        public float mistakeChance;   // chance per corner of running wide / lifting
        public float tactics;         // 0..1: how much it defends and uses nitrous well
        public float creditMultiplier; // credits for a win at this level
        public float gripMu;          // tyre grip it has (the player's tyres improve with upgrades too)
        public float lineSkill;       // 0..1: takes a proper racing line (wide entry, clipped apex)
        public float matchPlayer;     // 0..1: how far its car is tuned up to match the player's build
        public float slipstream;      // extra top speed while drafting close behind the player

        public static readonly AIDifficulty[] Levels =
        {
            new AIDifficulty { name = "EASY", creditMultiplier = 0.75f,   topSpeed = 36f, accel = 7.5f,  brakeDecel = 6.5f, gripUse = 0.70f, reaction = 0.45f, mistakeChance = 0.22f, tactics = 0.0f,  gripMu = 1.20f, lineSkill = 0.0f,  matchPlayer = 0.0f,  slipstream = 0.00f },
            new AIDifficulty { name = "NORMAL", creditMultiplier = 1.0f, topSpeed = 41f, accel = 9f,    brakeDecel = 7.5f, gripUse = 0.82f, reaction = 0.28f, mistakeChance = 0.10f, tactics = 0.4f,  gripMu = 1.30f, lineSkill = 0.35f, matchPlayer = 0.35f, slipstream = 0.03f },
            new AIDifficulty { name = "HARD", creditMultiplier = 1.4f,   topSpeed = 45f, accel = 10.5f, brakeDecel = 9.0f, gripUse = 0.94f, reaction = 0.12f, mistakeChance = 0.03f, tactics = 0.8f,  gripMu = 1.45f, lineSkill = 0.75f, matchPlayer = 0.80f, slipstream = 0.06f },
            new AIDifficulty { name = "EXPERT", creditMultiplier = 1.85f, topSpeed = 48f, accel = 12f,  brakeDecel = 10.5f, gripUse = 0.99f, reaction = 0.06f, mistakeChance = 0.005f, tactics = 1.0f, gripMu = 1.62f, lineSkill = 1.0f, matchPlayer = 1.0f,  slipstream = 0.08f },
        };

        public static int Count => Levels.Length;

        /// <summary>
        /// The player's car as built (catalog + equipped upgrades), so harder rivals can bring a car that
        /// keeps up: top speed in m/s, extra acceleration in m/s² and a 0..1 tyre level.
        /// </summary>
        public static void PlayerBuild(out float topMs, out float extraAccel, out float tyres01)
        {
            int car = Mathf.Max(0, CarCatalog.CurrentIndex);
            topMs = (CarCatalog.TopKmh[car] + Upgrades.Level(Part.TopSpeed) * UpgradeEffects.TopKmhPerStage) / 3.6f;
            extraAccel = UpgradeEffects.EngineAccel(Upgrades.Level(Part.Engine)) + UpgradeEffects.TurboBar[Upgrades.Level(Part.Turbo)] * 1.5f;
            tyres01 = (Upgrades.Level(Part.Tires) + Upgrades.Level(Part.Suspension)) / (2f * Upgrades.MaxLevel);
        }
        public static AIDifficulty Get(int i) => Levels[Mathf.Clamp(i, 0, Levels.Length - 1)];
        public static AIDifficulty Current => Get(SaveSystem.Settings != null ? SaveSystem.Settings.aiDifficulty : 1);

        public static readonly string[] CatchUpNames = { "OFF", "SUBTLE", "MODERATE", "STRONG" };
        static readonly float[] CatchUpStrength = { 0f, 0.05f, 0.12f, 0.30f };

        /// <summary>
        /// Speed multiplier for a rival from its gap to the player (metres along the route, positive =
        /// rival is behind). Helps a trailing rival more than it holds back a leading one, and fades
        /// out over the last 15% of the race so the finish is decided by driving.
        /// </summary>
        public static float CatchUp(float gapBehind, float raceProgress01)
        {
            int i = SaveSystem.Settings != null ? Mathf.Clamp(SaveSystem.Settings.catchUp, 0, CatchUpStrength.Length - 1) : 2;
            float strength = CatchUpStrength[i];
            if (strength <= 0f) return 1f;
            float fade = Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(0.85f, 1f, raceProgress01));
            return 1f + Mathf.Clamp(gapBehind / 300f, -0.65f, 1f) * strength * fade;
        }
    }

    /// <summary>A rival's driving personality, layered on top of the difficulty level.</summary>
    public struct DriverProfile
    {
        public string name;
        public string style;
        public float pace;         // top-speed multiplier
        public float cornering;    // multiplier on grip use
        public float braking;      // multiplier on braking decel (later braking)
        public float aggression;   // 0..1 – blocks a car closing from behind
        public float nitrous;      // 0..1 – how much nitrous it carries and how keen it is to use it
        public float consistency;  // 0..1 – lowers its mistake chance

        public static readonly DriverProfile[] Roster =
        {
            new DriverProfile { name = "KAGE",   style = "The Technician",  pace = 0.98f, cornering = 1.04f, braking = 1.06f, aggression = 0.2f, nitrous = 0.5f, consistency = 0.95f },
            new DriverProfile { name = "RAIDEN", style = "The Aggressor",   pace = 1.00f, cornering = 0.98f, braking = 1.08f, aggression = 0.9f, nitrous = 0.6f, consistency = 0.6f },
            new DriverProfile { name = "HAYATE", style = "The Speed Demon", pace = 1.04f, cornering = 0.95f, braking = 0.97f, aggression = 0.4f, nitrous = 1.0f, consistency = 0.7f },
        };

        /// <summary>The touge boss: adaptable, rarely makes mistakes, defends, saves nitrous for when it counts.</summary>
        public static readonly DriverProfile Veteran =
            new DriverProfile { name = "ONI", style = "The Veteran", pace = 1.02f, cornering = 1.03f, braking = 1.04f, aggression = 0.75f, nitrous = 0.8f, consistency = 0.97f };
    }
}
