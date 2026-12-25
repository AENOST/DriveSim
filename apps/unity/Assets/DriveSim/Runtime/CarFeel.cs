// What makes a turn feel like a turn (Kirill, 2026-12-10: "svänger väldigt tråkigt"): the body leans out of a
// corner, dips its nose under braking and squats when pulling away, and the wheels roll. Visual only - the car's
// path is still the simulation's, so scoring and replays are untouched.
//
// The lean comes from the real lateral acceleration (speed x yaw rate, read from the sim each frame), through a
// spring and a damper, so the body settles a moment after the car does instead of snapping.
using DriveSim.Sim;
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
        float roll, rollV, pitch, pitchV, spin, accel, heave, heaveV;
        bool frontOn, rearOn;
        [Tooltip("How hard a speed bump kicks the body up, per km/h of speed over it.")]
        public float BumpKickPerKmh = 0.012f;

        void OnDestroy() { if (Runner != null) Runner.Crashed -= Knock; }

        /// <summary>A crash throws the body the other way on its springs: nose down when it is stopped, over when hit from the side.</summary>
        void Knock(Crash c)
        {
            Vector3 push = Runner.EgoView != null ? Runner.EgoView.InverseTransformDirection(new Vector3((float)c.Push.X, 0f, (float)c.Push.Y)) : Vector3.zero;
            pitchV += Mathf.Clamp(-push.z * 7f, -70f, 70f); rollV += Mathf.Clamp(push.x * 6f, -60f, 60f);
        }

        void Start()
        {
            if (Runner != null) Runner.Crashed += Knock;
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
            float v = (float)ego.Speed;
            // Yaw rate over the last sim step, not this frame: at 60 fps some frames carry no step and the next
            // carries two, and a per-frame rate made the lean twitch (Kirill: "hackar").
            float yawRate = Runner.EgoYawRate;
            bool moving = !Runner.Paused && !Runner.Waiting;
            if (!moving) yawRate = 0f;

            // Sim: positive yaw is to the left. Turning left pushes the body out to the right, which in Unity
            // (car facing +z) is a negative roll about z.
            float latAcc = v * yawRate;
            float targetRoll = Mathf.Clamp(-latAcc * RollPerG, -MaxRoll, MaxRoll);
            // The pedals are on or off, so the sim's acceleration jumps; a real car's weight takes a moment to
            // shift. Ease the acceleration in over about a tenth of a second before the springs see it.
            accel = Mathf.Lerp(accel, (float)ego.Accel, 1f - Mathf.Exp(-dt / 0.12f));
            float targetPitch = Mathf.Clamp(accel * -PitchPerG, -MaxPitch, MaxPitch);   // braking = nose down
            if (!moving) targetPitch = 0f;
            // Speed bumps: each axle that rolls onto one kicks the body up and pitches it - harder the faster you go,
            // so taking a bump at 40 feels like it should. Nothing is scored on it (the catalogue has no fact).
            Vector2 h2 = new Vector2(Mathf.Cos((float)ego.Heading), Mathf.Sin((float)ego.Heading));
            Vector2 rear = new Vector2((float)ego.Pos.X, (float)ego.Pos.Y), front = rear + h2 * 2.7f;
            bool fOn = false, rOn = false;
            foreach (var b in Runner.Sim.Track.Bumps)
            {
                float bh = (float)b.HeadingDeg * Mathf.Deg2Rad; Vector2 bd = new Vector2(Mathf.Cos(bh), Mathf.Sin(bh)), bc = new Vector2((float)b.At.X, (float)b.At.Y);
                System.Func<Vector2, bool> on = q => Mathf.Abs(Vector2.Dot(q - bc, bd)) < 0.9f && Mathf.Abs(bd.x * (q - bc).y - bd.y * (q - bc).x) < (float)b.Width / 2f;
                fOn |= on(front); rOn |= on(rear);
            }
            float kmhNow = Mathf.Abs(v) * 3.6f;
            if (fOn && !frontOn) { heaveV += kmhNow * BumpKickPerKmh * 6f; pitchV -= kmhNow * 0.35f; }
            if (rOn && !rearOn) { heaveV += kmhNow * BumpKickPerKmh * 6f; pitchV += kmhNow * 0.35f; }
            frontOn = fOn; rearOn = rOn;
            Spring(ref roll, ref rollV, targetRoll, dt);
            Spring(ref pitch, ref pitchV, targetPitch, dt);
            Spring(ref heave, ref heaveV, 0f, dt);
            if (Body != null)
            {
                // Lean about a point near the axles' height, not the body's origin on the road.
                var pivot = new Vector3(0f, 0.55f, 1.35f);   // the middle of the car (half the wheelbase ahead of the rear axle)
                Quaternion q = Quaternion.Euler(pitch, 0f, roll);
                Body.localRotation = q;
                Body.localPosition = pivot - q * pivot + Vector3.up * Mathf.Clamp(heave, -0.08f, 0.25f);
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
