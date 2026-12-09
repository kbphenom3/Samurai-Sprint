using System;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// A rival's car. Each rival carries every garage car's body shell (scaled onto its wheels by
    /// the builder) and shows the one GameManager picked for its grid slot – fixed for a whole
    /// championship run, re-rolled for each new quick race, kept on a retry. Also gives the shell a
    /// random paint colour and a small pace difference from the car's top speed.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public class RivalBody : MonoBehaviour
    {
        [SerializeField] GameObject samuraiBody;                     // the Samurai shell of this rival prefab
        [SerializeField] string[] ids = Array.Empty<string>();
        [SerializeField] GameObject[] bodies = Array.Empty<GameObject>();

        public string CarId { get; private set; } = "samurai";
        /// <summary>Multiplier on the rival's top speed from the car it drives (~0.97–1.04).</summary>
        public float Pace { get; private set; } = 1f;

        void Awake()
        {
            int slot = 0;
            string digits = System.Text.RegularExpressions.Regex.Match(name, @"\d+").Value;
            if (int.TryParse(digits, out int n)) slot = n - 1;

            var gm = GameManager.Instance;
            CarId = gm != null ? gm.RivalCar(slot) : "samurai";
            bool samurai = CarCatalog.Paintable(CarId);
            if (samuraiBody != null) samuraiBody.SetActive(samurai);
            for (int i = 0; i < bodies.Length; i++)
            {
                bool on = !samurai && i < ids.Length && ids[i] == CarId;
                if (bodies[i] != null) bodies[i].SetActive(on);
                if (on)
                {
                    int seed = gm != null ? gm.RivalSeed + slot * 7919 : slot;
                    int colour = new System.Random(seed).Next(-1, CarPaint.Swatches.Length);   // -1 = factory
                    BodyPaint.Apply(bodies[i], colour);
                }
            }
            // a little of each car's character: the top-speed cars run a touch faster on the straights
            int ci = CarCatalog.IndexOf(CarId);
            float top = ci >= 0 ? CarCatalog.TopKmh[ci] : 250f;
            Pace = Mathf.Clamp(1f + (top - 260f) / 1500f, 0.97f, 1.04f);
        }
    }
}
