using UnityEngine;

namespace Racing
{
    /// <summary>
    /// The cars you can drive: one shared tuned chassis wearing different bodies (the Samurai, the
    /// only one the paint shop can repaint, or an MVC Getting Started car's shell), each with its
    /// own top speed, power, handling, weight and drivetrain applied on top of the chassis.
    /// Upgrades are bought per car (Upgrades); stage-4 unlocks are career-wide.
    /// </summary>
    public static class CarCatalog
    {
        public static readonly string[] Ids = { "samurai", "supra", "m3gtr", "lfa", "golf", "taycan", "sti" };
        public static readonly string[] Names = { "SAMURAI", "SUPRA MK4 '93", "M3 GTR E46", "LEXUS LFA", "GOLF GTI MK7", "TAYCAN TURBO S", "IMPREZA STI (POLICE)" };
        public static readonly string[] Blurbs =
        {
            "Your custom build. The only body the paint shop can touch.",
            "'90s JDM legend. Factory finish.",
            "Endurance-racing GT in full race livery.",
            "V10 supercar lines. Factory finish.",
            "Hot hatch with attitude. Factory finish.",
            "Electric super-saloon. Factory finish.",
            "Rally icon in police colours.",
        };

        // ---- per-car attributes (stock, before upgrades) --------------------------------------
        /// <summary>Stock top speed in km/h (each TOP SPEED stage adds UpgradeEffects.TopKmhPerStage).</summary>
        public static readonly float[] TopKmh = { 245f, 250f, 265f, 290f, 225f, 260f, 240f };
        /// <summary>Engine output on top of the shared chassis, m/s² (negative = weaker).</summary>
        public static readonly float[] Power = { 0f, 0.4f, 0.7f, 1.3f, -0.9f, 1.4f, 0.2f };
        /// <summary>Cornering grip and stability multiplier.</summary>
        public static readonly float[] Handling = { 1.00f, 0.95f, 1.14f, 1.00f, 1.06f, 0.92f, 1.08f };
        /// <summary>Kerb weight in kg (as shown); the physics uses it relative to the 1,510 kg chassis.</summary>
        public static readonly float[] WeightKg = { 1450f, 1510f, 1250f, 1480f, 1350f, 2295f, 1410f };
        public static readonly string[] Drive = { "RWD", "RWD", "RWD", "RWD", "FWD", "AWD", "AWD" };

        /// <summary>The chassis' real mass for a car: its weight, softened so the suspension still copes.</summary>
        public static float PhysicsMass(int i) => 1510f * Mathf.Clamp(Mathf.Pow(WeightKg[i] / 1510f, 0.6f), 0.88f, 1.22f);

        /// <summary>0-10 ratings for the garage card.</summary>
        public static float AccelRating(int i)
        {
            float a = 5f + Power[i] * 1.6f - (WeightKg[i] - 1450f) / 300f + (Drive[i] == "AWD" ? 0.6f : 0f);
            return Mathf.Clamp(a, 1f, 10f);
        }
        public static float HandlingRating(int i)
        {
            float h = 5f + (Handling[i] - 1f) * 15f - (WeightKg[i] - 1450f) / 900f + (Drive[i] == "AWD" ? 0.4f : Drive[i] == "FWD" ? -0.2f : 0f);
            return Mathf.Clamp(h, 1f, 10f);
        }
        public static float TopRating(int i) => Mathf.Clamp((TopKmh[i] - 200f) / 10f, 1f, 10f);

        public static int CurrentIndex => IndexOf(Current);

        public static int Count => Ids.Length;

        public static int IndexOf(string id)
        {
            for (int i = 0; i < Ids.Length; i++) if (Ids[i] == id) return i;
            return 0;
        }

        public static string Current
        {
            get
            {
                string id = SaveSystem.Data != null ? SaveSystem.Data.carId : null;
                return string.IsNullOrEmpty(id) ? Ids[0] : Ids[IndexOf(id)];
            }
        }

        public static bool Paintable(string id) => id == Ids[0];
    }
}
