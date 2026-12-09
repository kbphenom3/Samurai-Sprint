using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Repaints a Samurai body with the player's chosen colour and style (solid "A" or livery "B").
    /// The ICONIC pack ships one material per colour/style; the builder fills the two arrays in the
    /// pack's colour order, and this swaps whichever of them the car's renderers currently use.
    /// </summary>
    public class CarPaint : MonoBehaviour
    {
        public static readonly string[] ColorNames =
            { "Black", "Midnight", "Blue", "Forest", "Green", "Grey", "Crimson", "Red", "White", "Yellow" };

        public static readonly Color[] Swatches =
        {
            new Color(0.08f, 0.08f, 0.1f), new Color(0.1f, 0.16f, 0.45f), new Color(0.15f, 0.45f, 0.95f),
            new Color(0.08f, 0.32f, 0.15f), new Color(0.35f, 0.8f, 0.2f), new Color(0.55f, 0.57f, 0.6f),
            new Color(0.45f, 0.06f, 0.08f), new Color(0.9f, 0.12f, 0.1f), new Color(0.95f, 0.95f, 0.95f),
            new Color(1f, 0.82f, 0.1f)
        };

        public static readonly string[] RimNames = { "Stock", "Gunmetal", "Black", "Gold", "Bronze", "Red", "Blue", "Neon" };
        public static readonly Color[] RimColors =
        {
            Color.white, new Color(0.35f, 0.37f, 0.4f), new Color(0.07f, 0.07f, 0.08f), new Color(1f, 0.78f, 0.25f),
            new Color(0.7f, 0.42f, 0.2f), new Color(0.95f, 0.12f, 0.12f), new Color(0.2f, 0.45f, 1f), new Color(0.45f, 1f, 0.2f)
        };

        [SerializeField] Material[] solid = new Material[10];
        [SerializeField] Material[] livery = new Material[10];
        [SerializeField] bool applySavedOnStart = true;

        void Start()
        {
            if (applySavedOnStart)
            {
                Apply(SaveSystem.Data.paintColor, SaveSystem.Data.paintStyle);
                ApplyRims(SaveSystem.Data.rimColor);
            }
        }

        /// <summary>Tints every wheel/rim renderer (multiplies its texture, so tyres stay dark).</summary>
        public void ApplyRims(int index)
        {
            index = Mathf.Clamp(index, 0, RimColors.Length - 1);
            var block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || !IsWheel(r.transform)) continue;
                if (index == 0) { r.SetPropertyBlock(null); continue; }
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", RimColors[index]);
                block.SetColor("_Color", RimColors[index]);
                r.SetPropertyBlock(block);
            }
        }

        bool IsWheel(Transform t)
        {
            // aftermarket wheels (RimFitter) keep their own finish
            for (var a = t; a != null && a != transform; a = a.parent)
                if (a.name.StartsWith("Aftermarket")) return false;
            for (; t != null && t != transform; t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("tire") || n.Contains("tyre") || n.Contains("brake") || n.Contains("calip")) return false;
                if (n.Contains("wheel") || n.Contains("rim")) return true;
            }
            return false;
        }

        /// <summary>The painted body renderers (used to place exhausts and taillights).</summary>
        public System.Collections.Generic.List<Renderer> BodyRenderers()
        {
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (IsPaint(m)) { list.Add(r); break; }
            return list;
        }

        public void Apply(int color, int style)
        {
            color = Mathf.Clamp(color, 0, solid.Length - 1);
            Material target = style == 1 && livery[color] != null ? livery[color] : solid[color];
            if (target == null) return;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    if (IsPaint(mats[i]) && mats[i] != target) { mats[i] = target; changed = true; }
                if (changed) r.sharedMaterials = mats;
            }
        }

        bool IsPaint(Material m)
        {
            if (m == null) return false;
            foreach (var s in solid) if (s == m) return true;
            foreach (var l in livery) if (l == m) return true;
            return false;
        }
    }
}
