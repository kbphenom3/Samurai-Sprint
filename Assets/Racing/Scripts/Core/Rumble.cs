using UnityEngine;
using UnityEngine.InputSystem;

namespace Racing
{
    /// <summary>
    /// Controller rumble. Pulse(...) from anywhere: overlapping pulses take the strongest, each fades
    /// out over its duration. Hold(...) is a continuous level (e.g. nitrous) refreshed every frame.
    /// Silent while paused, and the motors are always stopped on scene change / quit.
    /// </summary>
    public class Rumble : MonoBehaviour
    {
        static Rumble instance;
        float low, high, lowDecay, highDecay;
        float holdLow, holdHigh, holdTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("Rumble");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Rumble>();
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += (_, __) => { if (instance != null) instance.Stop(); };
        }

        /// <summary>low = heavy motor, high = buzzy motor (0..1), fading out over seconds.</summary>
        public static void Pulse(float lowFreq, float highFreq, float seconds)
        {
            if (instance == null || seconds <= 0f) return;
            if (lowFreq >= instance.low) { instance.low = Mathf.Clamp01(lowFreq); instance.lowDecay = instance.low / seconds; }
            if (highFreq >= instance.high) { instance.high = Mathf.Clamp01(highFreq); instance.highDecay = instance.high / seconds; }
        }

        /// <summary>A steady rumble while called each frame (stops ~0.1 s after the calls stop).</summary>
        public static void Hold(float lowFreq, float highFreq)
        {
            if (instance == null) return;
            instance.holdLow = lowFreq; instance.holdHigh = highFreq; instance.holdTime = 0.1f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            low = Mathf.Max(0f, low - lowDecay * dt);
            high = Mathf.Max(0f, high - highDecay * dt);
            holdTime -= dt;
            float l = Mathf.Max(low, holdTime > 0f ? holdLow : 0f);
            float h = Mathf.Max(high, holdTime > 0f ? holdHigh : 0f);
            if (Time.timeScale == 0f) l = h = 0f;
            var pad = Gamepad.current;
            if (pad != null) pad.SetMotorSpeeds(l, h);
        }

        void Stop()
        {
            low = high = holdLow = holdHigh = 0f; holdTime = 0f;
            var pad = Gamepad.current;
            if (pad != null) pad.SetMotorSpeeds(0f, 0f);
        }

        void OnDisable() => Stop();
        void OnApplicationQuit() => Stop();
        void OnApplicationFocus(bool focus) { if (!focus) Stop(); }
    }
}
