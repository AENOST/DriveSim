// A low-poly car body built in code (ADR-0014, "look", 2026-12-09): a real side profile - bonnet, windscreen,
// roof, rear window, boot - instead of two boxes, with dark glass, headlights, tail lights that brighten when
// braking, and four blinker lamps that flash with the learner's indicator. Cosmetic only.
//
// Built at runtime (and in the editor) rather than saved as a mesh asset, the same way TrackView draws the road,
// so the sandbox builder never has to manage generated assets. The car's origin is the rear axle, as everywhere
// else in the project; CentreZ is where the middle of the body sits relative to it.
using DriveSim.Sim;
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    [ExecuteAlways]
    public sealed class CarBody : MonoBehaviour
    {
        public enum Style { Saloon, Hatchback, Estate }
        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        public Color Paint = VisualLook.LearnerPaint;
        // ---- END LOOK
        [Tooltip("Body shape. The learner's car is a hatchback; other road users get one picked from their id.")]
        public Style Shape = Style.Hatchback;
        public float Length = 4.5f, Width = 1.8f;
        [Tooltip("Body centre along z, measured from the rear axle (the origin). Half the wheelbase looks right.")]
        public float CentreZ = 1.35f;
        [Tooltip("The learner's controls, for blinkers and brake lights. Empty on other road users.")]
        public TouchControls Controls;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Glass = VisualLook.Glass;
        static readonly Color Trim = VisualLook.Graphite;
        static readonly Color Satin = VisualLook.Alloy;
        static readonly Color Head = new Color(0.93f, 0.97f, 1.0f);
        static readonly Color HeadDay = new Color(0.66f, 0.70f, 0.76f);   // running lights by day: a lamp that is on, but darker than white, so it does not glow
        static readonly Color TailDim = new Color(0.56f, 0.035f, 0.055f);
        static readonly Color TailBright = new Color(1.0f, 0.10f, 0.13f);
        static readonly Color ReverseWhite = new Color(1f, 1f, 0.95f), TailEvening = new Color(0.80f, 0.05f, 0.06f);
        static readonly Color Amber = new Color(1.0f, 0.62f, 0.05f);
        static readonly Color AmberOff = new Color(0.45f, 0.32f, 0.12f);
        // ---- END LOOK

        GameObject brakeOn, brakeOff, reverseLamp;
        readonly GameObject[] blinkL = new GameObject[3], blinkR = new GameObject[3];
        const string LocalVehicles = "DriveSim/LocalVehicles";
        const string LearnerModel = "car-sedan-a";
        /// <summary>The van, lorry and bus of the town's traffic: CC0, so they are in the repo (apps/unity/ASSETS.md).</summary>
        const string Cc0Vehicles = "DriveSim/CC0/Vehicles";
        static GameObject[] trafficModels;
        string trafficPath;          // where trafficModel was loaded from; null until it is chosen
        GameObject trafficModel;
        string kind = "";            // "van", "lorry", "bus", or empty for a car
        bool trafficVisualReady;
        bool importedSignals;
        /// <summary>The colour the bodywork is really drawn in, for the bonnet and mirrors seen from the seat: an imported
        /// model may keep a paint of its own (the surface in its look.json whose id ends in "paint").</summary>
        public Color ShownPaint { get; private set; } = VisualLook.LearnerPaint;
        float importedWidth;   // across the door mirrors, in metres: the signal positions are shares of it

        /// <summary>Where the axles are, metres ahead of the origin: the model's own once it is there.</summary>
        public float RearAxleZ { get; private set; } = 0f;
        public float FrontAxleZ { get; private set; } = 2.7f;
        Transform[] steered, rolling;      // the model's front hubs, and all four wheels; null when it has none of its own
        float[] hubY; Vector3[] hubAt;
        float wheelRadius = 0.32f, wheelTurn, lean, pitch;

        /// <summary>How the car is moving, once a frame: the front wheels' angle (degrees, right positive), metres rolled
        /// since the last call, and the sideways (right positive) and forward acceleration in m/s², which lean the body
        /// a little on its springs - out of the bend, nose down when it brakes. The wheels stay on the road.</summary>
        public void Drive(float steerDeg, float metres, float sideways, float forward, float dt)
        {
            if (rolling == null || rolling.Length == 0 || rolling[0] == null) return;
            foreach (Transform hub in steered) hub.localRotation = Quaternion.Euler(0f, steerDeg, 0f);
            if (metres != 0f)
            {
                wheelTurn = Mathf.Repeat(wheelTurn + metres / wheelRadius * Mathf.Rad2Deg, 360f);
                foreach (Transform wheel in rolling) wheel.localRotation = Quaternion.Euler(wheelTurn, 0f, 0f);
            }
            if (dt <= 0f) return;
            float ease = 1f - Mathf.Exp(-dt / 0.25f), most = kind.Length > 0 ? 1.6f : 1.3f;
            lean = Mathf.Lerp(lean, Mathf.Clamp(sideways * 0.45f, -most, most), ease);
            pitch = Mathf.Lerp(pitch, Mathf.Clamp(-forward * 0.28f, -0.6f, 1.0f), ease);
            // Tilted about the middle of the wheelbase, on the road.
            var tilt = Quaternion.Euler(pitch, 0f, lean);
            var pivot = new Vector3(0f, 0f, (RearAxleZ + FrontAxleZ) * 0.5f);
            transform.localRotation = tilt;
            transform.localPosition = pivot - tilt * pivot;
            if (ground != null) { ground.localRotation = Quaternion.Inverse(tilt); ground.localPosition = pivot - ground.localRotation * pivot; }   // the shadow stays on the road
            for (int i = 0; i < hubY.Length; i++)
            {
                float lifted = (tilt * (hubAt[i] - pivot)).y - hubAt[i].y;
                Transform hub = rolling[i].parent; Vector3 at = hub.localPosition;
                at.y = hubY[i] - lifted / hub.parent.localScale.y;
                hub.localPosition = at;
            }
        }

        Transform ground; static Material groundMat;

        /// <summary>The dark under the car (CarShadow.shader), one flat piece just over the road paint.</summary>
        void GroundShadow()
        {
            ground = null; if (GroundShadowMaterial == null) return;
            float w = (importedSignals && importedWidth > 0.5f ? importedWidth * 0.90f : Width) * 0.5f, l = Length * 0.5f, track = w - 0.16f;   // importedWidth goes out to the door mirrors
            if (hubAt != null && rolling != null) track = Mathf.Clamp(Mathf.Abs(hubAt[0].x), 0.5f, w);
            Mesh mesh = GroundShadowMesh(w, l, CentreZ, track, FrontAxleZ, RearAxleZ, kind.Length > 0 ? 0.28f : 0.21f);
            var go = new GameObject("ground shadow"); ground = go.transform; ground.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<OwnMesh>().Mesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = groundMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        /// <summary>For cars drawn without a CarBody too, instanced or not. Null where the shader cannot run.</summary>
        public static Material GroundShadowMaterial
        {
            get
            {
                if (groundMat == null) { Shader s = LookMat.Find("CarShadow"); if (s != null) groundMat = new Material(s) { name = "car shadow", hideFlags = HideFlags.DontSave, enableInstancing = true }; }
                return groundMat;
            }
        }

        /// <summary>The flat piece under a car, in metres, lying on the road with the car's nose along +z: half its width and length, its middle
        /// along z, half the distance between the wheels of an axle, where the axles are along z, and how wide a tyre is. Never scale it.</summary>
        public static Mesh GroundShadowMesh(float w, float l, float middleZ, float track, float frontZ, float rearZ, float tyre)
        {
            const float y = 0.036f, over = 0.35f; float x = w + over, z = l + over; var mid = new Vector3(0f, 0f, middleZ);
            var mesh = new Mesh { name = "car shadow", hideFlags = HideFlags.DontSave };
            var at = new[] { new Vector2(-x, -z), new Vector2(-x, z), new Vector2(x, z), new Vector2(x, -z) }; System.Func<float, float, Vector2[]> all = (a, b) => { var v = new Vector2(a, b); return new[] { v, v, v, v }; };
            mesh.vertices = System.Array.ConvertAll(at, p => new Vector3(p.x, y, p.y) + mid); mesh.uv = at; mesh.uv2 = all(w, l); mesh.uv3 = all(track, frontZ - middleZ); mesh.uv4 = all(rearZ - middleZ, tyre);
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; mesh.RecalculateBounds(); return mesh;
        }

        /// <summary>The four wheels of the model just placed, if it has them as parts of their own ("wheel frontLeft" ...).</summary>
        void FindWheels(Transform model)
        {
            steered = rolling = null; RearAxleZ = 0f; FrontAxleZ = 2.7f;
            transform.localRotation = Quaternion.identity; transform.localPosition = Vector3.zero; lean = pitch = 0f;
            var hubs = LocalDriveSimModel.Hubs(model);
            if (hubs == null) return;
            rolling = System.Array.ConvertAll(hubs, h => h.GetChild(0));
            steered = new[] { hubs[0], hubs[1] };
            hubY = System.Array.ConvertAll(hubs, h => h.localPosition.y);
            hubAt = System.Array.ConvertAll(hubs, h => transform.InverseTransformPoint(h.position));
            FrontAxleZ = (hubAt[0].z + hubAt[1].z) * 0.5f; RearAxleZ = (hubAt[2].z + hubAt[3].z) * 0.5f;
            wheelRadius = Mathf.Max(0.2f, hubAt[2].y);
        }

        void OnEnable()
        {
            if (kind.Length > 0) return;   // drawn on the first visible frame, see Update
            if (Application.isPlaying && Controls == null) return;   // other road users too: most of a big town's cars are never near
            if (!Application.isPlaying || brakeOn == null) Rebuild();
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var g = transform.GetChild(i).gameObject;
                g.SetActive(false);
                if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
            }
            bool imported = TryBuildImportedBody(out string modelPath);
            ShowOriginalWheels(!imported);
            float h = Length * 0.5f;
            System.Array.Clear(blinkL, 0, blinkL.Length);
            System.Array.Clear(blinkR, 0, blinkR.Length);
            brakeOn = brakeOff = reverseLamp = null;
            brakeShown = false;
            importedSignals = imported;
            ShownPaint = imported ? LocalDriveSimModel.PaintOf(modelPath, Paint) : Paint;
            if (imported) { FindWheels(transform.GetChild(transform.childCount - 1)); BuildImportedSignals(modelPath); }
            else
            {
                FindWheels(null);
                BuildBody(h);
                BuildSignals(h);
            }
            GroundShadow();
            shown = (Indicator)(-1);
        }

        void BuildBody(float h)
        {
            // Side profile (z along the car, y up), going round: underside, nose, bonnet, beltline, boot, tail.
            // Side profiles (z along the car, y up), going round: underside, nose, bonnet, beltline, tail.
            // The front is the same on every shape; the tail and the glasshouse make the difference.
            Vector2[] body, cabin, roof;
            switch (Shape)
            {
                case Style.Hatchback:
                    body = new[] { new Vector2(-h, 0.30f), new Vector2(h, 0.30f), new Vector2(h, 0.70f), new Vector2(h - 0.22f, 0.88f),
                                   new Vector2(h - 1.05f, 1.00f), new Vector2(-h + 0.12f, 1.00f), new Vector2(-h, 0.92f) };
                    cabin = new[] { new Vector2(-h + 0.14f, 1.00f), new Vector2(h - 1.07f, 1.00f), new Vector2(h - 1.75f, 1.42f), new Vector2(-h + 0.42f, 1.42f) };
                    roof = new[] { new Vector2(-h + 0.40f, 1.41f), new Vector2(h - 1.73f, 1.41f), new Vector2(h - 1.78f, 1.48f), new Vector2(-h + 0.48f, 1.48f) };
                    break;
                case Style.Estate:
                    body = new[] { new Vector2(-h, 0.30f), new Vector2(h, 0.30f), new Vector2(h, 0.70f), new Vector2(h - 0.22f, 0.88f),
                                   new Vector2(h - 1.05f, 1.00f), new Vector2(-h + 0.06f, 1.00f), new Vector2(-h, 0.94f) };
                    cabin = new[] { new Vector2(-h + 0.08f, 1.00f), new Vector2(h - 1.07f, 1.00f), new Vector2(h - 1.75f, 1.43f), new Vector2(-h + 0.16f, 1.43f) };
                    roof = new[] { new Vector2(-h + 0.14f, 1.42f), new Vector2(h - 1.73f, 1.42f), new Vector2(h - 1.78f, 1.49f), new Vector2(-h + 0.20f, 1.49f) };
                    break;
                default:   // Saloon: a separate boot behind a sloping rear window
                    body = new[] { new Vector2(-h, 0.30f), new Vector2(h, 0.30f), new Vector2(h, 0.70f), new Vector2(h - 0.22f, 0.88f),
                                   new Vector2(h - 1.05f, 1.00f), new Vector2(-h + 0.78f, 1.00f), new Vector2(-h + 0.18f, 0.94f), new Vector2(-h, 0.76f) };
                    cabin = new[] { new Vector2(-h + 0.80f, 1.00f), new Vector2(h - 1.07f, 1.00f), new Vector2(h - 1.75f, 1.40f), new Vector2(-h + 1.35f, 1.40f) };
                    roof = new[] { new Vector2(-h + 1.33f, 1.39f), new Vector2(h - 1.73f, 1.39f), new Vector2(h - 1.78f, 1.46f), new Vector2(-h + 1.38f, 1.46f) };
                    break;
            }
            Vector2[] skirt = { new Vector2(-h + 0.05f, 0.24f), new Vector2(h - 0.05f, 0.24f), new Vector2(h - 0.05f, 0.42f), new Vector2(-h + 0.05f, 0.42f) };

            Part("body", Extrude(body, Width, 0.055f), Lit(Paint));
            Part("glass", Extrude(cabin, Width * 0.86f, 0.045f), Lit(Glass));
            Part("roof", Extrude(roof, Width * 0.87f, 0.025f), Lit(Paint));
            Part("trim", Extrude(skirt, Width + 0.02f, 0.025f), Lit(Trim));

            // Details that make it read as a car up close: bumpers, grille, wheel arches, door seams, handles,
            // B-pillars, mirrors, Swedish plates and an aerial. All small boxes, merged per material by Unity's
            // batching rather than by hand - a car is a handful of draw calls.
            float cz = CentreZ, hw = Width * 0.5f;
            Detail("bumper F", new Vector3(0, 0.50f, cz + h - 0.04f), new Vector3(Width - 0.13f, 0.16f, 0.11f), Trim);
            Detail("bumper R", new Vector3(0, 0.52f, cz - h + 0.04f), new Vector3(Width - 0.13f, 0.16f, 0.11f), Trim);
            Detail("grille", new Vector3(0, 0.67f, cz + h + 0.004f), new Vector3(0.68f, 0.11f, 0.02f), Trim);
            Detail("grille accent", new Vector3(0, 0.728f, cz + h + 0.012f), new Vector3(0.64f, 0.018f, 0.018f), Satin);
            foreach (float az in new[] { 0f, CentreZ * 2f })   // over the rear and the front axle
                for (int s = -1; s <= 1; s += 2)
                    Detail("arch", new Vector3(s * (hw + 0.012f), 0.60f, az), new Vector3(0.03f, 0.10f, 0.95f), Trim);
            for (int s = -1; s <= 1; s += 2)
            {
                float sx = s * (hw + 0.006f);
                Detail("seam front door", new Vector3(sx, 0.66f, cz + 0.62f), new Vector3(0.008f, 0.49f, 0.014f), Trim);
                Detail("seam rear door", new Vector3(sx, 0.66f, cz - 0.42f), new Vector3(0.008f, 0.49f, 0.014f), Trim);
                Detail("seam boot", new Vector3(sx, 0.66f, cz - 1.45f), new Vector3(0.008f, 0.49f, 0.014f), Trim);
                Detail("handle", new Vector3(sx, 0.86f, cz + 0.30f), new Vector3(0.022f, 0.024f, 0.16f), Satin);
                Detail("handle", new Vector3(sx, 0.86f, cz - 0.72f), new Vector3(0.022f, 0.024f, 0.16f), Satin);
                Detail("b-pillar", new Vector3(s * (Width * 0.43f + 0.006f), 1.19f, cz - 0.10f), new Vector3(0.02f, 0.38f, 0.10f), Trim);
                Detail("mirror", new Vector3(s * (hw + 0.10f), 1.02f, cz + 0.98f), new Vector3(0.20f, 0.12f, 0.10f), Paint);
                Detail("mirror glass", new Vector3(s * (hw + 0.10f), 1.02f, cz + 0.925f), new Vector3(0.17f, 0.09f, 0.012f), Glass);
            }
            Plate(new Vector3(0, 0.46f, cz + h + 0.075f), 0f);
            Plate(new Vector3(0, 0.72f, cz - h - 0.005f), 180f);
            Detail("aerial", new Vector3(0, 1.60f, cz - 0.55f), new Vector3(0.015f, 0.24f, 0.015f), Trim);
            // Fog lamps low in the front bumper, and per shape: roof rails on an estate, a lip spoiler on a hatchback.
            for (int s = -1; s <= 1; s += 2) Lamp("fog", new Vector3(s * (hw - 0.30f), 0.45f, cz + h + 0.045f), new Vector3(0.16f, 0.07f, 0.02f), new Color(0.95f, 0.95f, 0.9f));
            if (Shape == Style.Estate)
                for (int s = -1; s <= 1; s += 2) Detail("roof rail", new Vector3(s * (Width * 0.36f), 1.53f, cz - 0.45f), new Vector3(0.04f, 0.05f, 2.4f), Trim);
            if (Shape == Style.Hatchback)
                Detail("spoiler", new Vector3(0, 1.50f, cz - h + 0.50f), new Vector3(Width * 0.80f, 0.04f, 0.22f), Paint);
        }

        void BuildSignals(float h)
        {
            float fz = CentreZ + h + 0.005f, rz = CentreZ - h - 0.005f, x = Width * 0.5f - 0.32f;
            heads.Clear(); tails.Clear(); dipped = -1;
            for (int s = -1; s <= 1; s += 2) heads.Add(Lamp("head", new Vector3(s * x, 0.76f, fz), new Vector3(0.43f, 0.085f, 0.02f), HeadDay).GetComponent<Renderer>());
            float tailY = Shape == Style.Saloon ? 0.70f : 0.84f;
            brakeOff = new GameObject("tail (off)"); brakeOff.transform.SetParent(transform, false);
            brakeOn = new GameObject("tail (braking)"); brakeOn.transform.SetParent(transform, false);
            for (int s = -1; s <= 1; s += 2)
            {
                var dim = Lamp("tail", new Vector3(s * x, tailY, rz), new Vector3(0.40f, 0.10f, 0.02f), TailDim);
                dim.transform.SetParent(brakeOff.transform, true); tails.Add(dim.GetComponent<Renderer>());
                Lamp("tail", new Vector3(s * x, tailY, rz), new Vector3(0.40f, 0.10f, 0.02f), TailBright).transform.SetParent(brakeOn.transform, true);
            }
            brakeOn.SetActive(false);
            // A reversing lamp, lit in reverse gear: white, low beside the number plate.
            reverseLamp = Lamp("reverse", new Vector3(-x * 0.55f, 0.62f, rz), new Vector3(0.16f, 0.08f, 0.02f), ReverseWhite);
            reverseLamp.SetActive(false);
            // Blinkers at the four corners, wrapping round so they show from the side too. Unity is left-handed:
            // with the car facing +z, its LEFT side is -x. (They were the wrong way round until Kirill saw the
            // right lamps flash for a left signal, 2026-12-10.)
            float bx = -(Width * 0.5f - 0.06f);
            blinkL[0] = Lamp("blink FL", new Vector3(bx, 0.72f, fz - 0.06f), new Vector3(0.10f, 0.10f, 0.14f), Amber);
            blinkL[1] = Lamp("blink RL", new Vector3(bx, tailY, rz + 0.06f), new Vector3(0.10f, 0.10f, 0.14f), Amber);
            blinkR[0] = Lamp("blink FR", new Vector3(-bx, 0.72f, fz - 0.06f), new Vector3(0.10f, 0.10f, 0.14f), Amber);
            blinkR[1] = Lamp("blink RR", new Vector3(-bx, tailY, rz + 0.06f), new Vector3(0.10f, 0.10f, 0.14f), Amber);
            // Side repeaters on the front wings, so a blinking car reads from the side too.
            blinkL[2] = Lamp("repeater L", new Vector3(bx + Mathf.Sign(bx) * 0.065f, 0.80f, CentreZ + 1.45f), new Vector3(0.02f, 0.05f, 0.12f), Amber);
            blinkR[2] = Lamp("repeater R", new Vector3(-bx - Mathf.Sign(bx) * 0.065f, 0.80f, CentreZ + 1.45f), new Vector3(0.02f, 0.05f, 0.12f), Amber);
            foreach (var g in blinkL) g.GetComponent<Renderer>().sharedMaterial = Flat(AmberOff);
            foreach (var g in blinkR) g.GetComponent<Renderer>().sharedMaterial = Flat(AmberOff);
        }

        [System.Serializable]
        sealed class SignalSocket
        {
            public Vector3 position = Vector3.zero;
            public Vector3 normal = Vector3.zero;
        }

        [System.Serializable]
        sealed class SignalLayout
        {
            public SignalSocket frontLeft = null, frontRight = null;
            public SignalSocket rearLeft = null, rearRight = null;
            public SignalSocket sideLeft = null, sideRight = null;
            public SignalSocket brakeLeft = null, brakeRight = null, reverse = null;
            public SignalSocket plateFront = null, plateRear = null;
        }

        static readonly Dictionary<string, SignalLayout> SignalLayouts = new Dictionary<string, SignalLayout>();

        void BuildImportedSignals(string modelPath)
        {
            if (!SignalLayouts.TryGetValue(modelPath, out var layout))
            {
                var json = Resources.Load<TextAsset>(modelPath + "/signals");
                layout = json == null ? null : JsonUtility.FromJson<SignalLayout>(json.text);
                SignalLayouts[modelPath] = layout;
            }
            if (layout == null) return;
            lampParts = transform.GetChild(transform.childCount - 1);   // the model just placed
            if (Socket(layout.plateFront)) Plate(At(layout.plateFront), 0f);
            if (Socket(layout.plateRear)) Plate(At(layout.plateRear), 180f);

            blinkL[0] = Lens("blink FL", "frontLeft", layout.frontLeft, 0.075f, Amber);
            blinkL[1] = Lens("blink RL", "rearLeft", layout.rearLeft, 0.075f, Amber);
            blinkL[2] = Lens("repeater L", "sideLeft", layout.sideLeft, 0.065f, Amber);
            blinkR[0] = Lens("blink FR", "frontRight", layout.frontRight, 0.075f, Amber);
            blinkR[1] = Lens("blink RR", "rearRight", layout.rearRight, 0.075f, Amber);
            blinkR[2] = Lens("repeater R", "sideRight", layout.sideRight, 0.065f, Amber);

            brakeOn = new GameObject("tail (braking)");
            brakeOn.transform.SetParent(transform, false);
            for (int side = 0; side < 2; side++)
            {
                GameObject lens = Lens("brake lens", side == 0 ? "brakeLeft" : "brakeRight", side == 0 ? layout.brakeLeft : layout.brakeRight, 0.095f, TailBright);
                if (lens == null) continue;
                lens.transform.SetParent(brakeOn.transform, true);
                lens.SetActive(true);
            }
            brakeOn.SetActive(false);
            Lights(layout, modelPath);
            GameObject reverse = Lens("reverse", "reverse", layout.reverse, 0.065f, Head);
            if (Controls != null) reverseLamp = reverse;   // other road users never reverse: theirs stays off
        }

        Transform lampParts;
        GameObject tailLit;                                                  // an imported car's tail lamps, shown when they are on
        readonly List<Renderer> heads = new List<Renderer>(), tails = new List<Renderer>();   // tails: only on the car built here
        int dipped = -1;                                                     // -1 not known, 0 running lights, 1 dipped beam

        /// <summary>Headlamps and tail lamps of an imported car. The models have no headlamp of their own to
        /// light, so that is a round glass laid on the headlamp's place (HeadLamps.json), or a lens beside the blinker for a model
        /// that is not listed there; the tail lamp is the brake lamp, dimmer.</summary>
        void Lights(SignalLayout layout, string modelPath)
        {
            var headRoot = new GameObject("head lamps"); headRoot.transform.SetParent(transform, false);
            tailLit = new GameObject("tail lamps"); tailLit.transform.SetParent(transform, false); tailLit.SetActive(false);
            heads.Clear(); tails.Clear(); dipped = -1;
            Mesh glass = HeadLampMesh(modelPath);
            if (glass != null)
            {
                var lamps = new GameObject("head"); lamps.transform.SetParent(headRoot.transform, false);
                lamps.transform.localPosition = Vector3.forward * CentreZ; lamps.transform.localScale = new Vector3(importedWidth, importedWidth, Length);
                lamps.AddComponent<MeshFilter>().sharedMesh = glass;
                var r = lamps.AddComponent<MeshRenderer>(); r.sharedMaterial = Flat(HeadDay); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; heads.Add(r);
            }
            else foreach (var front in new[] { layout.frontLeft, layout.frontRight })
            {
                GameObject lens = Lens("head", "head", front, 0.13f, HeadDay); if (lens == null) continue;
                lens.transform.localPosition -= new Vector3(Mathf.Sign(lens.transform.localPosition.x) * 0.13f, 0f, -0.012f);
                lens.transform.localScale = new Vector3(0.13f, 0.055f, 0.01f);
                lens.transform.SetParent(headRoot.transform, true); lens.SetActive(true); heads.Add(lens.GetComponent<Renderer>());
            }
            foreach (Transform lit in brakeOn.transform)
            {
                GameObject tail = Instantiate(lit.gameObject, lit.position, lit.rotation, tailLit.transform);
                tail.transform.localScale = lit.localScale;
                var tr = tail.GetComponent<Renderer>(); tr.sharedMaterial = Flat(TailEvening); tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        [System.Serializable] sealed class HeadLampFile { public HeadLampShape[] lamps = null; }

        /// <summary>The left headlamp of one model: its middle and the points round its edge, x, y, z each, as shares of the car's
        /// width, width and length like the signal sockets. Measured on the model's own surface, a little in front of it.</summary>
        [System.Serializable] sealed class HeadLampShape { public string model = ""; public float[] left = null; }

        static Dictionary<string, Mesh> headLamps;

        /// <summary>Both headlamps of a model as one mesh, or null when HeadLamps.json does not list it.</summary>
        static Mesh HeadLampMesh(string modelPath)
        {
            if (headLamps == null)
            {
                headLamps = new Dictionary<string, Mesh>();
                var json = Resources.Load<TextAsset>("DriveSim/Look/HeadLamps");
                var file = json == null ? null : JsonUtility.FromJson<HeadLampFile>(json.text);
                if (file != null && file.lamps != null) foreach (var lamp in file.lamps) headLamps[lamp.model] = Glasses(lamp);
            }
            Mesh m; return headLamps.TryGetValue(modelPath.Substring(modelPath.LastIndexOf('/') + 1), out m) ? m : null;
        }

        static Mesh Glasses(HeadLampShape lamp)
        {
            int n = lamp.left.Length / 3, rim = n - 1;
            var v = new Vector3[n * 2]; var normals = new Vector3[n * 2]; var colours = new Color[n * 2]; var tris = new int[rim * 6];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(lamp.left[i * 3], lamp.left[i * 3 + 1], lamp.left[i * 3 + 2]); v[n + i] = Vector3.Scale(v[i], new Vector3(-1f, 1f, 1f));
                normals[i] = normals[n + i] = Vector3.forward; colours[i] = colours[n + i] = Color.white;
            }
            // The points run from the car's left side over the top; seen from in front that is clockwise on the mirrored lamp only.
            for (int i = 0; i < rim; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % rim, t = i * 6;
                tris[t] = 0; tris[t + 1] = b; tris[t + 2] = a;
                tris[t + 3] = n; tris[t + 4] = n + a; tris[t + 5] = n + b;
            }
            var m = new Mesh { name = "head lamps " + lamp.model, hideFlags = HideFlags.DontSave, vertices = v, normals = normals, colors = colours, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Other road users have dipped beam and tail lights on when the weather or the dark asks for them; the learner's car as
        /// the learner has set them. Otherwise running lights: at the front only.</summary>
        void ShowLights(bool braking)
        {
            bool on = Controls != null ? Controls.LightsOn : LookDirector.NeedsLights;
            if (dipped != (on ? 1 : 0))
            {
                dipped = on ? 1 : 0;
                foreach (var r in heads) if (r != null) r.sharedMaterial = Flat(on ? Head : HeadDay);
                foreach (var r in tails) if (r != null) r.sharedMaterial = Flat(on ? TailEvening : TailDim);
            }
            if (tailLit != null && tailLit.activeSelf != (on && !braking)) tailLit.SetActive(on && !braking);   // braking: the bright lamp takes its place
        }

        static bool Socket(SignalSocket socket) { return socket != null && socket.normal.sqrMagnitude >= 0.01f; }

        Vector3 At(SignalSocket socket)
        {
            return Vector3.Scale(socket.position, new Vector3(importedWidth, importedWidth, Length)) + Vector3.forward * CentreZ;
        }

        /// <summary>A lamp of an imported car, off until it is lit: the model's own part "lamp brakeLeft" and so on when it
        /// has one, so the real shape of the lamp lights up, and otherwise a small plate at the socket.</summary>
        GameObject Lens(string name, string part, SignalSocket socket, float size, Color colour)
        {
            foreach (var r in lampParts.GetComponentsInChildren<Renderer>(true))
                if (r.name == "lamp " + part)
                {
                    r.sharedMaterial = Flat(colour);
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.gameObject.SetActive(false);
                    return r.gameObject;
                }
            if (!Socket(socket)) return null;
            Vector3 normal = new Vector3(socket.normal.x / importedWidth, socket.normal.y / importedWidth, socket.normal.z / Length).normalized;
            Vector3 centre = At(socket);
            var lens = Lamp(name, centre + normal * 0.003f, new Vector3(size, 0.028f, 0.004f), colour);
            lens.transform.localRotation = Quaternion.LookRotation(normal);
            lens.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lens.SetActive(false);
            return lens;
        }

        bool TryBuildImportedBody(out string modelPath)
        {
            modelPath = null;
            GameObject asset;
            if (Controls != null)
                asset = Resources.Load<GameObject>(LocalVehicles + "/" + LearnerModel + "/" + LearnerModel);
            else
            {
                if (!Application.isPlaying) return false;
                asset = trafficModel;
            }
            if (asset == null) return false;
            modelPath = (Controls != null ? LocalVehicles : trafficPath) + "/" + asset.name;
            if (Controls == null) FitTo(modelPath);
            importedWidth = 0f;   // keep the model's own proportions
            return LocalDriveSimModel.Place(asset, modelPath, transform,
                Vector3.forward * CentreZ, Quaternion.identity, ref importedWidth, Length, Paint, Hash(transform.parent != null ? transform.parent.name : name, 43));
        }

        /// <summary>A model of traffic is drawn as long as the real thing, not stretched to one length for all. A van,
        /// lorry or bus keeps its front where the simulation has it (3.6 m ahead of the origin); a car keeps its middle.</summary>
        void FitTo(string modelPath)
        {
            float real = LocalDriveSimModel.LengthOf(modelPath);
            if (real > 0f && kind.Length == 0) Length = real;
        }

        void ShowOriginalWheels(bool visible)
        {
            if (transform.parent == null) return;
            foreach (Transform child in transform.parent)
                if (child.name == "WheelFL" || child.name == "WheelFR" || child.name == "WheelRL" || child.name == "WheelRR")
                    child.gameObject.SetActive(visible);
        }

        /// <summary>Other road users: the indicator the sim says this car shows (NpcState.Turn). Set by the runner.</summary>
        [System.NonSerialized] public Indicator Signal;
        /// <summary>Other road users: slowing down or held at a stop, so the brake lights are on. Set by the runner.</summary>
        [System.NonSerialized] public bool Braking;
        bool brakeShown;
        Indicator shown = (Indicator)(-1); bool flashOn;

        void Update()
        {
            // TrackRunner creates the whole town's traffic up front, then enables cars only when they are nearby.
            // Instantiate detailed meshes on the first visible frame instead of for every parked or distant car.
            if (Application.isPlaying && Controls == null && !trafficVisualReady)
            {
                if (!MayBuild()) return;
                trafficVisualReady = true;
                if (kind.Length > 0)
                {
                    trafficPath = Cc0Vehicles;
                    trafficModel = Resources.Load<GameObject>(Cc0Vehicles + "/" + kind + "-a/" + kind + "-a");
                    if (trafficModel == null) Debug.LogError("No model for a " + kind + " under Resources/" + Cc0Vehicles);
                    else Rebuild();
                }
                else { PickTrafficModel(); Rebuild(); }   // without a model: the body built in code
            }
            Indicator ind = Controls != null ? Controls.Indicator : Signal;
            bool braking = Controls != null ? Controls.Current.Brake > 0.05 || Controls.InstructorBraking : Braking;
            ShowLights(braking);
            if (braking != brakeShown)
            {
                brakeShown = braking;
                if (brakeOn != null) brakeOn.SetActive(braking);
                if (brakeOff != null) brakeOff.SetActive(!braking);
            }
            if (Controls != null)
            {
                if (reverseLamp != null && reverseLamp.activeSelf != Controls.Reverse) reverseLamp.SetActive(Controls.Reverse);
            }
            bool flash = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;   // same rate as the on-screen blinker
            if (ind == shown && flash == flashOn) return;                 // nothing changed: leave the materials alone
            shown = ind; flashOn = flash;
            ShowBlinkers(blinkL, ind == Indicator.Left && flash);
            ShowBlinkers(blinkR, ind == Indicator.Right && flash);
        }

        const int NewPerFrame = 6;
        static int buildFrame, builtNow, heldBack = -10;
        /// <summary>A few new cars a frame: a whole street of them at once is a visible stop.</summary>
        static bool MayBuild()
        {
            if (buildFrame != Time.frameCount) { buildFrame = Time.frameCount; builtNow = 0; }
            if (builtNow >= NewPerFrame) { heldBack = Time.frameCount; return false; }
            builtNow++; return true;
        }
        /// <summary>Some cars in view are still waiting for their bodies.</summary>
        public static bool StillBuilding { get { return Time.frameCount - heldBack <= 1; } }

        /// <summary>Throws away whatever the prefab was drawn with, so copies of it are light. The body comes back when the
        /// car is first near.</summary>
        public void Strip() { for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject); }

        void ShowBlinkers(GameObject[] lamps, bool on)
        {
            if (importedSignals)
            {
                foreach (var lamp in lamps) if (lamp != null) lamp.SetActive(on);
                return;
            }
            Material material = Flat(on ? Amber : AmberOff);
            foreach (var lamp in lamps) if (lamp != null) lamp.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>A van, lorry or bus of the town's traffic. Same origin as a car: on the road, with the front 3.6 m
        /// ahead, so the simulation's reference point and gaps work unchanged.</summary>
        public static CarBody BuildLarge(string id, string kind, float length, Transform parent)
        {
            var root = new GameObject("npc:" + id);
            root.transform.SetParent(parent, false);
            var go = new GameObject(kind);
            go.SetActive(false);   // so that OnEnable sees the fields below
            go.transform.SetParent(root.transform, false);
            var body = go.AddComponent<CarBody>();
            body.kind = kind;
            body.Length = length;
            body.CentreZ = 3.6f - length * 0.5f;
            go.SetActive(true);
            return body;
        }

        /// <summary>One of the local car models of this car's shape, picked from its id: same id, same car, every run.</summary>
        bool PickTrafficModel()
        {
            if (trafficModels == null)
                trafficModels = System.Array.FindAll(Resources.LoadAll<GameObject>(LocalVehicles), a => a.name != LearnerModel);
            var fit = new List<GameObject>();
            string shape = Shape.ToString().ToLowerInvariant();
            foreach (var a in trafficModels)
                if (LocalDriveSimModel.ShapeOf(LocalVehicles + "/" + a.name) == shape)
                    for (int n = LocalDriveSimModel.ShareOf(LocalVehicles + "/" + a.name); n > 0; n--) fit.Add(a);
            if (fit.Count == 0) fit.AddRange(trafficModels);
            if (fit.Count == 0) return false;
            trafficPath = LocalVehicles;
            trafficModel = fit[Hash(transform.parent != null ? transform.parent.name : name, 41) % fit.Count];
            return true;
        }

        static int Hash(string id, int by)
        {
            int h = 29; unchecked { foreach (char c in id ?? "") h = h * by + c; }
            return h & 0x7fffffff;
        }

        /// <summary>A traffic colour for another road user, picked from its id: same id, same colour, every run.
        /// Common car colours, so the street looks like a street.</summary>
        /// <summary>A body shape for another road user, picked from its id like its colour.</summary>
        public static Style TrafficShape(string id)
        {
            int h = 23; unchecked { foreach (char c in id ?? "") h = h * 37 + c; }
            return (Style)((h & 0x7fffffff) % 3);
        }

        public static Color TrafficColour(string id)
        {
            // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
            Color[] palette =
            {
                new Color(0.87f, 0.89f, 0.90f), new Color(0.12f, 0.15f, 0.20f), new Color(0.57f, 0.62f, 0.68f), new Color(0.31f, 0.29f, 0.39f),
                new Color(0.68f, 0.15f, 0.18f), new Color(0.25f, 0.42f, 0.32f), new Color(0.82f, 0.78f, 0.69f), new Color(0.39f, 0.43f, 0.48f),
            };
            // ---- END LOOK
            int h = 17; unchecked { foreach (char c in id ?? "") h = h * 31 + c; }
            return palette[(h & 0x7fffffff) % palette.Length];
        }

        // ---- building

        void Detail(string name, Vector3 centre, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(transform, false);
            go.transform.localPosition = centre;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = Lit(c);
        }

        // A Swedish plate: white with the blue EU band on the left, and three letters, three digits. Every text has a V,
        // a letter that ordinary Swedish plates never use, so no ordinary registration ends up in the game.
        void Plate(Vector3 centre, float yaw)
        {
            var plate = new GameObject("plate");
            plate.transform.SetParent(transform, false);
            plate.transform.localPosition = centre;
            plate.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            Sub(plate.transform, new Vector3(0, 0, 0), new Vector3(0.52f, 0.11f, 0.01f), Flat(new Color(0.96f, 0.96f, 0.94f)));
            // Blue at the left end as it is read: the plate faces +z, so that is +x.
            Sub(plate.transform, new Vector3(0.235f, 0, 0.002f), new Vector3(0.05f, 0.11f, 0.008f), Flat(new Color(0.0f, 0.2f, 0.6f)));
            // Lettered in strokes, not a TextMesh: the font's own shader draws over everything, so the far plate showed
            // through the car, backwards.
            var t = new GameObject("plate text").transform;
            t.SetParent(plate.transform, false);
            t.localPosition = new Vector3(-0.02f, 0, 0.0075f);
            t.localRotation = Quaternion.Euler(0, 180f, 0);   // strokes face -z; the plate faces +z
            var ink = new ShapeSink();
            const float w = 0.036f, h = 0.068f, step = 0.056f;
            string text = PlateText();
            for (int k = 0; k < text.Length; k++)
                ink.Strokes(Flat(new Color(0.08f, 0.08f, 0.08f)), text[k] >= '0' && text[k] <= '9' ? TrackView.Digits[text[k] - '0'] : PlateLetters[text[k]], new Vector3(-3f * step - w * 0.5f + (k < 3 ? k : k + 1) * step, -h * 0.5f, 0f), w, h, 0.0095f);
            ink.Flush(t);
        }

        static readonly string[] PlateSeries =
        {
            "DVK", "KVT", "MVR", "RVK", "TVH", "HVD", "LVN", "NVB", "BVK", "PVL", "FVR", "JVD", "VKR", "VLM", "VTN", "VDH",
        };

        /// <summary>The learner's car is DRV516. Another road user's plate comes from its id: the same one every run.</summary>
        string PlateText()
        {
            if (Controls != null) return "DRV516";
            string id = transform.parent != null ? transform.parent.name : name;
            return PlateSeries[Hash(id, 43) % PlateSeries.Length] + (100 + Hash(id, 47) % 900);
        }

        static readonly Dictionary<char, float[][]> PlateLetters = new Dictionary<char, float[][]>
        {
            { 'B', new[] { new float[] { 0, 0, 0, 1, .8f, 1, .9f, .75f, .8f, .5f, 0, .5f }, new float[] { .8f, .5f, 1, .25f, .8f, 0, 0, 0 } } },
            { 'D', new[] { new float[] { 0, 0, 0, 1, .6f, 1, 1, .7f, 1, .3f, .6f, 0, 0, 0 } } },
            { 'F', new[] { new float[] { 0, 0, 0, 1, 1, 1 }, new float[] { 0, .5f, .8f, .5f } } },
            { 'H', new[] { new float[] { 0, 0, 0, 1 }, new float[] { 1, 0, 1, 1 }, new float[] { 0, .5f, 1, .5f } } },
            { 'J', new[] { new float[] { 1, 1, 1, .25f, .7f, 0, .3f, 0, 0, .25f } } },
            { 'K', new[] { new float[] { 0, 0, 0, 1 }, new float[] { 1, 1, 0, .45f }, new float[] { .3f, .62f, 1, 0 } } },
            { 'L', new[] { new float[] { 0, 1, 0, 0, 1, 0 } } },
            { 'M', new[] { new float[] { 0, 0, 0, 1, .5f, .4f, 1, 1, 1, 0 } } },
            { 'N', new[] { new float[] { 0, 0, 0, 1, 1, 0, 1, 1 } } },
            { 'P', new[] { new float[] { 0, 0, 0, 1, 1, 1, 1, .5f, 0, .5f } } },
            { 'R', new[] { new float[] { 0, 0, 0, 1, 1, 1, 1, .5f, 0, .5f }, new float[] { .4f, .5f, 1, 0 } } },
            { 'T', new[] { new float[] { 0, 1, 1, 1 }, new float[] { .5f, 1, .5f, 0 } } },
            { 'V', new[] { new float[] { 0, 1, .5f, 0, 1, 1 } } },
        };

        void Sub(Transform parent, Vector3 pos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Part(string name, Mesh m, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, CentreZ);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        GameObject Lamp(string name, Vector3 centre, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(transform, false);
            go.transform.localPosition = centre;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>(); r.sharedMaterial = Flat(c); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // unlit: lamps glow in shade too
            return go;
        }

        /// <summary>Facet a convex profile across its width, with inset side-cap edges. Keeps the same extents.</summary>
        static Mesh Extrude(Vector2[] prof, float width, float bevel)
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var t = new System.Collections.Generic.List<int>();
            float hx = width * 0.5f;
            bevel = Mathf.Min(bevel, hx * 0.25f);
            Vector2 centre = Vector2.zero;
            foreach (var p in prof) centre += p;
            centre /= prof.Length;
            Vector3 interior = new Vector3(0f, centre.y, centre.x);
            System.Action<Vector3, Vector3, Vector3> tri = (a, b, c) =>
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - interior) < 0f)
                { Vector3 swap = b; b = c; c = swap; }
                int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(i); t.Add(i + 1); t.Add(i + 2);
            };
            Vector3[,] ring = new Vector3[4, prof.Length];
            for (int j = 0; j < prof.Length; j++)
            {
                Vector2 p = prof[j];
                // An inset side cap uses a small distance relative to the profile's height, not its length.
                Vector2 delta = centre - p;
                Vector2 inset = p + (delta.sqrMagnitude > 1e-8f ? delta.normalized * bevel : Vector2.zero);
                ring[0, j] = new Vector3(-hx, inset.y, inset.x);
                ring[1, j] = new Vector3(-hx + bevel, p.y, p.x);
                ring[2, j] = new Vector3(hx - bevel, p.y, p.x);
                ring[3, j] = new Vector3(hx, inset.y, inset.x);
            }
            for (int j = 1; j + 1 < prof.Length; j++)
            { tri(ring[0, 0], ring[0, j], ring[0, j + 1]); tri(ring[3, 0], ring[3, j], ring[3, j + 1]); }
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < prof.Length; j++)
                {
                    int k = (j + 1) % prof.Length;
                    tri(ring[i, j], ring[i, k], ring[i + 1, k]);
                    tri(ring[i, j], ring[i + 1, k], ring[i + 1, j]);
                }
            var m = new Mesh { name = "DriveSim bevelled car part" };
            m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ---- materials (shared across all cars)

        static readonly System.Collections.Generic.Dictionary<Color, Material> lit = new System.Collections.Generic.Dictionary<Color, Material>();
        static readonly System.Collections.Generic.Dictionary<Color, Material> flat = new System.Collections.Generic.Dictionary<Color, Material>();

        static Material Lit(Color c) { return Get(lit, c, "Lit"); }
        static Material Flat(Color c) { return Get(flat, c, "Unlit"); }

        static Material Get(System.Collections.Generic.Dictionary<Color, Material> cache, Color c, string kind)
        {
            Material m;
            if (cache.TryGetValue(c, out m) && m != null) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(srp ? "Universal Render Pipeline/" + kind : kind == "Lit" ? "Standard" : "Unlit/Color");
            if (s == null) s = Shader.Find("Standard");
            if (kind == "Unlit")
            {
                // Lamps that are lit shine (LookMat.Lamp); a dim tail lamp, a blinker that is off and a number plate are paint.
                bool lamp = c == TailBright || c == Amber || c == Head || c == ReverseWhite || c == TailEvening || c == HeadDay;
                m = lamp ? LookMat.Lamp(c, c == HeadDay ? 1f : c == TailEvening ? 1.25f : 2.4f, 0.5f, false) : LookMat.Paint("CarBody Unlit");
                if (m != null) { m.color = c; cache[c] = m; return m; }
            }
            m = kind == "Lit" && c != Glass ? LookMat.Body("CarBody Lit", c, null, 0f, 0f, 0f, 0f, c == Trim || c == Satin ? 0f : 1f, 1f, true) : null;
            if (m == null) m = new Material(s) { name = "CarBody " + kind, hideFlags = HideFlags.DontSave, color = c };
            if (kind == "Lit")
            {
                VisualLook.Matte(m, c == Glass ? 0.72f : c == Trim ? 0.22f : 0.46f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", c == Satin ? 0.45f : 0.06f);
            }
            cache[c] = m;
            return m;
        }
    }
    /// <summary>A mesh made for one object, thrown away with it.</summary>
    sealed class OwnMesh : MonoBehaviour { public Mesh Mesh; void OnDestroy() { if (Mesh != null) { if (Application.isPlaying) Destroy(Mesh); else DestroyImmediate(Mesh); } } }

    // User-supplied meshes live in the local, ignored Prefabs/Resources directory.
    static class LocalDriveSimModel
    {
        [System.Serializable]
        sealed class Look
        {
            public Surface[] surfaces = null;
            public string shape = "";            // the CarBody.Style it stands in for, in lower case
            public int share = 1;                // how common it is among the models of that shape
            public float length = 0f;            // the real length, metres
            public string[] variants = null;     // textures that may stand in for the first one: other paint
        }

        [System.Serializable]
        sealed class Surface
        {
            public string id = "", texture = "";
            public float r = 1f, g = 1f, b = 1f, a = 1f, metallic = 0f, smoothness = 0.25f;
            public bool paint = false, transparent = false;
        }

        static readonly Dictionary<string, Dictionary<string, Material>> Looks = new Dictionary<string, Dictionary<string, Material>>();

        public static bool Place(GameObject asset, string path, Transform parent, Vector3 centre,
            Quaternion facing, float width, float length, Color? paint = null)
        {
            return Place(asset, path, parent, centre, facing, ref width, length, paint);
        }

        static readonly Dictionary<string, Look> Files = new Dictionary<string, Look>();

        static Look Read(string path)
        {
            if (Files.TryGetValue(path, out var look)) return look;
            var json = Resources.Load<TextAsset>(path + "/look");
            look = json == null ? null : JsonUtility.FromJson<Look>(json.text);
            Files[path] = look;
            return look;
        }

        public static float LengthOf(string path) { return Read(path)?.length ?? 0f; }
        public static string ShapeOf(string path) { return Read(path)?.shape ?? ""; }
        public static int ShareOf(string path) { return Mathf.Max(1, Read(path)?.share ?? 1); }

        static readonly string[] WheelNames = { "wheel frontLeft", "wheel frontRight", "wheel rearLeft", "wheel rearRight" };

        /// <summary>A hub for each wheel of a placed model, in the order of WheelNames, with the wheel under it: turn the
        /// hub to steer and its only child to roll. Null when the model's wheels are not parts of their own.</summary>
        public static Transform[] Hubs(Transform root)
        {
            if (root == null) return null;
            var hubs = new Transform[WheelNames.Length];
            var found = new Renderer[WheelNames.Length];
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                int n = System.Array.IndexOf(WheelNames, r.name);
                if (n >= 0) found[n] = r;
            }
            if (System.Array.IndexOf(found, null) >= 0) return null;
            for (int i = 0; i < found.Length; i++)
            {
                hubs[i] = new GameObject("hub " + WheelNames[i]) { hideFlags = HideFlags.DontSave }.transform;
                hubs[i].SetParent(root, false);
                hubs[i].position = found[i].localToWorldMatrix.MultiplyPoint3x4(found[i].localBounds.center);
                var roll = new GameObject("roll") { hideFlags = HideFlags.DontSave }.transform;
                roll.SetParent(hubs[i], false);
                found[i].transform.SetParent(roll, true);
            }
            return hubs;
        }

        /// <summary>Three versions of the same body, named near, mid and far: the lighter ones take over with distance.
        /// Wheels that turn belong to the near one; further away they are part of the body. Lamps are parts of their own and are shown at any distance.</summary>
        static void Distances(GameObject root, Renderer[] renderers)
        {
            Renderer near = null, mid = null, far = null;
            var close = new List<Renderer>();
            foreach (Renderer r in renderers)
            {
                if (r.name == "near") { near = r; close.Add(r); }
                else if (System.Array.IndexOf(WheelNames, r.name) >= 0) close.Add(r);
                else if (r.name == "mid") mid = r;
                else if (r.name == "far") far = r;
            }
            if (near == null || mid == null || far == null) return;
            var group = root.AddComponent<LODGroup>();
            // Shares of the screen's height. Never culled here: the runner hides what is beyond the drawing distance.
            group.SetLODs(new[] { new LOD(0.16f, close.ToArray()), new LOD(0.04f, new[] { mid }), new LOD(0f, new[] { far }) });
            group.RecalculateBounds();
        }

        /// <summary>Width 0: one scale all round, from the length; `width` comes back as the width that gave. A car's
        /// bounds are as wide as its door mirrors, so fitting them to the body's width made it narrow and low.</summary>
        public static bool Place(GameObject asset, string path, Transform parent, Vector3 centre,
            Quaternion facing, ref float width, float length, Color? paint, int pick = 0)
        {
            var root = new GameObject(asset.name) { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(parent, false);
            var model = Object.Instantiate(asset, root.transform, false);
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                if (Application.isPlaying) Object.Destroy(root); else Object.DestroyImmediate(root);
                return false;
            }

            var bounds = new Bounds();
            bool first = true;
            foreach (Renderer renderer in renderers)
            {
                Bounds local = renderer.localBounds;
                Matrix4x4 toRoot = root.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 p = toRoot.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z));
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            if (bounds.size.x < 0.0001f || bounds.size.z < 0.0001f)
            {
                if (Application.isPlaying) Object.Destroy(root); else Object.DestroyImmediate(root);
                return false;
            }
            if (width <= 0f) width = bounds.size.x * length / bounds.size.z;
            Vector3 scale = new Vector3(width / bounds.size.x, width / bounds.size.x, length / bounds.size.z);
            Vector3 foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            root.transform.localRotation = facing;
            root.transform.localScale = scale;
            root.transform.localPosition = centre - facing * Vector3.Scale(foot, scale);
            ApplyLook(path, renderers, paint, pick);
            Distances(root, renderers);
            return true;
        }

        /// <summary>The model's own paint, or the asked-for one where the model is recoloured or names no paint.</summary>
        public static Color PaintOf(string path, Color asked)
        {
            var look = Read(path);
            if (look?.surfaces != null)
                foreach (Surface s in look.surfaces)
                    if (!s.paint && s.texture.Length == 0 && s.id.EndsWith("paint", System.StringComparison.Ordinal)) return new Color(s.r, s.g, s.b);
            return asked;
        }

        static void ApplyLook(string path, Renderer[] renderers, Color? paint, int pick)
        {
            Look look = Read(path);
            string first = look?.variants != null && look.variants.Length > 0 ? look.variants[0] : null;
            string wears = first == null ? null : look.variants[pick % look.variants.Length];
            bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            string key = path + (paint.HasValue ? ColorUtility.ToHtmlStringRGBA(paint.Value) : "") + wears + urp;
            if (!Looks.TryGetValue(key, out var materials))
            {
                materials = new Dictionary<string, Material>();
                Looks[key] = materials;
                var shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
                if (shader == null || look?.surfaces == null) return;
                foreach (Surface s in look.surfaces)
                {
                    bool recolour = s.paint && paint.HasValue, inside = s.id.EndsWith("inside", System.StringComparison.Ordinal) || s.id.EndsWith("seat", System.StringComparison.Ordinal), glossy = s.smoothness >= 0.5f;
                    Color colour = recolour ? paint.Value : new Color(s.r, s.g, s.b, s.a);
                    // Glass stays with Standard, and so does a mirror. The rest is paint, rubber and plastic that stands out in the street.
                    Material m = s.transparent || s.metallic > 0.6f ? null : LookMat.Body(s.id, colour, null, 0f, 0f, 0.002f, 0f, glossy && !inside ? 1f : 0f, inside ? 0f : 1f, !inside);
                    if (m == null) m = new Material(shader) { name = s.id, hideFlags = HideFlags.DontSave, color = colour };
                    m.SetFloat("_Metallic", s.metallic);
                    m.SetFloat(urp ? "_Smoothness" : "_Glossiness", s.smoothness);
                    if (!recolour && s.texture.Length > 0) 
                        m.mainTexture = Resources.Load<Texture2D>(path + "/" + (s.texture == first ? wears : s.texture));
                    if (m.HasProperty("_Bump")) m.SetFloat("_Bump", m.mainTexture != null ? 0.002f : 0f);
                    if (s.transparent)
                    {
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.SetFloat(urp ? "_Surface" : "_Mode", urp ? 1f : 2f);
                        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        m.SetInt("_ZWrite", 0);
                        // A build only keeps this kind of the Standard shader because Resources/DriveSim/CarGlass.mat uses it;
                        // without that material every window is drawn solid.
                        m.EnableKeyword(urp ? "_SURFACE_TYPE_TRANSPARENT" : "_ALPHABLEND_ON");
                        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    }
                    materials[s.id] = m;
                }
            }
            foreach (Renderer renderer in renderers)
            {
                Material[] slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] != null && materials.TryGetValue(slots[i].name, out var m)) slots[i] = m;
                renderer.sharedMaterials = slots;
            }
        }
    }
}
