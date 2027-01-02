// A person on the street who looks alive (Kirill, 2026-12-10: "kan du göra människorna lite levande"; 2026-12-23: more
// realistic). The body is one of the CC0 people under Assets/ThirdParty/Mint/.../People: a skinned mesh with the joints
// named below, in three versions that take over from each other with distance. How it moves is PeopleMotion. Two things
// are worked out from the body itself, so that they hold for any height: how far a stride carries it (so feet do not
// skate) and how high the hips are at every moment (so the lower foot is always on the ground).
//
// Who somebody is - body, clothes, height, way of walking - is picked from their id, so the same person looks the same
// every run. Cosmetic only: the simulation knows a point, a heading and whether they are crossing.
//
// If the models are missing or cannot be read, people are built from simple shapes instead: whoever is on a crossing
// must be visible, always.
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class PedestrianFigure : MonoBehaviour
    {
        const string Folder = "DriveSim/CC0/People/";
        /// <summary>One entry per body. Old and child change how they move; share is how common they are.</summary>
        struct Body { public string Name; public bool Old, Child, InCar; public int Share, Clothes; }
        static readonly Body[] Bodies =
        {
            new Body { Name = "man-a", Share = 3, Clothes = 2 }, new Body { Name = "man-b", Share = 3, Clothes = 2 }, new Body { Name = "man-c", Share = 3, Clothes = 1, Old = true },
            new Body { Name = "man-d", Share = 3, Clothes = 2 }, new Body { Name = "man-e", Share = 4, Clothes = 2 }, new Body { Name = "man-f", Share = 2, Clothes = 1 },
            new Body { Name = "man-g", Share = 2, Clothes = 2 }, new Body { Name = "man-h", Share = 2, Clothes = 1 }, new Body { Name = "man-i", Share = 4, Clothes = 2 },
            new Body { Name = "woman-a", Share = 5, Clothes = 2 }, new Body { Name = "woman-b", Share = 5, Clothes = 2 }, new Body { Name = "woman-c", Share = 6, Clothes = 2 },
            new Body { Name = "woman-e", Share = 4, Clothes = 1 }, new Body { Name = "woman-f", Share = 4, Clothes = 1 }, new Body { Name = "child-a", Share = 3, Clothes = 2, Child = true },
            // The two in the learner's car: seen from half a metre, so in one fine version only, and never on the pavement (share 0).
            new Body { Name = "instructor", Clothes = 1, InCar = true }, new Body { Name = "learner", Clothes = 1, InCar = true },
        };

        // ---- the joints. Children turn with their parents; every one is optional.
        enum J { Hips, Spine, Chest, Head, ArmL, ForeL, ArmR, ForeR, ThighL, ShinL, FootL, ThighR, ShinR, FootR, Count }
        static readonly string[] Names = { "hips", "spine", "chest", "head", "armL", "foreL", "armR", "foreR", "thighL", "shinL", "footL", "thighR", "shinR", "footR" };
        readonly Transform[] joint = new Transform[(int)J.Count];
        readonly Quaternion[] rest = new Quaternion[(int)J.Count], axes = new Quaternion[(int)J.Count];   // axes: the joint's own, at rest, seen from the figure
        Transform bodyRoot, handset; Vector3 bodyRest;   // handset: the phone of somebody who looks at one while walking
        // Legs at rest, metres in the figure's own space: hip to knee, knee to ankle, ankle to heel and toes (forward, up).
        struct Leg { public Vector2 Thigh, Shin, Heel, Toe; public float HipY; }
        Leg legL, legR;
        // How far the ground goes by per stride at each moment of a step, metres: what keeps the carrying foot where it stands.
        const int Moments = 20;
        readonly float[] ground = new float[Moments + 1];
        float hangL, hangR;

        MotionStyle style;
        float phase, walk, look, lookTo, nod, nextLook, phone, reach = 1f, speed;
        Vector3 lastPos; float lastYaw; bool primed;

        /// <summary>What they are doing, as far as the head is concerned.</summary>
        public enum Doing { Strolling, AboutToCross, Crossing }

        static uint Hash(string id) { uint h = 2166136261; unchecked { foreach (char ch in id) h = (h ^ ch) * 16777619; } return h; }

        /// <summary>Which body and clothes this person has. Figures with the same look can stand in for each other.</summary>
        public static int LookOf(string id)
        {
            int total = 0; foreach (var b in Bodies) total += b.Share;
            uint h = Hash(id); int n = (int)((h >> 7) % (uint)total);
            for (int i = 0; i < Bodies.Length; i++) { n -= Bodies[i].Share; if (n < 0) return i * 4 + (int)((h >> 19) % (uint)Bodies[i].Clothes); }
            return 0;
        }

        /// <summary>A child, in one of its sets of clothes: two next to each other are dressed differently.</summary>
        public static int ChildLook(int n)
        {
            for (int i = 0; i < Bodies.Length; i++) if (Bodies[i].Child) return i * 4 + n % Bodies[i].Clothes;
            return 0;
        }

        /// <summary>A body with this look, for whoever needs it: see Become.</summary>
        public static PedestrianFigure Build(int look, Transform parent)
        {
            var b = Bodies[look / 4];
            var root = new GameObject("pedestrian " + b.Name) { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(parent, false);
            var f = root.AddComponent<PedestrianFigure>();
            f.bodyRoot = new GameObject("body").transform; f.bodyRoot.SetParent(root.transform, false);
            if (!f.Dress(b, look % 4)) f.Simple(look, b);
            f.Measure();
            return f;
        }

        Renderer[] drawn;
        /// <summary>Is any camera, a mirror's too, drawing this figure or its shadow?</summary>
        public bool Seen
        {
            get
            {
                if (drawn == null) drawn = GetComponentsInChildren<Renderer>(true);
                foreach (var r in drawn) if (r != null && r.isVisible) return true;
                return false;
            }
        }

        /// <summary>From now on this figure is that person: their height and their way of walking.</summary>
        public void Become(string id, int look)
        {
            uint h = Hash(id) ^ 0x9e3779b9u;
            System.Func<int, int> pick = n => { unchecked { h = h * 1103515245 + 12345; } return (int)((h >> 8) % (uint)n); };
            var b = Bodies[look / 4];
            transform.localScale = Vector3.one * (0.96f + pick(9) * 0.01f);
            style = MotionStyle.Of(pick, b.Old, b.Child);
            phase = pick(100) * 0.01f; walk = 0f; this.look = lookTo = nod = phone = 0f; nextLook = 0f; primed = false; speed = 0f;
        }

        // ---- the models

        static readonly Dictionary<string, Material> Clothes = new Dictionary<string, Material>();
        static bool toldMissing;

        bool Dress(Body b, int clothes)
        {
            string path = Folder + b.Name + "/" + b.Name;
            var asset = Resources.Load<GameObject>(path);
            var texture = Resources.Load<Texture2D>(clothes == 0 ? path : path + "_" + (clothes + 1));
            if (asset == null || texture == null) { Missing(path, "not found"); return false; }
            var model = Instantiate(asset, bodyRoot, false);
            var animator = model.GetComponent<Animator>(); if (animator != null) Destroy(animator);
            Transform hand = null;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                for (int i = 0; i < Names.Length; i++) if (t.name == Names[i]) joint[i] = t;
                if (t.name == "handR") hand = t;
            }
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skins.Length < (b.InCar ? 1 : 3) || System.Array.IndexOf(joint, null) >= 0) { Missing(path, "has " + skins.Length + " skinned meshes, or a joint is missing"); Destroy(model); System.Array.Clear(joint, 0, joint.Length); return false; }

            Material m;
            if (!Clothes.TryGetValue(texture.name, out m) || m == null)
            {
                bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                m = LookMat.Body(texture.name, Color.white, texture, 0.14f, 0f, 0.006f, b.InCar ? 0f : 1f, 0f, 0f, !b.InCar);
                if (m == null) m = new Material(Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard")) { name = texture.name, hideFlags = HideFlags.DontSave, mainTexture = texture, color = Color.white };
                VisualLook.Matte(m, 0.14f);
                Clothes[texture.name] = m;
            }
            // Three versions, as the cars have. Heights are shares of the screen's height: about 13 and 40 m away.
            bool mobile = Application.isMobilePlatform; Renderer near = null, mid = null, far = null;
            foreach (var s in skins)
            {
                s.sharedMaterial = m; s.updateWhenOffscreen = false; s.skinnedMotionVectors = false;
                if (s.name.StartsWith("near")) near = s; else if (s.name.StartsWith("mid")) mid = s; else far = s;
                s.shadowCastingMode = s == far && mobile ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                s.quality = s == far ? SkinQuality.Bone2 : SkinQuality.Auto;
            }
            Renderer held = hand != null ? Handset(hand) : null;   // too small to see from further off
            if (near != null && mid != null && far != null)
            {
                var group = gameObject.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(0.13f, held != null ? new[] { near, held } : new[] { near }), new LOD(0.042f, new[] { mid }), new LOD(0f, new[] { far }) });
                group.RecalculateBounds();
            }
            // Which way the file's front points depends on who wrote it and who reads it: the person's own left is at -x.
            Vector3 across = At(J.ThighL) - At(J.ThighR); across.y = 0f;
            bodyRoot.localRotation = Quaternion.FromToRotation(across.normalized, Vector3.left);
            // FromToRotation of exactly opposite directions may pick any axis; only turning on the spot is right here.
            if (Vector3.Dot(bodyRoot.localRotation * Vector3.up, Vector3.up) < 0.99f) bodyRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
            if (handset != null)
            {
                // The arm hangs here. With the forearm raised to look at the phone, what faces forward now faces the eyes.
                float size = At(J.Head).y / 1.5f;
                handset.position = transform.TransformPoint(transform.InverseTransformPoint(hand.position) + new Vector3(-0.015f, -0.085f, 0.04f) * size);
                handset.rotation = transform.rotation;
            }
            return true;
        }

        static Mesh handsetMesh; static Material handsetMaterial;

        Renderer Handset(Transform hand)
        {
            if (handsetMesh == null)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube); handsetMesh = c.GetComponent<MeshFilter>().sharedMesh;
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            if (handsetMaterial == null)
            {
                bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                handsetMaterial = new Material(Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard")) { name = "handset", hideFlags = HideFlags.DontSave, color = new Color(0.05f, 0.05f, 0.06f) };
            }
            var g = new GameObject("handset"); handset = g.transform; handset.SetParent(hand, false);
            Vector3 s = hand.lossyScale; handset.localScale = new Vector3(0.072f / s.x, 0.148f / s.y, 0.009f / s.z);
            g.AddComponent<MeshFilter>().sharedMesh = handsetMesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = handsetMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            g.SetActive(false);
            return r;
        }

        static void Missing(string path, string why)
        {
            if (!toldMissing) Debug.LogWarning("PedestrianFigure: " + path + " " + why + "; people are drawn as simple shapes.");
            toldMissing = true;
        }

        Vector3 At(J j) { return transform.InverseTransformPoint(joint[(int)j].position); }

        /// <summary>Remember how the joints lie at rest, and what the legs measure. The figure stands at the origin of its
        /// own space, unturned relative to it, when this runs.</summary>
        void Measure()
        {
            Quaternion toFigure = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < joint.Length; i++) { rest[i] = joint[i].localRotation; axes[i] = toFigure * joint[i].rotation; }
            bodyRest = bodyRoot.localPosition;
            legL = LegOf(J.ThighL, J.ShinL, J.FootL); legR = LegOf(J.ThighR, J.ShinR, J.FootR);
            // The models stand with their arms a little out. Walking people let them hang closer.
            hangL = Mathf.Clamp(Out(J.ArmL, J.ForeL) - 9f, 0f, 14f); hangR = Mathf.Clamp(Out(J.ArmR, J.ForeR) - 9f, 0f, 14f);
            // While a foot carries, it stays put and the body moves past it. How fast the walk goes on is worked out from that,
            // moment by moment over one step (half a stride), so feet do not slide. Kept within bounds near the changes of foot.
            const float from = 0.1f, to = 0.48f, d = 0.02f;
            float stride = Mathf.Max(0.3f, (Under(legL, from) - Under(legL, to)) / (to - from));
            for (int i = 0; i <= Moments; i++)
            {
                float at = 0.05f + 0.5f * (i % Moments) / Moments;   // the left foot carries from just after its heel lands
                ground[i] = Mathf.Clamp((Under(legL, at - d) - Under(legL, at + d)) / (2f * d), stride * 0.72f, stride * 1.35f);
            }
        }

        float GroundPerStride()
        {
            float at = Mathf.Repeat(phase - 0.05f, 0.5f) * 2f * Moments; int i = Mathf.Min((int)at, Moments - 1);
            return Mathf.Lerp(ground[i], ground[i + 1], at - i);
        }

        float Out(J a, J b) { Vector3 d = At(b) - At(a); return Mathf.Atan2(Mathf.Abs(d.x), -d.y) * Mathf.Rad2Deg; }

        Leg LegOf(J thigh, J shin, J foot)
        {
            Vector3 h = At(thigh), k = At(shin), a = At(foot);
            float size = h.y / 0.9f;   // a child's shoe is shorter
            return new Leg { HipY = h.y, Thigh = new Vector2(k.z - h.z, k.y - h.y), Shin = new Vector2(a.z - k.z, a.y - k.y), Heel = new Vector2(-0.055f * size, -a.y), Toe = new Vector2(0.175f * size, -a.y) };
        }

        // (forward, up) turned so that a hanging leg goes forward by deg.
        static Vector2 Swing(Vector2 v, float deg)
        {
            float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>How far in front of the hip the middle of the sole is at this moment of a stride.</summary>
        static float Under(Leg l, float phase)
        {
            float hip = PeopleMotion.HipAt(phase), shin = hip - PeopleMotion.KneeAt(phase), foot = shin + PeopleMotion.AnkleAt(phase);
            return (Swing(l.Thigh, hip) + Swing(l.Shin, shin) + Swing((l.Heel + l.Toe) * 0.5f, foot)).x;
        }

        /// <summary>The height of the lowest point of the foot, with the hip where it is at rest.</summary>
        static float Sole(Leg l, float hip, float knee, float ankle)
        {
            float at = l.HipY + Swing(l.Thigh, hip).y + Swing(l.Shin, hip - knee).y, foot = hip - knee + ankle;
            return at + Mathf.Min(Swing(l.Heel, foot).y, Swing(l.Toe, foot).y);
        }

        // Turn a joint by q, where q is about the figure's own axes (x right, y up, z ahead) as if everything above it were at rest.
        void Turn(J j, Quaternion q) { int i = (int)j; joint[i].localRotation = rest[i] * (Quaternion.Inverse(axes[i]) * q * axes[i]); }
        static Quaternion X(float deg) { return Quaternion.AngleAxis(deg, Vector3.right); }

        /// <summary>Place and animate. dt: this frame's time (0 while the game stands still).</summary>
        public void Pose(Vector3 pos, float yaw, Doing doing, float crossed, float dt)
        {
            if (!primed) { lastPos = pos; lastYaw = yaw; primed = true; walk = -1f; }
            float moved = new Vector2(pos.x - lastPos.x, pos.z - lastPos.z).magnitude, turned = Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
            lastPos = pos; lastYaw = yaw;
            if (moved > 1f) moved = 0f;   // appeared somewhere else, not a step
            if (dt > 0f)
            {
                float v = moved / dt; speed = Mathf.Lerp(speed, v, 1f - Mathf.Exp(-dt * 8f));
                bool going = v > 0.15f, turning = !going && turned / dt > 25f;
                if (walk < 0f) { walk = going ? 1f : 0f; speed = v; }   // first seen: already on the way
                walk = Mathf.MoveTowards(walk, going ? 1f : turning ? 0.45f : 0f, dt * 3.2f);
                // Faster means longer steps as well as more of them.
                float size = transform.localScale.x;
                reach = Mathf.Lerp(reach, going ? Mathf.Clamp(Mathf.Sqrt(speed / (1.25f * size)) / style.Tempo, 0.6f, 1.15f) : turning ? 0.4f : reach, 1f - Mathf.Exp(-dt * 5f));
                phase += moved / (GroundPerStride() * size * reach) + (turning ? dt * 0.8f : 0f);
                if (phase > 1000f) phase -= 1000f;
            }
            LookAbout(doing, crossed, dt);

            var p = PeopleMotion.At(phase, Mathf.Max(0f, walk), reach, Time.time, look, nod, phone, style);
            Turn(J.Hips, Quaternion.Euler(0f, p.HipsTurn, -p.HipsTip));
            // The legs swing straight ahead, whatever the hips do above them.
            Quaternion undo = Quaternion.Inverse(Quaternion.Euler(0f, p.HipsTurn * 0.8f, -p.HipsTip));
            Turn(J.ThighL, undo * X(-p.HipL)); Turn(J.ThighR, undo * X(-p.HipR));
            Turn(J.ShinL, X(p.KneeL)); Turn(J.ShinR, X(p.KneeR));
            Turn(J.FootL, X(-p.AnkleL)); Turn(J.FootR, X(-p.AnkleR));
            Turn(J.Spine, Quaternion.Euler(p.Lean * 0.5f, (p.ChestTurn - p.HipsTurn) * 0.5f, -p.ChestTip * 0.5f));
            Turn(J.Chest, Quaternion.Euler(p.Lean * 0.5f, (p.ChestTurn - p.HipsTurn) * 0.5f, -p.ChestTip * 0.5f));
            Turn(J.Head, Quaternion.Euler(p.HeadNod, p.HeadTurn + p.HipsTurn, 0f));
            Turn(J.ArmL, X(-p.ArmL) * Quaternion.Euler(0f, 0f, hangL)); Turn(J.ArmR, X(-p.ArmR) * Quaternion.Euler(0f, 0f, -hangR));
            Turn(J.ForeL, X(-p.ElbowL)); Turn(J.ForeR, X(-p.ElbowR));

            float low = Mathf.Min(Sole(legL, p.HipL, p.KneeL, p.AnkleL), Sole(legR, p.HipR, p.KneeR, p.AnkleR));
            bodyRoot.localPosition = bodyRest + new Vector3(p.Sway, -low, 0f);
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        }

        /// <summary>Someone about to cross looks left and then right, and once more on the way over: the habit the app
        /// teaches. The rest of the time people look where they go, and now and then at something else.</summary>
        void LookAbout(Doing doing, float crossed, float dt)
        {
            float now = Time.time, fast = 130f;
            if (doing == Doing.AboutToCross) { lookTo = crossed < 0.45f ? -62f : 58f; fast = 260f; nextLook = now + 2f; }
            else if (doing == Doing.Crossing) { lookTo = crossed < 0.08f ? 40f : crossed < 0.4f ? -38f : crossed < 0.8f ? 38f : 0f; nextLook = now + 2f; }
            else if (now >= nextLook)
            {
                bool away = lookTo == 0f && !style.Phone;
                lookTo = away ? Random.Range(-42f, 42f) : 0f;
                nextLook = now + (away ? Random.Range(0.8f, 2f) : Random.Range(2.5f, 9f));
            }
            look = Mathf.MoveTowards(look, lookTo, dt * Mathf.Min(fast, 40f + Mathf.Abs(lookTo - look) * 6f));
            phone = Mathf.MoveTowards(phone, style.Phone && doing == Doing.Strolling ? 1f : 0f, dt * 1.6f);
            if (handset != null && handset.gameObject.activeSelf != phone > 0.6f) handset.gameObject.SetActive(phone > 0.6f);
        }

        // ---- the simple figure, for when the models cannot be used. Same joints, plain boxes.

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color[] Skins = { new Color(0.96f, 0.80f, 0.69f), new Color(0.87f, 0.69f, 0.56f), new Color(0.72f, 0.53f, 0.40f), new Color(0.36f, 0.25f, 0.18f) };
        static readonly Color[] Coats = { new Color(0.20f, 0.42f, 0.67f), new Color(0.71f, 0.29f, 0.25f), new Color(0.86f, 0.66f, 0.28f), new Color(0.29f, 0.51f, 0.37f), new Color(0.48f, 0.55f, 0.62f), new Color(0.18f, 0.24f, 0.32f) };
        static readonly Color[] Trousers = { new Color(0.18f, 0.18f, 0.22f), new Color(0.20f, 0.26f, 0.42f), new Color(0.35f, 0.30f, 0.25f) };
        static readonly Color[] Hair = { new Color(0.10f, 0.08f, 0.06f), new Color(0.35f, 0.22f, 0.12f), new Color(0.75f, 0.60f, 0.35f), new Color(0.55f, 0.55f, 0.55f) };
        // ---- END LOOK

        void Simple(int look, Body b)
        {
            Color skin = Skins[look % Skins.Length], coat = Coats[look % Coats.Length], legs = Trousers[look % Trousers.Length], hair = Hair[look / 4 % Hair.Length];
            bodyRoot.localScale = Vector3.one * (b.Child ? 0.72f : 1f);
            Transform hips = New(J.Hips, bodyRoot, new Vector3(0f, 0.93f, 0f)), spine = New(J.Spine, hips, new Vector3(0f, 0.1f, 0f)), chest = New(J.Chest, spine, new Vector3(0f, 0.22f, 0f)), head = New(J.Head, chest, new Vector3(0f, 0.31f, 0f));
            Part(hips, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.34f, 0.2f, 0.22f), legs);
            Part(spine, PrimitiveType.Cube, new Vector3(0f, 0.09f, 0f), new Vector3(0.37f, 0.3f, 0.22f), coat);
            Part(chest, PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(0.42f, 0.34f, 0.24f), coat);
            Part(head, PrimitiveType.Sphere, new Vector3(0f, 0.13f, 0f), new Vector3(0.21f, 0.26f, 0.22f), skin);
            Part(head, PrimitiveType.Sphere, new Vector3(0f, 0.18f, -0.015f), new Vector3(0.225f, 0.17f, 0.235f), hair);
            for (int side = -1; side <= 1; side += 2)
            {
                bool l = side < 0;
                Transform thigh = New(l ? J.ThighL : J.ThighR, hips, new Vector3(0.09f * side, -0.03f, 0f)), shin = New(l ? J.ShinL : J.ShinR, thigh, new Vector3(0f, -0.42f, 0f)), foot = New(l ? J.FootL : J.FootR, shin, new Vector3(0f, -0.4f, 0f));
                Part(thigh, PrimitiveType.Cube, new Vector3(0f, -0.2f, 0f), new Vector3(0.15f, 0.46f, 0.17f), legs);
                Part(shin, PrimitiveType.Cube, new Vector3(0f, -0.2f, 0f), new Vector3(0.12f, 0.42f, 0.13f), legs);
                Part(foot, PrimitiveType.Cube, new Vector3(0f, -0.04f, 0.06f), new Vector3(0.1f, 0.08f, 0.26f), VisualLook.Graphite);
                Transform arm = New(l ? J.ArmL : J.ArmR, chest, new Vector3(0.25f * side, 0.23f, 0f)), fore = New(l ? J.ForeL : J.ForeR, arm, new Vector3(0f, -0.29f, 0f));
                Part(arm, PrimitiveType.Cube, new Vector3(0f, -0.14f, 0f), new Vector3(0.11f, 0.32f, 0.12f), coat);
                Part(fore, PrimitiveType.Cube, new Vector3(0f, -0.12f, 0f), new Vector3(0.09f, 0.26f, 0.1f), coat);
                Part(fore, PrimitiveType.Sphere, new Vector3(0f, -0.29f, 0f), new Vector3(0.08f, 0.11f, 0.09f), skin);
            }
        }

        Transform New(J j, Transform parent, Vector3 at)
        {
            var t = new GameObject(Names[(int)j]).transform;
            t.SetParent(parent, false); t.localPosition = at;
            joint[(int)j] = t;
            return t;
        }

        static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

        static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Color col)
        {
            GameObject go;
            if (type == PrimitiveType.Cube || type == PrimitiveType.Sphere)
            {
                go = new GameObject(type == PrimitiveType.Cube ? "tailored clothing" : "faceted person part");
                go.AddComponent<MeshFilter>().sharedMesh = type == PrimitiveType.Cube ? VisualLook.ChamferedBox : VisualLook.FacetedSphere;
                go.AddComponent<MeshRenderer>();
            }
            else
            {
                go = GameObject.CreatePrimitive(type);
                Destroy(go.GetComponent<Collider>());
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            Material m;
            if (!mats.TryGetValue(col, out m) || m == null)
            {
                bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                Shader sh = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
                if (sh == null) return;
                m = new Material(sh) { color = col, hideFlags = HideFlags.DontSave };
                VisualLook.Matte(m, 0.12f);
                mats[col] = m;
            }
            r.sharedMaterial = m;
        }
    }
}
