using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Aftermarket wheels (RIMS - Lite Edition) for any car. Finds the car's four wheel transforms
    /// (Samurai "Wheel_FrontLeft".., MVC "WheelFL"..), hides the stock rim and tyre, and mounts the
    /// chosen wheel as a child of each one – so it spins and steers with it – sized to the stock
    /// wheel's diameter, axle aligned and face outwards. Style 0 = stock. The brake calipers that come
    /// with the pack are dropped (they'd spin with the wheel).
    /// </summary>
    public class RimFitter : MonoBehaviour
    {
        public static readonly string[] StyleNames =
        {
            "STOCK", "R10 - FINISH 1", "R10 - FINISH 2", "R10 - FINISH 3",
            "R20 - FINISH 1", "R20 - FINISH 2", "R20 - FINISH 3",
            "R30 - FINISH 1", "R30 - FINISH 2", "R30 - FINISH 3",
        };
        public static int Count => StyleNames.Length;

        [SerializeField] GameObject[] rims = System.Array.Empty<GameObject>();   // index = style - 1
        [SerializeField] bool usePlayerChoice = true;
        [SerializeField] int fixedStyle;                                       // when not the player's car

        readonly List<GameObject> mounted = new List<GameObject>();
        readonly List<Renderer> hidden = new List<Renderer>();
        int current = -1;

        void Start() => Apply(usePlayerChoice ? SaveSystem.Data.rimStyle : fixedStyle);

        public void SetFixedStyle(int style) { usePlayerChoice = false; fixedStyle = style; }

        /// <summary>Take the rims off and put them back (after the car's visible parts changed).</summary>
        public void Refit(int style) { Apply(0); Apply(style); }

        public void Apply(int style)
        {
            style = Mathf.Clamp(style, 0, Mathf.Min(Count - 1, rims.Length));
            if (style == current) return;
            current = style;
            foreach (var m in mounted) if (m != null) Destroy(m);
            mounted.Clear();
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            if (style == 0 || rims[style - 1] == null) return;

            Vector3 carCentre = transform.position;
            foreach (var wheel in FindWheels())
            {
                var stock = new List<Renderer>();
                foreach (var r in wheel.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    string n = r.name.ToLowerInvariant();
                    if (n.Contains("brake") || n.Contains("disc") || n.Contains("calip")) continue;
                    if (r.transform.name.StartsWith("Aftermarket")) continue;
                    stock.Add(r);
                }
                // a wheel whose stock renderers are all switched off is a hidden body shell's: leave it
                bool visible = false;
                foreach (var r in stock) if (r.enabled) { visible = true; break; }
                if (!visible || !LocalBounds(wheel, stock, out Bounds wb)) continue;

                var inst = Instantiate(rims[style - 1], wheel);
                inst.name = "AftermarketWheel";
                foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Destroy(c);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;

                var rimRenderers = new List<Renderer>();
                var caliper = new List<Renderer>();
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    (r.name.ToLowerInvariant().Contains("calip") ? caliper : rimRenderers).Add(r);
                if (!LocalBounds(inst.transform, rimRenderers, out Bounds rb)) { Destroy(inst); continue; }
                int rAxleTmp = Thinnest(rb.size);
                // the caliper sits on the inboard side, so the rim's face is the other way
                float face = 1f;
                if (LocalBounds(inst.transform, caliper, out Bounds cb))
                {
                    float d = cb.center[rAxleTmp] - rb.center[rAxleTmp];
                    if (Mathf.Abs(d) > 0.001f) face = -Mathf.Sign(d);
                }
                foreach (var r in caliper) Destroy(r.gameObject);

                int wAxle = Thinnest(wb.size), rAxle = Thinnest(rb.size);
                Vector3 wAxis = Axis(wAxle), rAxis = Axis(rAxle);
                // which way is "out" on the car, in the wheel's local space
                Vector3 outLocal = wheel.InverseTransformDirection(wheel.position - carCentre);
                if (Vector3.Dot(outLocal, wAxis) < 0f) wAxis = -wAxis;
                // the pack's wheels: rim face on the side away from where the caliper sat (= +axis by default)
                Quaternion rot = Quaternion.FromToRotation(rAxis * face, wAxis);
                float wDia = Mathf.Max(Other(wb.size, wAxle));
                float rDia = Mathf.Max(Other(rb.size, rAxle));
                float scale = rDia > 0.001f ? wDia / rDia : 1f;
                inst.transform.localRotation = rot;
                inst.transform.localScale = Vector3.one * scale;
                inst.transform.localPosition = wb.center - rot * (rb.center * scale);

                foreach (var r in stock) if (r.enabled) { r.enabled = false; hidden.Add(r); }
                mounted.Add(inst);
            }
        }

        List<Transform> FindWheels()
        {
            var list = new List<Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                bool samurai = n.StartsWith("Wheel_Front") || n.StartsWith("Wheel_Rear");
                bool mvc = n == "WheelFL" || n == "WheelFR" || n == "WheelRL" || n == "WheelRR";
                if (!samurai && !mvc) continue;
                if (t.GetComponentInParent<WheelCollider>() != null) continue;
                list.Add(t);
            }
            return list;
        }

        /// <summary>Bounds of the renderers' meshes in <paramref name="space"/>'s local coordinates.</summary>
        static bool LocalBounds(Transform space, List<Renderer> rs, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var r in rs)
            {
                Bounds mb;
                Transform rt = r.transform;
                if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) mb = mf.sharedMesh.bounds;
                else if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) mb = smr.sharedMesh.bounds;
                else continue;
                Vector3 c = mb.center, e = mb.extents;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                    Vector3 p = space.InverseTransformPoint(rt.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return any;
        }

        static int Thinnest(Vector3 s) => s.x <= s.y && s.x <= s.z ? 0 : s.y <= s.z ? 1 : 2;
        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
        static float[] Other(Vector3 s, int i) => i == 0 ? new[] { s.y, s.z } : i == 1 ? new[] { s.x, s.z } : new[] { s.x, s.y };
    }
}
