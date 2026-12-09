using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Wall contact for the player car. A glancing hit deflects the car along the wall and keeps
    /// most of its speed; a head-on hit costs much more. A small bounce pushes the car off the
    /// wall so it grazes instead of sticking. No steering is done for you.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class WallAssist : MonoBehaviour
    {
        [Tooltip("Speed kept on a pure graze (angle ≈ 0).")]
        [SerializeField, Range(0.5f, 1f)] float grazeSpeedKeep = 0.96f;
        [Tooltip("Speed kept on a head-on hit.")]
        [SerializeField, Range(0.1f, 1f)] float headOnSpeedKeep = 0.45f;
        [Tooltip("Fraction of the into-wall speed bounced back out.")]
        [SerializeField, Range(0f, 0.6f)] float bounce = 0.25f;
        [SerializeField, Range(0f, 1f)] float spinKeepOnGraze = 0.75f;
        [SerializeField, Range(0f, 1f)] float spinKeepHeadOn = 0.35f;

        Rigidbody body;
        float soundCooldown;

        /// <summary>Wall contacts this race (a clean race unlocks the stage-4 suspension).</summary>
        public int Hits { get; private set; }

        void Awake() => body = GetComponent<Rigidbody>();

        void Update() => soundCooldown -= Time.deltaTime;

        Vector3 lastVelocity;
        float lastResponseStep = -1f, lastHitTime = -10f;
        void FixedUpdate() => lastVelocity = body.linearVelocity;   // pre-contact velocity for rival bumps

        void OnCollisionEnter(Collision c)
        {
            var ai = c.rigidbody != null ? c.rigidbody.GetComponent<AIRacer>() : null;
            if (ai != null) { RivalBump(c, ai); return; }
            if (!IsBarrier(c))
            {
                // rubbing a rival or a scenery object: just a shake proportional to the impact
                float hit = c.relativeVelocity.magnitude;
                if (hit > 2f && c.collider.attachedRigidbody != null) FollowCamera.AddShake(Mathf.Clamp01(hit / 14f) * 0.7f);
                return;
            }
            if (!TryNormal(c, out Vector3 n)) return;

            // judge the hit on the velocity from before the contact: by now physics may already have
            // stopped or reversed the car, which would hide the impact
            Vector3 v = lastVelocity;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            float speed = flat.magnitude;
            float into = Vector3.Dot(flat, n);
            if (into >= -0.3f || speed < 0.5f) return;

            // touching two wall pieces in the same physics step is one impact, not two
            if (Time.fixedTime == lastResponseStep) return;
            lastResponseStep = Time.fixedTime;

            float headOn = Mathf.Clamp01(-into / speed);            // 0 = graze, 1 = straight in
            // a clean race is gone; a scrape that keeps re-touching the wall counts once
            if (RaceController.Current != null && RaceController.Current.State == RaceState.Racing && Time.time - lastHitTime > 0.5f) Hits++;
            lastHitTime = Time.time;
            FollowCamera.AddShake(Mathf.Clamp01(-into / 10f) * 0.8f + 0.15f);
            Vector3 tangent = flat - n * into;
            float keep = Mathf.Lerp(grazeSpeedKeep, headOnSpeedKeep, headOn);
            Vector3 result = tangent.normalized * (speed * keep) * Mathf.Sqrt(1f - headOn * headOn)
                           + n * (-into * bounce);
            body.linearVelocity = new Vector3(result.x, body.linearVelocity.y, result.z);

            Vector3 av = body.angularVelocity;
            float spinKeep = Mathf.Lerp(spinKeepOnGraze, spinKeepHeadOn, headOn);
            body.angularVelocity = new Vector3(av.x * 0.6f, av.y * spinKeep, av.z * 0.6f);

            if (soundCooldown <= 0f && -into > 2f)
            {
                Sfx.Play("wallhit", Mathf.Clamp01(-into / 15f));
                Rumble.Pulse(Mathf.Clamp01(-into / 12f), Mathf.Clamp01(-into / 20f), 0.35f);
                soundCooldown = 0.25f;
            }
        }

        void OnCollisionStay(Collision c)
        {
            if (!IsBarrier(c) || !TryNormal(c, out Vector3 n)) return;
            // while scraping: never keep pushing into the wall
            Vector3 v = body.linearVelocity;
            float into = Vector3.Dot(new Vector3(v.x, 0f, v.z), n);
            if (into < 0f) body.linearVelocity = v - n * into;
        }

        /// <summary>
        /// Rivals are kinematic, so on their own they stop the car like a wall. Instead the hit is
        /// shared: we lose about half of the closing speed and the rival takes the other half
        /// (shoved forward from behind, knocked sideways on a side swipe).
        /// </summary>
        void RivalBump(Collision c, AIRacer ai)
        {
            if (!TryNormal(c, out Vector3 n))
            {
                n = body.position - ai.transform.position; n.y = 0f;
                if (n.sqrMagnitude < 1e-4f) return;
                n.Normalize();
            }
            Vector3 rel = lastVelocity - ai.Velocity; rel.y = 0f;
            float closing = -Vector3.Dot(rel, n);          // > 0: we were driving into it
            if (closing < 0.3f) return;
            Vector3 v = lastVelocity + n * (closing * 0.55f);
            body.linearVelocity = new Vector3(v.x, body.linearVelocity.y, v.z);
            ai.Bump(-n * (closing * 0.5f));
            FollowCamera.AddShake(Mathf.Clamp01(closing / 12f) * 0.6f + 0.1f);
            if (soundCooldown <= 0f && closing > 1.5f)
            {
                Sfx.Play("wallhit", Mathf.Clamp01(closing / 15f) * 0.8f);
                Rumble.Pulse(Mathf.Clamp01(closing / 14f) * 0.8f, Mathf.Clamp01(closing / 20f), 0.3f);
                soundCooldown = 0.25f;
            }
        }

        static bool IsBarrier(Collision c) => c.collider.GetComponentInParent<TrackBarrier>() != null;

        static bool TryNormal(Collision c, out Vector3 n)
        {
            n = Vector3.zero;
            for (int i = 0; i < c.contactCount; i++) n += c.GetContact(i).normal;
            n.y = 0f;
            if (n.sqrMagnitude < 1e-4f) return false;
            n.Normalize();
            return true;
        }
    }
}
