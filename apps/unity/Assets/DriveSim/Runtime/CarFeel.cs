// What makes a turn feel like a turn (Kirill, 2026-12-10: "svänger väldigt tråkigt"): the body leans out of a
// corner, dips its nose under braking and squats when pulling away, and the wheels roll. Visual only - the car's
// path is still the simulation's, so scoring and replays are untouched.
//
// The lean comes from the real lateral acceleration (speed x yaw rate, read from the sim each frame), through a
// spring and a damper, so the body settles a moment after the car does instead of snapping.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class CarFeel : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("The painted body (CarBody's object). It leans; the wheels do not.")]
        public Transform Body;
        public float WheelRadius = 0.33f;
        [Tooltip("Degrees of lean per m/s² sideways, and the most it will lean.")]
        public float RollPerG = 0.55f, MaxRoll = 4.5f;
        [Tooltip("Degrees of nose dip per m/s² of braking (squat when accelerating), and the most.")]
        public float PitchPerG = 0.45f, MaxPitch = 2.5f;
        [Tooltip("How stiff and how damped the body's springs are.")]
        public float Stiffness = 60f, Damping = 11f;

        struct Spun { public Transform T; public Vector3 Pos; public Quaternion Rot; }
        Spun[] spun;
        float roll, rollV, pitch, pitchV, spin, prevHeading;
        bool primed;

        void Start()
        {
            // Every part of every wheel turns around its hub's axle (the hub's local x).
            var list = new System.Collections.Generic.List<Spun>();
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Tyre" || t.name == "Rim" || t.name == "Spoke")
                    list.Add(new Spun { T = t, Pos = t.localPosition, Rot = t.localRotation });
            spun = list.ToArray();
        }

        void LateUpdate()
        {
            if (Runner == null || Runner.Sim == null) return;
            var ego = Runner.Sim.Ego;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            float heading = (float)ego.Heading, v = (float)ego.Speed;
            if (!primed) { prevHeading = heading; primed = true; }
            float yawRate = Mathf.DeltaAngle(prevHeading * Mathf.Rad2Deg, heading * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt;
            prevHeading = heading;
            bool moving = !Runner.Paused && !Runner.Waiting;
            if (!moving) yawRate = 0f;

            // Sim: positive yaw is to the left. Turning left pushes the body out to the right, which in Unity
            // (car facing +z) is a negative roll about z.
            float latAcc = v * yawRate;
            float targetRoll = Mathf.Clamp(-latAcc * RollPerG, -MaxRoll, MaxRoll);
            float targetPitch = Mathf.Clamp((float)ego.Accel * -PitchPerG, -MaxPitch, MaxPitch);   // braking = nose down
            if (!moving) targetPitch = 0f;
            Spring(ref roll, ref rollV, targetRoll, dt);
            Spring(ref pitch, ref pitchV, targetPitch, dt);
            if (Body != null)
            {
                // Lean about a point near the axles' height, not the body's origin on the road.
                var pivot = new Vector3(0f, 0.55f, 1.35f);   // the middle of the car (half the wheelbase ahead of the rear axle)
                Quaternion q = Quaternion.Euler(pitch, 0f, roll);
                Body.localRotation = q;
                Body.localPosition = pivot - q * pivot;
            }

            if (moving) spin += v * dt / WheelRadius * Mathf.Rad2Deg;
            spin %= 360f;
            Quaternion r = Quaternion.AngleAxis(spin, Vector3.right);
            if (spun != null)
                foreach (var s in spun) { if (s.T == null) continue; s.T.localPosition = r * s.Pos; s.T.localRotation = r * s.Rot; }
        }

        void Spring(ref float x, ref float vel, float target, float dt)
        {
            // Semi-implicit: stable at any frame rate a phone will give.
            vel += ((target - x) * Stiffness - vel * Damping) * dt;
            x += vel * dt;
        }
    }
}
