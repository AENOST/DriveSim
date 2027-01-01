// On-screen controls for the driving lesson (ADR-0014): two pedals bottom right, steering bottom left as
// buttons, a wheel or phone tilt, and a blinker above each thumb. All the maths (wheel angle, tilt, blinker self-cancel)
// is in SimCore's Controls.cs and tested headless; this file only reads fingers and draws.
//
// Look: GameUI, the web app's dark palette. The size follows the screen (SimCore HudSize), and how see-through they
// are and a little smaller or larger is the learner's choice in the settings (Kirill, 2026-12-23).
// Not yet run on a phone. The tilt axes are worked out from Unity's documented device axes, not measured.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    [DefaultExecutionOrder(-50)]   // before TrackRunner, so the sim reads this frame's fingers
    public sealed class TouchControls : MonoBehaviour
    {
        [Tooltip("Draw the controls in the editor too, so they can be tried with the mouse.")]
        public bool ShowInEditor = true;
        [Tooltip("sv or en. TrackRunner overwrites this with its own Language on start.")]
        public string Language = "sv";

        public ControlScheme Scheme { get; private set; }
        /// <summary>This frame's input, already combined with the keyboard (the keyboard wins when pressed).</summary>
        public VehicleInput Current { get; private set; }
        public Indicator Indicator { get { return blinker.State; } }
        /// <summary>Where the car points, in the sim's radians (TrackRunner sets it): the blinker switches itself off after a real turn.</summary>
        [System.NonSerialized] public double Heading = double.NaN;
        /// <summary>Reverse gear selected (the D/R button, or R on a keyboard).</summary>
        public bool Reverse { get; private set; }
        /// <summary>Dipped beam and tail lights on (the lamp button, or L on a keyboard). Off means running lights, as in a real car.
        /// A lesson starts with them as an automatic switch would set them; after that they are the learner's.</summary>
        public bool LightsOn { get; private set; }
        /// <summary>How far the car is started, and whether the learner is asked to start it (TrackRunner sets both). Until it is in D the
        /// gear button shows P and chooses D, and there is a start button; what to press next is lit.</summary>
        [System.NonSerialized] public CarStartStep CarStep; [System.NonSerialized] public bool AskingToStart;
        /// <summary>The start button, or the gear button while in P, was pressed this frame.</summary>
        public bool StartPressed { get; private set; }
        public bool DrivePressed { get; private set; }
        bool footOnBrake;   // held from the first press until D is in (SimCore CarStart)
        /// <summary>Set while the pause menu is open: fingers are the menu's, and the car gets no input.</summary>
        public bool Suspended;
        /// <summary>Pixels the controls take at each side of the bottom of the screen, inside GameUI.Safe, so the instructor's card
        /// can sit between them instead of under a pedal. The same while a menu is open, so the
        /// speedometer does not jump under the buttons the menu shows. Zero when the controls are never drawn.</summary>
        public float SideReserve { get { return Visible ? sideReserve : 0f; } }
        float sideReserve;

        readonly Blinker blinker = new Blinker();
        int wheelFinger = NoFinger;
        const int NoFinger = int.MinValue, MouseFinger = -1;
        /// <summary>A finger (or -1, the mouse) the camera is using to look around (2026-12-13). The pedals ignore it,
        /// so a look that slides across the accelerator does not drive off.</summary>
        [System.NonSerialized] public int LookFinger = NoFinger;
        public const int NoLook = NoFinger;
        Vector2 wheelLast;
        float wheelDeg;
        bool gas, brake, left, right; float gasHeight;   // where the finger is on the pedal, 0 bottom to 1 top
        readonly BrakePedal pedal = new BrakePedal();
        readonly GasPedal foot = new GasPedal();
        /// <summary>The car's speed in m/s (TrackRunner sets it): what a half-pressed gas pedal gives depends on it.</summary>
        public double Speed { get; set; }
        /// <summary>The instructor's foot is on their own brake (TrackRunner sets it): the brake lights come on for that too.</summary>
        public bool InstructorBraking { get; set; }

        Rect gasR, brakeR, leftR, rightR, blinkLR, blinkRR, gearR, lightR, startR;
        Vector2 wheelC;
        float wheelRadius, unit;
        Texture2D wheelTex, lampTex;
        GUIStyle labelStyle, arrowStyle;

        bool Visible { get { return Application.isMobilePlatform || ShowInEditor; } }

        void Awake() { Scheme = GameSettings.Scheme; }

        void Update()
        {
            Layout();
            gas = brake = left = right = StartPressed = DrivePressed = false;
            bool wheelSeen = false;

            if (Visible && !Suspended)
            {
                if (Input.touchCount > 0)
                    for (int i = 0; i < Input.touchCount; i++)
                    {
                        Touch t = Input.GetTouch(i);
                        bool ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
                        if (!ended && t.fingerId != LookFinger) Pointer(t.fingerId, Gui(t.position), t.phase == TouchPhase.Began, ref wheelSeen);
                    }
                else if (Input.GetMouseButton(0) && LookFinger != MouseFinger)
                    Pointer(MouseFinger, Gui(Input.mousePosition), Input.GetMouseButtonDown(0), ref wheelSeen);
            }

            if (!wheelSeen) wheelFinger = NoFinger;
            // A released wheel springs back. The car's own steering return rate still applies on top of this.
            if (wheelFinger == NoFinger) wheelDeg = Mathf.MoveTowards(wheelDeg, 0f, 600f * Time.deltaTime);

            double steer = 0;
            switch (Scheme)
            {
                case ControlScheme.Buttons: steer = (left ? 1 : 0) - (right ? 1 : 0); break;
                case ControlScheme.Wheel: steer = InputShaping.WheelSteer(wheelDeg); break;
                case ControlScheme.Tilt: steer = InputShaping.TiltSteer(TiltX()); break;
            }

            // Keyboard for the editor. Arrow keys or WASD; Q and E are the blinkers.
            float kh = Input.GetAxisRaw("Horizontal"), kv = Input.GetAxisRaw("Vertical");
            if (kh != 0f) steer = -kh;                       // sim: positive steer = left
            double brk = brake ? 1 : 0, throttle = foot.Step(gas && !Suspended && kv <= 0f ? gasHeight : -1, Suspended ? 0 : Mathf.Max(0f, kv), Speed, Reverse, Time.deltaTime);
            if (kv < 0f) brk = -kv;
            if (!AskingToStart) footOnBrake = false;
            else if (!Suspended && (brk > 0.01 || Input.GetKey(KeyCode.Space))) footOnBrake = true;
            if (footOnBrake) { brk = 1; brake = true; }
            // The brake button is on/off; the pedal presses in gently and holds a firm, normal brake. Double tap
            // and hold (or Space) for an emergency stop. See SimCore BrakePedal.
            brk = pedal.Step(Suspended ? 0 : brk, !Suspended && !AskingToStart && Input.GetKey(KeyCode.Space), Time.deltaTime);
            if (Suspended) { Current = new VehicleInput(0, 0, 0, Reverse); return; }
            if (Input.GetKeyDown(KeyCode.Q)) blinker.Press(Indicator.Left);
            if (Input.GetKeyDown(KeyCode.E)) blinker.Press(Indicator.Right);
            if (Input.GetKeyDown(KeyCode.L)) LightsOn = !LightsOn;
            if (Input.GetKeyDown(KeyCode.R) && !AskingToStart) Reverse = !Reverse;   // R: reverse gear on and off

            // Gas drives the way the gear points; the car itself refuses until it has stopped rolling the other way.
            Current = new VehicleInput(throttle, brk, steer, Reverse) { Signal = blinker.State };
            blinker.Observe(steer, Heading, Time.deltaTime);
        }

        void Pointer(int id, Vector2 p, bool began, ref bool wheelSeen)
        {
            if (Scheme == ControlScheme.Wheel)
            {
                if (wheelFinger == NoFinger && began && (p - wheelC).magnitude <= wheelRadius * 1.15f)
                {
                    wheelFinger = id;
                    wheelLast = Up(p - wheelC);
                }
                if (id == wheelFinger)
                {
                    wheelSeen = true;
                    Vector2 v = Up(p - wheelC);
                    // Near the hub the angle jumps about with every pixel; ignore it there.
                    if (v.magnitude > wheelRadius * 0.15f && wheelLast.magnitude > wheelRadius * 0.15f)
                    {
                        float d = (float)InputShaping.DeltaDeg(wheelLast.x, wheelLast.y, v.x, v.y);
                        float lockDeg = (float)InputShaping.WheelFullLockDeg;
                        wheelDeg = Mathf.Clamp(wheelDeg + d, -lockDeg, lockDeg);
                    }
                    wheelLast = v;
                    return;   // the wheel finger presses nothing else
                }
            }

            float pad = unit * 0.15f;   // half the gap between two buttons: the blinkers are low, a thumb is not
            if (Hit(gasR, p, pad)) { gas = true; gasHeight = Mathf.Clamp01((gasR.yMax - p.y) / gasR.height); }
            if (Hit(brakeR, p, pad)) brake = true;
            if (Scheme == ControlScheme.Buttons)
            {
                if (Hit(leftR, p, pad)) left = true;
                if (Hit(rightR, p, pad)) right = true;
            }
            if (!began) return;
            if (Hit(blinkLR, p, pad)) blinker.Press(Indicator.Left);
            if (Hit(blinkRR, p, pad)) blinker.Press(Indicator.Right);
            if (Hit(lightR, p, pad)) LightsOn = !LightsOn;
            if (AskingToStart && Hit(startR, p, pad)) StartPressed = true;
            if (Hit(gearR, p, pad)) { if (AskingToStart) DrivePressed = true; else Reverse = !Reverse; }
        }

        /// <summary>Is this GUI point (y down) on one of the controls, or close enough that a press there is meant for it?</summary>
        public bool Covers(Vector2 p)
        {
            if (!Visible || Suspended) return false;
            float pad = unit * 0.25f;
            if (Hit(gasR, p, pad) || Hit(brakeR, p, pad) || Hit(gearR, p, pad) || Hit(blinkLR, p, pad) || Hit(blinkRR, p, pad) || Hit(lightR, p, pad)) return true;
            if (AskingToStart && Hit(startR, p, pad)) return true;
            if (Scheme == ControlScheme.Buttons && (Hit(leftR, p, pad) || Hit(rightR, p, pad))) return true;
            if (Scheme == ControlScheme.Wheel && (p - wheelC).magnitude <= wheelRadius + pad) return true;
            return false;
        }

        /// <summary>Back to drive, and the lights as the weather asks, for a new lesson.</summary>
        public void ResetGear() { Reverse = false; LightsOn = LookDirector.NeedsLights; }

        public void SetScheme(ControlScheme s)
        {
            Scheme = s;
            wheelFinger = NoFinger;
            wheelDeg = 0f;
            GameSettings.Scheme = s;
        }

        // Accelerometer x as the screen sees it: positive when the right edge dips. Input.acceleration is in the
        // device's natural (portrait) axes, so in landscape the steering tilt shows up on the device's y axis.
        static double TiltX()
        {
            Vector3 a = Input.acceleration;
            switch (Screen.orientation)
            {
                case ScreenOrientation.LandscapeLeft: return -a.y;
                case ScreenOrientation.LandscapeRight: return a.y;
                default: return a.x;
            }
        }

        void Layout()
        {
            Rect safe = GameUI.Safe;   // clear of a notch and the home bar
            float w = safe.xMax, h = safe.yMax, x0 = safe.x;
            unit = (float)HudSize.ButtonUnit(safe.width, safe.height, GameUI.PerMm, GameSettings.ButtonScale);
            float m = unit * 0.3f;

            // Like a real car: a narrow, tall accelerator and a wider, lower brake beside it.
            gasR = new Rect(w - m - unit * 0.85f, h - m - unit * 1.75f, unit * 0.85f, unit * 1.75f);
            brakeR = new Rect(gasR.x - m - unit * 1.3f, h - m - unit * 1.15f, unit * 1.3f, unit * 1.15f);
            leftR = new Rect(x0 + m, h - m - unit * 1.2f, unit * 1.2f, unit * 1.2f);
            rightR = new Rect(leftR.xMax + m, leftR.y, leftR.width, leftR.height);
            wheelRadius = unit * 1.3f;
            wheelC = new Vector2(x0 + m + wheelRadius, h - m - wheelRadius);
            float leftEdge = Scheme == ControlScheme.Wheel ? m + wheelRadius * 2f : Scheme == ControlScheme.Buttons ? rightR.xMax - x0 : 0f;
            sideReserve = Mathf.Max(leftEdge, w - brakeR.x) + m;
            // The blinkers where the thumbs already are, left above the steering and right above the accelerator: at the top of the
            // screen they were 7 to 8 cm away on a phone (2027-01-01). With tilt there is no steering to be above.
            float low = unit * 0.6f, over = Scheme == ControlScheme.Wheel ? wheelC.y - wheelRadius : Scheme == ControlScheme.Buttons ? leftR.y : h;
            blinkLR = new Rect(x0 + m, over - m - low, unit, low);
            // Never up under the map, which on a phone ends at 47 % of the screen (Minimap).
            blinkRR = new Rect(w - m - unit, Mathf.Max(gasR.y - m - low, Mathf.Min(Screen.height * 0.47f + m * 0.3f, gasR.y - low)), unit, low);
            lightR = new Rect(safe.center.x - unit * 0.4f, safe.y + m, unit * 0.8f, low);
            // The gear selector sits above the brake, where a thumb finds it between stops.
            gearR = new Rect(brakeR.x + (brakeR.width - unit * 0.9f) / 2f, brakeR.y - m - unit * 0.6f, unit * 0.9f, unit * 0.6f);
            // The start button beside it, clear of the map above and the instructor's card below. From the driver's seat there is no
            // map above but the car's own screen beside it, so there it sits on top, if the screen is high enough.
            float start = unit * 1.1f, above = gearR.y - m - start;
            startR = DriverCockpit.ShowsMap && above > safe.y + safe.height * 0.3f
                ? new Rect(gearR.center.x - start / 2f, above, start, start) : new Rect(gearR.x - m - start, gearR.yMax - start, start, start);
        }

        void OnGUI()
        {
            if (Visible && !Suspended) Draw();
        }

        /// <summary>The buttons as they are now. The settings call it too, behind their card, so a change shows at once.</summary>
        public void Draw()
        {
            if (!Visible) return;
            if (labelStyle == null)
            {
                wheelTex = MakeWheel(256); lampTex = MakeLamp(96);
                labelStyle = new GUIStyle(GameUI.Muted_) { alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold, wordWrap = false };
                arrowStyle = new GUIStyle(GameUI.Label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            }
            labelStyle.fontSize = Mathf.RoundToInt(unit * 0.18f);
            arrowStyle.fontSize = Mathf.RoundToInt(unit * 0.42f);
            bool sv = Language != "en";
            Color keep = GUI.color;

            if (AskingToStart) DrawStart(sv, keep);
            // Pedals: as see-through as the learner chose; blue while pressed.
            float ink = GameUI.InkAlpha;
            Plate(brakeR, GameUI.Pedal(brake, true), brake);
            GUI.color = GameUI.Alpha(keep, ink);
            labelStyle.normal.textColor = brake ? GameUI.ActionInk : GameUI.Ink;   // stays readable on blue
            GUI.Label(new Rect(brakeR.x, brakeR.y, brakeR.width, brakeR.height - unit * 0.08f), pedal.Emergency ? (sv ? "NÖDBROMS" : "EMERGENCY") : (sv ? "BROMS" : "BRAKE"), labelStyle);
            Plate(gasR, GameUI.Pedal(gas, false), gas);
            if (gas)   // a bar where the finger has the pedal: slide up for more, down for less
            {
                GUI.color = GameUI.Alpha(Color.white, 0.9f);
                GUI.DrawTexture(new Rect(gasR.x + unit * 0.08f, Mathf.Clamp(gasR.yMax - gasR.height * (float)foot.Down, gasR.y + unit * 0.06f, gasR.yMax - unit * 0.1f), gasR.width - unit * 0.16f, Mathf.Max(3f, unit * 0.05f)), Texture2D.whiteTexture);
            }
            GUI.color = GameUI.Alpha(keep, ink);
            labelStyle.normal.textColor = gas ? GameUI.ActionInk : GameUI.Ink;
            GUI.Label(new Rect(gasR.x, gasR.y, gasR.width, gasR.height - unit * 0.08f), "GAS", labelStyle);
            // Gear: D for drive, R for reverse - yellow while in reverse, so it is hard to forget.
            GUI.color = GameUI.Alpha(keep, GameUI.PlateAlpha(false));
            GUI.Box(gearR, GUIContent.none, GameUI.Plate);
            GUI.color = Reverse ? GameUI.Yellow : GameUI.Alpha(keep, ink);
            if (AskingToStart && CarStep == CarStartStep.Park) GUI.Label(gearR, "P▶D", startStyle);   // what a press does
            else GUI.Label(gearR, CarStep != CarStartStep.Drive ? "P" : Reverse ? "R" : "D", arrowStyle);
            GUI.color = keep;

            if (Scheme == ControlScheme.Buttons)
            {
                Plate(leftR, GameUI.Disc(left), left); Plate(rightR, GameUI.Disc(right), right);
                GUI.color = GameUI.Alpha(keep, ink);
                GUI.Label(leftR, "◀", arrowStyle); GUI.Label(rightR, "▶", arrowStyle);
                GUI.color = keep;
            }
            else if (Scheme == ControlScheme.Wheel)
            {
                GUI.color = wheelFinger != NoFinger ? GameUI.Accent : GameUI.Alpha(GameUI.Ink, GameUI.PlateAlpha(false));
                Matrix4x4 m = GUI.matrix;
                // Screen-up counter-clockwise is positive in the maths; GUI rotation is clockwise-positive.
                GUIUtility.RotateAroundPivot(-wheelDeg, wheelC);
                GUI.DrawTexture(new Rect(wheelC.x - wheelRadius, wheelC.y - wheelRadius, wheelRadius * 2f, wheelRadius * 2f), wheelTex);
                GUI.matrix = m;
                GUI.color = keep;
            }

            // Blinkers flash at 1.5 Hz while on, roughly a real car's rate, in the app's green.
            bool flash = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;
            Blink(blinkLR, "◀", blinker.State == Indicator.Left, flash);
            Blink(blinkRR, "▶", blinker.State == Indicator.Right, flash);
            // The dipped beam sign: green when on, as on a dashboard; yellow when it is off and should not be.
            GUI.color = GameUI.Alpha(keep, GameUI.PlateAlpha(false)); GUI.Box(lightR, GUIContent.none, GameUI.Plate);
            GUI.color = LightsOn ? GameUI.Ok : LookDirector.NeedsLights ? GameUI.Yellow : GameUI.Alpha(keep, ink);
            float s = unit * 0.46f; GUI.DrawTexture(new Rect(lightR.center.x - s * 0.5f, lightR.center.y - s * 0.5f, s, s), lampTex);
            GUI.color = keep;
        }

        /// <summary>The start button, and a light round what to press next: the brake, the start button, the gear.</summary>
        void DrawStart(bool sv, Color keep)
        {
            if (glow == null) { glow = new GUIStyle { border = new RectOffset(14, 14, 14, 14) }; startStyle = new GUIStyle(arrowStyle); }
            glow.normal.background = GameUI.Rounded(GameUI.Alpha(GameUI.Accent, 0.3f), GameUI.Accent, 14, 4);
            startStyle.fontSize = Mathf.RoundToInt(unit * 0.22f);
            bool off = CarStep == CarStartStep.Off, running = CarStep == CarStartStep.Park;
            if (off && !footOnBrake) Glow(brakeR); else if (off) Glow(startR); else if (running) Glow(gearR);
            GUI.color = keep; GUI.DrawTexture(startR, GameUI.Disc(CarStep == CarStartStep.Cranking));
            // Not see-through: it is only there while it is needed.
            GUI.color = running ? GameUI.Ok : GameUI.Ink; GUI.Label(startR, running ? (sv ? "IGÅNG" : "ON") : "START", startStyle);
            GUI.color = keep;
        }

        GUIStyle glow, startStyle;
        void Glow(Rect r)
        {
            float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f), g = unit * (0.08f + 0.05f * k);
            GUI.color = GameUI.Alpha(Color.white, 0.55f + 0.45f * k);
            GUI.Box(new Rect(r.x - g, r.y - g, r.width + 2f * g, r.height + 2f * g), GUIContent.none, glow);
        }

        static void Plate(Rect r, Texture2D tex, bool pressed)
        {
            Color keep = GUI.color;
            GUI.color = GameUI.Alpha(keep, GameUI.PlateAlpha(pressed));
            GUI.DrawTexture(r, tex);
            GUI.color = keep;
        }

        void Blink(Rect r, string arrow, bool on, bool flash)
        {
            Color keep = GUI.color;
            GUI.color = GameUI.Alpha(keep, GameUI.PlateAlpha(false));
            GUI.Box(r, GUIContent.none, GameUI.Plate);
            GUI.color = GameUI.Alpha(keep, GameUI.InkAlpha);
            if (on && flash) GUI.color = GameUI.Ok;
            else if (on) GUI.color = GameUI.OkInk;
            GUI.Label(r, arrow, arrowStyle);
            GUI.color = keep;
        }

        // A ring with three spokes and a marker at the top, so the wheel's turn is visible.
        static Texture2D MakeWheel(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float c = (size - 1) / 2f, outer = size / 2f - 1f, inner = outer * 0.78f, hub = outer * 0.18f;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;   // texture y is up
                    bool ring = r <= outer && r >= inner;
                    bool marker = r <= outer && r >= inner && Mathf.Abs(Mathf.DeltaAngle(ang, 90f)) < 6f;
                    bool spoke = r < inner && r > hub * 0.5f &&
                                 (Mathf.Abs(Mathf.DeltaAngle(ang, 0f)) < 5f || Mathf.Abs(Mathf.DeltaAngle(ang, 180f)) < 5f
                                  || Mathf.Abs(Mathf.DeltaAngle(ang, -90f)) < 5f);
                    bool hubDisc = r <= hub;
                    Color32 col = new Color32(0, 0, 0, 0);
                    if (ring || spoke || hubDisc) col = new Color32(235, 235, 235, 220);
                    if (marker) col = new Color32(230, 60, 50, 255);
                    px[y * size + x] = col;
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // The sign for dipped beam: a lamp glass, and four rays that point down to the left.
        static Texture2D MakeLamp(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size, line = 0.036f, d = 1f;   // v up
                    float dx = (u - 0.54f) / 0.42f, dy = (v - 0.5f) / 0.36f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (u >= 0.54f) d = Mathf.Abs(r - 1f) * 0.38f;
                    if (Mathf.Abs(v - 0.5f) <= 0.36f) d = Mathf.Min(d, Mathf.Abs(u - 0.54f));
                    for (int k = 0; k < 4; k++)
                    {
                        float at = 0.80f - k * 0.18f + (u - 0.44f) * 0.30f;
                        if (u > 0.04f && u < 0.44f) d = Mathf.Min(d, Mathf.Abs(v - at) * 0.96f);
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01((line - d) * size * 0.7f + 0.5f)));
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        static Vector2 Gui(Vector2 screen) { return new Vector2(screen.x, Screen.height - screen.y); }
        static Vector2 Up(Vector2 gui) { return new Vector2(gui.x, -gui.y); }
        static bool Hit(Rect r, Vector2 p, float pad)
        {
            return p.x >= r.xMin - pad && p.x <= r.xMax + pad && p.y >= r.yMin - pad && p.y <= r.yMax + pad;
        }
    }
}
