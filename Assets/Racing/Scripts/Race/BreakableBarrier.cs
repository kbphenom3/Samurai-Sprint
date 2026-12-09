using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Chevron board on the outside of the Pass of Apostasy's sharpest corners. A glancing touch grazes off
    /// it like a normal wall; hit it hard enough and it gives way – the board is torn off and the car
    /// carries on over the edge (RaceController then calls the race: off the mountain).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BreakableBarrier : MonoBehaviour
    {
        [Tooltip("Horizontal direction from the barrier towards the road.")]
        [SerializeField] Vector3 roadSide = Vector3.forward;
        [Tooltip("Speed into the barrier (m/s) needed to break through. 12 m/s ≈ 43 km/h.")]
        [SerializeField] float breakSpeed = 12f;

        Rigidbody rb;
        Collider col;
        bool broken;
        float soundCooldown;

        static readonly List<BreakableBarrier> all = new List<BreakableBarrier>();
        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            col = GetComponent<Collider>();
            rb.isKinematic = true;
            roadSide.y = 0f;
            roadSide.Normalize();
        }

        void Update()
        {
            soundCooldown -= Time.deltaTime;
#if UNITY_EDITOR
            DebugLaunch();
#endif
        }

#if UNITY_EDITOR
        static int debugFrame = -1;
        /// <summary>Editor-only test key: F7 launches the player at the nearest chevron board ahead
        /// at ~100 km/h, to check the break-through + "off the mountain" loss.</summary>
        void DebugLaunch()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.f7Key.wasPressedThisFrame || debugFrame == Time.frameCount) return;
            var rc = RaceController.Current;
            if (rc == null || rc.Player == null || rc.Player.Body == null) return;
            debugFrame = Time.frameCount;
            var body = rc.Player.Body;
            BreakableBarrier best = null; float bestD = float.MaxValue;
            foreach (var b in FindObjectsByType<BreakableBarrier>(FindObjectsSortMode.None))
            {
                if (b.broken) continue;
                float d = (b.transform.position - body.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = b; }
            }
            if (best == null) return;
            Vector3 dir = -best.roadSide;
            Vector3 start = best.transform.position - dir * 20f + Vector3.up * 0.6f;
            body.position = start; body.transform.position = start;
            body.rotation = Quaternion.LookRotation(dir, Vector3.up); body.transform.rotation = body.rotation;
            body.angularVelocity = Vector3.zero;
            body.linearVelocity = dir * 28f;
            Dev.Log($"[BreakableBarrier] F7 test launch at {best.name}");
        }
