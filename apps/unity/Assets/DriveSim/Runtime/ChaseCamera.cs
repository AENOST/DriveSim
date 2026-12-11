// A chase camera that follows like a camera, not like a pole bolted to the car (Kirill, 2026-12-10). It trails
// the car's heading by a fraction of a second, so in a turn the car swings across the picture and you see the
// corner open up; it eases its position rather than jumping; and it pulls back a little as speed rises.
// Visual only: it reads the car's transform, it does not move it.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class ChaseCamera : MonoBehaviour
    {
        public Transform Target;
        public TrackRunner Runner;
        public float Distance = 6.4f, Height = 2.6f, LookAhead = 3f, LookHeight = 1.0f;
        [Tooltip("Seconds the camera's heading lags the car's. Bigger = more swing in turns.")]
        public float YawLag = 0.35f;
        [Tooltip("Seconds the camera's position eases toward where it wants to be.")]
        public float PosLag = 0.08f;
        [Tooltip("Field of view standing still and at 70 km/h.")]
        public float FovSlow = 58f, FovFast = 66f;

        float yaw; bool primed;
        Camera cam;

        void Start() { cam = GetComponent<Camera>(); }

        void LateUpdate()
        {
            if (Target == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float targetYaw = Target.eulerAngles.y;
            if (!primed) { yaw = targetYaw; primed = true; transform.position = Want(); }
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-dt / YawLag));
            transform.position = Vector3.Lerp(transform.position, Want(), 1f - Mathf.Exp(-dt / PosLag));
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            transform.rotation = Quaternion.LookRotation(Target.position + Vector3.up * LookHeight + fwd * LookAhead - transform.position, Vector3.up);
            if (cam != null && Runner != null && Runner.Sim != null)
            {
                float kmh = Mathf.Abs((float)Runner.Sim.Ego.Speed) * 3.6f;
                cam.fieldOfView = Mathf.Lerp(FovSlow, FovFast, Mathf.Clamp01(kmh / 70f));
            }
        }

        Vector3 Want()
        {
            Vector3 back = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
            return Target.position + back * Distance + Vector3.up * Height;
        }
    }
}
