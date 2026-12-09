using System;
using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    [Serializable]
    public struct GhostFrame
    {
        public float t;
        public Vector3 position;
        public Quaternion rotation;
    }

    /// <summary>One recorded lap: time-stamped poses, sampled at a fixed interval.</summary>
    [Serializable]
    public class GhostData
    {
        /// <summary>Bump when a track's shape changes, so old ghosts aren't replayed on the new road.</summary>
        public const int LayoutVersion = 2;

        public string trackId;
        public int layout;      // 0 in files written before layouts were tracked
        public float lapTime;
        public List<GhostFrame> frames = new List<GhostFrame>();

        public float Duration => frames.Count > 0 ? frames[frames.Count - 1].t : 0f;

        /// <summary>
        /// Pose at an arbitrary time: binary search for the surrounding frames (O(log n)),
        /// then interpolate position (Lerp) and rotation (Slerp).
        /// Returns false once the time is past the end of the recording.
        /// </summary>
        public bool Evaluate(float time, out Vector3 position, out Quaternion rotation)
        {
            int n = frames.Count;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (n == 0) return false;

            if (time <= frames[0].t)
            {
                position = frames[0].position;
                rotation = frames[0].rotation;
                return true;
            }
            if (time >= frames[n - 1].t)
            {
                position = frames[n - 1].position;
                rotation = frames[n - 1].rotation;
                return false;
            }

            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (frames[mid].t <= time) lo = mid;
                else hi = mid;
            }

            GhostFrame a = frames[lo], b = frames[hi];
            float u = (time - a.t) / Mathf.Max(b.t - a.t, 1e-5f);
            position = Vector3.Lerp(a.position, b.position, u);
            rotation = Quaternion.Slerp(a.rotation, b.rotation, u);
            return true;
        }
    }
}