#endif

        float damage;          // 0..1: earlier hard knocks weaken the board and leave it leaning
        Quaternion restRot;
        bool restRotSet;

        void OnCollisionEnter(Collision c)
        {
            if (broken || c.rigidbody == null || c.rigidbody.isKinematic) return;
            var car = c.rigidbody;
            // the contact has already been resolved, so use the speed the car hit us with
            Vector3 pre = c.relativeVelocity;
            if (Vector3.Dot(pre, -roadSide) < 0f) pre = -pre;
            float into = Vector3.Dot(new Vector3(pre.x, 0f, pre.z), -roadSide);
            Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : car.position;

            // a weakened board gives way at a lower speed
            if (into > breakSpeed * (1f - 0.35f * damage))
            {
                Break(car, pre, point, into);
                return;
            }

            // graze: keep the speed along the board, bounce lightly back towards the road
            Vector3 flat = new Vector3(pre.x, 0f, pre.z);
            Vector3 tangent = flat - (-roadSide) * into;
            Vector3 v = tangent * 0.93f + roadSide * Mathf.Max(1f, into * 0.25f);
            car.linearVelocity = new Vector3(v.x, car.linearVelocity.y, v.z);
            FollowCamera.AddShake(Mathf.Clamp01(into / 12f) * 0.6f + 0.1f);
            if (soundCooldown <= 0f) { Sfx.Play("wallhit", Mathf.Clamp01(into / 12f)); soundCooldown = 0.25f; }

            // a solid knock that doesn't break it bends the board outwards a little
            if (into > breakSpeed * 0.45f)
            {
                if (!restRotSet) { restRot = transform.rotation; restRotSet = true; }
                damage = Mathf.Clamp01(damage + into / breakSpeed * 0.45f);
                Vector3 axis = Vector3.Cross(Vector3.up, -roadSide);
                transform.rotation = Quaternion.AngleAxis(damage * 14f, axis) * restRot;
                transform.position += -roadSide * (0.04f * into / breakSpeed);
            }
        }

        /// <summary>
        /// The board splits into planks around the impact point: the pieces nearest the car take its
        /// speed, the far ends barely move, and splinters fly. The car loses only a little speed (a
        /// 1.4 t car through a ~40 kg board) and neighbouring boards on a big hit go too.
        /// </summary>
        void Break(Rigidbody car, Vector3 pre, Vector3 point, float into)
        {
            broken = true;
            foreach (var cc in car.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, cc, true);

            // momentum: keep ~88-94% of the speed, more lost the squarer the hit
            float squareness = Mathf.Clamp01(into / Mathf.Max(1f, pre.magnitude));
            float keep = Mathf.Lerp(0.94f, 0.86f, squareness);
            car.linearVelocity = new Vector3(pre.x * keep, car.linearVelocity.y, pre.z * keep);

            Sfx.Play("barrier_break", 1f);
            if (car.GetComponent<Racer>() is Racer rc && rc.isPlayer) Rumble.Pulse(1f, 0.8f, 0.7f);
            FollowCamera.AddShake(Mathf.Clamp01(0.5f + into / 40f));
            Shatter(car, pre, point);

            // a fast hit takes the boards either side with it
            if (into > breakSpeed * 1.6f)
            {
                int taken = 0;
                foreach (var other in all)
                    if (taken < 2 && other != this && !other.broken && (other.transform.position - transform.position).sqrMagnitude < 36f)
                    { other.Knock(car, pre * 0.6f, point); taken++; }
            }
        }

        void Knock(Rigidbody car, Vector3 pre, Vector3 point)
        {
            broken = true;
            foreach (var cc in car.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, cc, true);
            Shatter(car, pre, point, 2);   // neighbours: fewer, bigger pieces
        }

        void Shatter(Rigidbody car, Vector3 pre, Vector3 point, int planks = 4)
        {
            var mr = GetComponent<MeshRenderer>();
            var mat = mr != null ? mr.sharedMaterial : null;
            Vector3 size = transform.lossyScale;               // x = thickness, y = height, z = length
            float seg = size.z / planks;
            var carCols = car.GetComponentsInChildren<Collider>();

            for (int k = 0; k < planks; k++)
            {
                // planks across the length, each split into an upper and lower half
                for (int h = 0; h < 2; h++)
                {
                    Vector3 local = new Vector3(0f, (h - 0.5f) * 0.5f, (k + 0.5f) / planks - 0.5f);
                    Vector3 pos = transform.TransformPoint(local);
                    var piece = Debris.Get(true, mat);
                    piece.transform.SetPositionAndRotation(pos, transform.rotation);
                    piece.transform.localScale = new Vector3(size.x, size.y * 0.5f, seg * 0.97f);
                    var pc = piece.GetComponent<Collider>();
                    foreach (var cc in carCols) if (cc != null) Physics.IgnoreCollision(pc, cc, true);
                    var prb = piece.GetComponent<Rigidbody>();
                    prb.mass = 6f;
                    float near = Mathf.Clamp01(1f - Vector3.Distance(pos, point) / Mathf.Max(1.5f, size.z * 0.6f));
                    prb.linearVelocity = pre * Mathf.Lerp(0.25f, 1.05f, near) + Vector3.up * Random.Range(1.5f, 4.5f) * (0.5f + near)
                                       + Random.insideUnitSphere * 1.5f;
                    prb.angularVelocity = Random.insideUnitSphere * Mathf.Lerp(3f, 14f, near);
                    piece.GetComponent<Debris>().Begin(Random.Range(5f, 7f));
                }
            }
            // splinters (no colliders)
            for (int i = 0; i < planks * 2; i++)
            {
                var sp = Debris.Get(false, mat);
                sp.transform.position = point + Random.insideUnitSphere * 0.4f;
                sp.transform.rotation = Random.rotation;
                sp.transform.localScale = new Vector3(0.05f, 0.05f, Random.Range(0.2f, 0.5f));
                var srb = sp.GetComponent<Rigidbody>();
                srb.mass = 0.2f;
                srb.linearVelocity = pre * Random.Range(0.4f, 1.1f) + Random.insideUnitSphere * 5f + Vector3.up * 3f;
                srb.angularVelocity = Random.insideUnitSphere * 25f;
                sp.GetComponent<Debris>().Begin(Random.Range(2f, 3.5f));
            }
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// Barrier debris, pooled: pieces are reused rather than created/destroyed, and at most
    /// <see cref="MaxActive"/> are live at once (the oldest go first), so a big crash can't spike.
    /// Each lives a few seconds, then shrinks away.
    /// </summary>
    public class Debris : MonoBehaviour
    {
        const int MaxActive = 48;
        static readonly Stack<Debris> poolSolid = new Stack<Debris>(), poolSplinter = new Stack<Debris>();
        static readonly LinkedList<Debris> live = new LinkedList<Debris>();

        bool solid;
        float life, t;
        Vector3 scale;
        LinkedListNode<Debris> node;
        Rigidbody rb;

        public static GameObject Get(bool solid, Material mat)
        {
            // the cap holds for every activation, pooled or new: retire the oldest live pieces first
            while (live.Count >= MaxActive && live.First != null) live.First.Value.Recycle();

            var pool = solid ? poolSolid : poolSplinter;
            Debris d = null;
            while (pool.Count > 0 && d == null) d = pool.Pop();   // (a destroyed piece pops as null)
            if (d == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = solid ? "BarrierPiece" : "Splinter";
                if (!solid) Destroy(go.GetComponent<Collider>());
                d = go.AddComponent<Debris>();
                d.solid = solid;
                d.rb = go.AddComponent<Rigidbody>();
                d.rb.interpolation = RigidbodyInterpolation.Interpolate;
                d.rb.collisionDetectionMode = solid ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.Discrete;
            }
            if (mat != null) d.GetComponent<MeshRenderer>().sharedMaterial = mat;
            d.gameObject.SetActive(true);
            d.rb.isKinematic = false;
            d.rb.linearVelocity = Vector3.zero; d.rb.angularVelocity = Vector3.zero;
            d.node = live.AddLast(d);
            return d.gameObject;
        }

        /// <summary>Live debris pieces right now (never more than MaxActive).</summary>
        public static int LiveCount => live.Count;

        public void Begin(float seconds) { life = seconds; t = 0f; scale = transform.localScale; }

        void Update()
        {
            t += Time.deltaTime;
            float fade = Mathf.Clamp01((life - t) / 0.8f);
            if (fade < 1f) transform.localScale = scale * fade;
            if (t >= life) Recycle();
        }

        void Recycle()
        {
            if (node != null) { live.Remove(node); node = null; }
            gameObject.SetActive(false);
            (solid ? poolSolid : poolSplinter).Push(this);
        }

        void OnDestroy()
        {
            if (node != null) { live.Remove(node); node = null; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { poolSolid.Clear(); poolSplinter.Clear(); live.Clear(); }
    }
}
