using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Paint for the MVC cars (Supra, M3, LFA, Golf, Taycan, STI). Their main body colour is a
    /// "body_paint" material, so recolouring that (per car instance) repaints the car while the
    /// glass, lights, trim and race-livery stripes keep their factory look. -1 = factory colour.
    /// The Samurai keeps its own paint shop (CarPaint: colours + livery + rim colours).
    /// </summary>
    public static class BodyPaint
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        // the factory colour of every body_paint material instance we've touched
        static readonly Dictionary<Material, Color> factory = new Dictionary<Material, Color>();

        /// <summary>Colour chosen for a car (-1 = factory). The Samurai's is SaveData.paintColor.</summary>
        public static int Get(string carId)
        {
            if (CarCatalog.Paintable(carId)) return SaveSystem.Data.paintColor;
            var e = Entry(carId);
            return e != null ? e.paint : -1;
        }

        public static void Set(string carId, int index)
        {
            if (CarCatalog.Paintable(carId)) { SaveSystem.Data.paintColor = Mathf.Max(0, index); return; }
            var e = Entry(carId);
            if (e != null) e.paint = index;
        }

        static CarParts Entry(string id)
        {
            var d = SaveSystem.Data;
            if (d == null) return null;
            if (d.garage == null) d.garage = new List<CarParts>();
            var e = d.garage.Find(c => c.carId == id);
            if (e == null) { e = new CarParts { carId = id }; d.garage.Add(e); }
            return e;
        }

        /// <summary>Paints every body_paint material under root (index -1 = back to factory).</summary>
        public static void Apply(GameObject root, int index)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var shared = r.sharedMaterials;
                bool any = false;
                foreach (var m in shared) if (IsPaint(m)) { any = true; break; }
                if (!any) continue;
                var mats = r.materials;   // per-car instances (the first call makes them)
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!IsPaint(m)) continue;
                    int id = m.HasProperty(BaseColorId) ? BaseColorId : ColorId;
                    if (!factory.ContainsKey(m)) factory[m] = m.GetColor(id);
                    Color c = index >= 0 && index < CarPaint.Swatches.Length ? CarPaint.Swatches[index] : factory[m];
                    m.SetColor(id, c);
                }
            }
        }

        static bool IsPaint(Material m)
        {
            if (m == null) return false;
            string n = m.name;
            int k = n.IndexOf(" (Instance)", System.StringComparison.Ordinal);
            if (k >= 0) n = n.Substring(0, k);
            return n == "body_paint";
        }
    }
}
