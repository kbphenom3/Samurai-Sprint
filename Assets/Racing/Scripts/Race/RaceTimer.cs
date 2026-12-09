using System;

namespace Racing
{
    /// <summary>Countdown clock plus elapsed race time. Plain C# class owned by RaceController.</summary>
    public class RaceTimer
    {
        public float Remaining { get; private set; }
        public float Elapsed { get; private set; }
        public bool Running { get; set; }

        public event Action Expired;
        public event Action<float> TimeAdded;

        public RaceTimer(float startSeconds)
        {
            Remaining = startSeconds;
        }

        public void Tick(float dt)
        {
            if (!Running) return;
            Elapsed += dt;
            Remaining -= dt;
            if (Remaining <= 0f)
            {
                Remaining = 0f;
                Running = false;
                Expired?.Invoke();
            }
        }

        public void Add(float seconds)
        {
            if (seconds <= 0f) return;
            Remaining += seconds;
            TimeAdded?.Invoke(seconds);
        }
    }
}
