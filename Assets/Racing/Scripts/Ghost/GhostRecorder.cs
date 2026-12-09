using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>Put on the player car. Samples the car's pose during each lap.</summary>
    public class GhostRecorder : MonoBehaviour
    {
        [Tooltip("Seconds between samples. 0.05 = 20 samples per second.")]
        [SerializeField, Range(0.02f, 0.2f)] float sampleInterval = 0.05f;

        readonly List<GhostFrame> buffer = new List<GhostFrame>(2048);
        float lapClock;
        float nextSample;
        bool recording;

        public void BeginLap()
        {
            buffer.Clear();
            lapClock = 0f;
            nextSample = sampleInterval;
            recording = true;
            Sample();
        }

        public void Stop() => recording = false;

        /// <summary>Finishes the current lap and returns it as a ghost (a copy, so the buffer can be reused).</summary>
        public GhostData EndLap(string trackId, float lapTime)
        {
            Sample();
            recording = false;
            return new GhostData
            {
                trackId = trackId,
                lapTime = lapTime,
                frames = new List<GhostFrame>(buffer)
            };
        }

        void Update()
        {
            if (!recording) return;
            lapClock += Time.deltaTime;
            if (lapClock >= nextSample)
            {
                Sample();
                nextSample = lapClock + sampleInterval;
            }
        }

        void Sample()
        {
            buffer.Add(new GhostFrame
            {
                t = lapClock,
                position = transform.position,
                rotation = transform.rotation
            });
        }
    }
}
