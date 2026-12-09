using System.Collections.Generic;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Spins and steers the wheels of cars that aren't driven by MVC (rivals, the ghost).
    /// Speed and turn rate come from how the car actually moved this frame, so it works for any
    /// mover. Wheels are the children named "Wheel_*" (ICONIC car layout, pivots at the hub).
    /// </summary>
    public class WheelSpinner : MonoBehaviour
    {
        [SerializeField] float wheelRadius = 0.33f;
        [SerializeField] float maxSteer = 32f;
        [SerializeField] float steerPerDegPerSec = 0.45f;

        class Wheel { public Transform t; public Quaternion rest; public bool front; }

        readonly List<Wheel> wheels = new List<Wheel>();
        Vector3 lastPos;
        float lastYaw, spin, steer;

        void Start()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                bool samurai = t.name.StartsWith("Wheel_");
                bool mvc = t.name == "WheelFL" || t.name == "WheelFR" || t.name == "WheelRL" || t.name == "WheelRR";   // replay puppets
                if ((samurai || mvc) && t.GetComponent<WheelCollider>() == null)
                    wheels.Add(new Wheel { t = t, rest = t.localRotation, front = samurai ? t.name.Contains("Front") : t.name[5] == 'F' });
            }
            lastPos = transform.position;
            lastYaw = transform.eulerAngles.y;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || wheels.Count == 0) return;
            Vector3 delta = transform.position - lastPos;
            float forward = Vector3.Dot(delta, transform.forward) / dt;
            float yawRate = Mathf.DeltaAngle(lastYaw, transform.eulerAngles.y) / dt;
            lastPos = transform.position;
            lastYaw = transform.eulerAngles.y;

            spin = Mathf.Repeat(spin + forward / wheelRadius * Mathf.Rad2Deg * dt, 360f);
            float target = Mathf.Abs(forward) > 0.5f ? Mathf.Clamp(yawRate * steerPerDegPerSec, -maxSteer, maxSteer) : 0f;
            steer = Mathf.Lerp(steer, target, 1f - Mathf.Exp(-10f * dt));

            foreach (var w in wheels)
                w.t.localRotation = w.rest * (w.front ? Quaternion.Euler(0f, steer, 0f) : Quaternion.identity) * Quaternion.Euler(spin, 0f, 0f);
        }
    }
}
