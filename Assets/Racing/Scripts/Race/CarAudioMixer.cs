using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// "Car" volume setting for every AudioSource on the player car – MVC's engine audio (created
    /// at runtime, volume driven every frame by RPM) and our turbo/shift/exhaust/nitrous sources.
    /// Runs after everything else: each source's own volume is treated as the base and scaled;
    /// if nobody changed a source since our last write, the base is reused, so nothing compounds.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class CarAudioMixer : MonoBehaviour
    {
        class Entry { public float baseVolume, written; }

        readonly Dictionary<AudioSource, Entry> entries = new Dictionary<AudioSource, Entry>();
        AudioSource[] sources = new AudioSource[0];
        float rescan;

        void LateUpdate()
        {
            rescan -= Time.unscaledDeltaTime;
            if (rescan <= 0f)
            {
                rescan = 1f;
                sources = GetComponentsInChildren<AudioSource>(true);
            }

            float k = Mathf.Clamp01(SaveSystem.Settings.carVolume);
            foreach (var s in sources)
            {
                if (s == null) continue;
                if (!entries.TryGetValue(s, out var e))
                {
                    e = new Entry { baseVolume = s.volume, written = -1f };
                    entries[s] = e;
                }
                else if (!Mathf.Approximately(s.volume, e.written))
                {
                    e.baseVolume = s.volume;   // the owner set a new volume this frame
                }
                e.written = e.baseVolume * k;
                s.volume = e.written;
            }
        }
    }
}
