// The game's camera, two places to sit (Kirill, 2026-12-13): behind the car, or in the driver's seat. Switch with
// the button next to Paus or the C key; the choice is remembered on this device (GameSettings.View).
//
// Behind the car it follows like a camera, not a pole bolted to the car (2026-12-10): it trails the car's heading
// by a fraction of a second, so in a turn the car swings across the picture and the corner opens up; it eases its
// position; and it pulls back a little as speed rises.
//
// Either way you can look around: drag with the mouse or a finger anywhere that is not a control, scroll to zoom
// (behind the car). Standing still, the camera stays where you put it; driving, it drifts back to straight ahead
// a couple of seconds after you let go - the road ahead is what a learner should be looking at.
//
// Visual only: it reads the car's transform and the simulation, it never moves the car.
using DriveSim.Sim;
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

        [Header("Driver's seat")]
        [Tooltip("Degrees the driver looks down from level, at rest: at the road, not the sky.")]
        public float EyeDip = 4f;
        [Tooltip("Degrees seen from side to side on a 16:9 screen, and on one as wide as 21:9 or more. Much more than this and the picture is drawn out at the sides, and the dashboard looks huge.")]
        public float SeatWide = 94f, SeatWidest = 106f;
        [Tooltip("Degrees taller the view gets at 70 km/h.")]
        public float SeatFast = 3f;
        [Tooltip("Degrees the driver looks to the right while the right blinker is on, which brings the right door mirror into view. The left one always is.")]
        public float MirrorGlance = 20f;
        [Tooltip("The dashboard, wheel and bonnet seen from the seat. Made on first use if empty.")]
        public DriverCockpit Cockpit;

        [Header("Looking around")]
        [Tooltip("Degrees turned by a drag across the whole width of the screen.")]
        public float DegreesPerScreen = 240f;
        [Tooltip("While driving: seconds after letting go before the view drifts back to straight ahead, and how long that takes.")]
        public float RecentreAfter = 2.5f, RecentreTime = 0.7f;
        public float ZoomMin = 0.55f, ZoomMax = 2.4f;

        public CameraView View { get; private set; }

        float glance, glanceSpeed;
        float yaw, lookYaw, lookPitch, zoom = 1f, lastLook = -99f;
        bool primed;
        int dragFinger = NoDrag; Vector2 dragLast;
        const int NoDrag = -100, MouseDrag = -1;
        Camera cam;

        void Start()
        {
            cam = GetComponent<Camera>();
            if (Runner != null) { Runner.Crashed += Jolt; Runner.Restarted += Steady; }
            SetView(GameSettings.View, false);
        }

        void OnDestroy() { if (Runner != null) { Runner.Crashed -= Jolt; Runner.Restarted -= Steady; } }

        // ---- the jolt of a crash: the head goes on when the car stops, and comes back. One movement, not a shaking picture.
        Vector3 jolt, joltV, jolted;
        const float JoltSpring = 120f, JoltDamp = 14f, JoltShare = 0.33f, JoltMost = 3f, NodPerMetre = 45f;

        void Jolt(Crash c)
        {
            if (Target == null) return;
            joltV += Vector3.ClampMagnitude(Target.InverseTransformDirection(new Vector3((float)-c.Push.X, 0f, (float)-c.Push.Y)) * JoltShare, JoltMost);
        }

        void Steady() { jolt = joltV = jolted = Vector3.zero; }

        void AddJolt(float dt)
        {
            // Small steps, so a slow phone gets the same movement.
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.01f) { float h = Mathf.Min(left, 0.01f); joltV -= (jolt * JoltSpring + joltV * JoltDamp) * h; jolt += joltV * h; }
            if (jolt.sqrMagnitude < 1e-7f && joltV.sqrMagnitude < 1e-6f) { jolted = Vector3.zero; return; }
            jolted = Target.TransformDirection(jolt); transform.position += jolted;
            float nod = View == CameraView.Driver ? NodPerMetre : NodPerMetre * 0.4f;
            transform.rotation *= Quaternion.Euler(jolt.z * nod, 0f, -jolt.x * nod);
        }

        public void Toggle() { SetView(View == CameraView.Chase ? CameraView.Driver : CameraView.Chase, true); }

        void SetView(CameraView v, bool remember)
        {
            View = v;
            if (remember) GameSettings.View = v;
            lookYaw = lookPitch = glance = glanceSpeed = 0f; primed = false;
            if (Cockpit == null && Target != null)   // also behind the car: it holds the people in it
            {
                Cockpit = Target.GetComponentInChildren<DriverCockpit>();
                if (Cockpit == null) { Cockpit = Target.gameObject.AddComponent<DriverCockpit>(); Cockpit.Runner = Runner; }
            }
            if (Cockpit != null) Cockpit.Show(v == CameraView.Driver);
            // From the seat the dashboard is half a metre away: the default near plane would cut it open.
            if (cam != null) cam.nearClipPlane = v == CameraView.Driver ? 0.05f : 0.3f;
        }

        bool Menus { get { return Runner != null && (Runner.Paused || Runner.Waiting); } }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.C) && !Menus) Toggle();
            ReadLook();
        }

        // ---- looking around: mouse (left drag off the controls, right drag anywhere), touch, scroll wheel
        void ReadLook()
        {
            ReadLookInner();
            if (Runner != null && Runner.Controls != null) Runner.Controls.LookFinger = dragFinger == NoDrag ? TouchControls.NoLook : dragFinger;
        }

        void ReadLookInner()
        {
            if (Menus) { dragFinger = NoDrag; return; }
            float perPixel = DegreesPerScreen / Mathf.Max(1, Screen.width);
            if (dragFinger == NoDrag)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Began && Free(t.position)) { dragFinger = t.fingerId; dragLast = t.position; break; }
                }
                if (dragFinger == NoDrag && Input.touchCount == 0)
                {
                    if (Input.GetMouseButtonDown(1) || (Input.GetMouseButtonDown(0) && Free(Input.mousePosition)))
                    { dragFinger = MouseDrag; dragLast = Input.mousePosition; }
                }
            }
            else if (dragFinger == MouseDrag)
            {
                if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1)) dragFinger = NoDrag;
                else { Look((Vector2)Input.mousePosition - dragLast, perPixel); dragLast = Input.mousePosition; }
            }
            else
            {
                bool found = false;
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.fingerId != dragFinger) continue;
                    found = true;
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) dragFinger = NoDrag;
                    else { Look(t.position - dragLast, perPixel); dragLast = t.position; }
                }
                if (!found) dragFinger = NoDrag;
            }
            float wheel = Input.mouseScrollDelta.y;
            if (View == CameraView.Chase && Mathf.Abs(wheel) > 0.01f) { zoom = Mathf.Clamp(zoom * Mathf.Pow(0.9f, wheel), ZoomMin, ZoomMax); lastLook = Time.unscaledTime; }
        }

        void Look(Vector2 deltaPx, float perPixel)
        {
            if (deltaPx.sqrMagnitude < 0.01f) return;
            lastLook = Time.unscaledTime;
            lookYaw = Mathf.Repeat(lookYaw + deltaPx.x * perPixel + 180f, 360f) - 180f;
            float pitchMin = View == CameraView.Driver ? -35f : -15f, pitchMax = View == CameraView.Driver ? 30f : 55f;
            lookPitch = Mathf.Clamp(lookPitch - deltaPx.y * perPixel, pitchMin, pitchMax);
        }

        /// <summary>A press here is a look, not a control: not on the pedals, steering, blinkers, the top bar or the speedometer.</summary>
        bool Free(Vector2 screenPos)
        {
            Vector2 gui = new Vector2(screenPos.x, Screen.height - screenPos.y);
            if (gui.y < GameUI.Safe.y + GameUI.Edge + GameUI.Unit * 0.8f) return false;                       // pause, view, lamps, score
            if (Speedometer.Area.Contains(gui) || Minimap.Area.Contains(gui) || FaultCoach.Area.Contains(gui)) return false;
            if (Runner != null && Runner.Controls != null && Runner.Controls.Covers(gui)) return false;
            return true;
        }

        void Recentre(float dt)
        {
            bool moving = Runner != null && Runner.Sim != null && Mathf.Abs((float)Runner.Sim.Ego.Speed) > 1f;
            if (dragFinger != NoDrag || !moving || Time.unscaledTime - lastLook < RecentreAfter) return;
            float k = 1f - Mathf.Exp(-dt / RecentreTime);
            lookYaw = Mathf.LerpAngle(lookYaw, 0f, k); lookPitch = Mathf.Lerp(lookPitch, 0f, k); zoom = Mathf.Lerp(zoom, 1f, k);
        }

        float Kmh { get { return Runner != null && Runner.Sim != null ? Mathf.Abs((float)Runner.Sim.Ego.Speed) * 3.6f : 0f; } }

        void LateUpdate()
        {
            if (Target == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Recentre(dt);
            transform.position -= jolted;   // where it was without the jolt
            if (View == CameraView.Driver) FromSeat(); else Behind(dt);
            AddJolt(dt);
        }

        void FromSeat()
        {
            bool right = Runner != null && Runner.Controls != null && Runner.Controls.Indicator == DriveSim.Sim.Indicator.Right;
            glance = Mathf.SmoothDamp(glance, right ? MirrorGlance : 0f, ref glanceSpeed, 0.35f);
            transform.position = Target.TransformPoint(DriverCockpit.EyeInCar);
            transform.rotation = Target.rotation * Quaternion.Euler(EyeDip - lookPitch, lookYaw + glance, 0f);
            if (cam != null) cam.fieldOfView = SeatFov(cam.aspect) + SeatFast * Mathf.Clamp01(Kmh / 70f);
        }

        /// <summary>Unity's field of view is the picture's height, so the same number shows far more to the sides on a wide screen:
        /// 74 degrees was 122 across on a 21:9 one, and the cabin was drawn out of shape.</summary>
        float SeatFov(float aspect)
        {
            float wide = Mathf.Lerp(SeatWide, SeatWidest, Mathf.InverseLerp(16f / 9f, 21f / 9f, aspect));
            return Mathf.Min(66f, 2f * Mathf.Atan(Mathf.Tan(wide * 0.5f * Mathf.Deg2Rad) / Mathf.Max(0.5f, aspect)) * Mathf.Rad2Deg);
        }

        void Behind(float dt)
        {
            float targetYaw = Target.eulerAngles.y;
            if (!primed) { yaw = targetYaw; primed = true; transform.position = Want(); }
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-dt / YawLag));
            transform.position = Vector3.Lerp(transform.position, Want(), 1f - Mathf.Exp(-dt / PosLag));
            Vector3 pivot = Target.position + Vector3.up * LookHeight;
            // Looking ahead of the car while it is behind it; at the car itself once you have swung round it.
            float ahead = LookAhead * (1f - Mathf.Clamp01(Mathf.Abs(lookYaw) / 35f));
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            transform.rotation = Quaternion.LookRotation(pivot + fwd * ahead - transform.position, Vector3.up);
            if (cam != null) cam.fieldOfView = Mathf.Lerp(FovSlow, FovFast, Mathf.Clamp01(Kmh / 70f));
        }

        Vector3 Want()
        {
            float baseElev = Mathf.Atan2(Height - LookHeight, Distance) * Mathf.Rad2Deg;
            float elev = Mathf.Clamp(baseElev + lookPitch, 4f, 75f);
            float dist = Mathf.Sqrt(Distance * Distance + (Height - LookHeight) * (Height - LookHeight)) * zoom;
            Vector3 back = Quaternion.Euler(elev, yaw + lookYaw, 0f) * Vector3.back;
            Vector3 p = Target.position + Vector3.up * LookHeight + back * dist;
            p.y = Mathf.Max(p.y, 0.35f);   // never under the road
            return p;
        }

        // ---- the switch, beside Paus
        void OnGUI()
        {
            if (Runner == null || Runner.Waiting || Runner.Paused || Runner.Over || Runner.Sim == null) return;
            float u = GameUI.Unit;
            bool sv = GameSettings.Language != "en";
            string label = View == CameraView.Chase ? (sv ? "Förarvy" : "Driver view") : (sv ? "Bakifrån" : "Behind");
            if (GameUI.RoadButton(new Rect(GameUI.Safe.x + GameUI.Edge + u * 2.15f, GameUI.Safe.y + GameUI.Edge, u * 2.3f, u * 0.75f), label)) Toggle();
        }
    }
}
