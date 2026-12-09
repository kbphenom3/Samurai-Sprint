using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Plays 2D sound effects from Resources/Sfx by name. Creates its own persistent AudioSource.
    /// </summary>
    public static class Sfx
    {
        static AudioSource source;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        public static void Play(string name, float volume = 1f)
        {
            var clip = Load(name);
            if (clip == null) return;
            Ensure();
            source.PlayOneShot(clip, volume * SaveSystem.Settings.sfxVolume);
        }

        static void Ensure()
        {
            if (source != null) return;
            var go = new GameObject("[Sfx]");
            Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
        }

        public static AudioClip Load(string name)
        {
            if (!cache.TryGetValue(name, out var clip))
            {
                clip = Resources.Load<AudioClip>("Sfx/" + name);
                if (clip == null) Debug.LogWarning($"[Sfx] Missing Resources/Sfx/{name}");
                cache[name] = clip;
            }
            return clip;
        }
    }
}
