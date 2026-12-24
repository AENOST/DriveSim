// The same people, sitting in a car (Kirill, 2026-12-24: the instructor inside the cockpit). The body, its clothes and its
// joints are PedestrianFigure's; here is only how somebody sits, looks about and reaches for something.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class PedestrianFigure
    {
        /// <summary>How somebody sits right now. Angles in degrees, places in the space of the figure's parent (the cabin).</summary>
        public struct Seated
        {
            public Vector3 Hips;                 // where the hip joints are
            public float Lean, Twist, Tip;       // the back: against the seat, round, over to the left
            public float LookTurn, LookDown, LookTilt;   // the head, positive to the right, down, and over to the left
            public Vector3 LeftHand, RightHand;  // the wrists
            public Vector3 LeftOut, RightOut;    // where the elbows point; nothing said: down, out and back
            public Quaternion LeftTurn, RightTurn;   // the hands: +z along the fingers, +y out of the back of the hand
        }

        Transform[] hands; Quaternion[] handAxes; float upperL, lowerL, upperR, lowerR;

        /// <summary>The looks of a body by name, in its first clothes; -1 if there is none.</summary>
        public static int LookNamed(string body)
        {
            for (int i = 0; i < Bodies.Length; i++) if (Bodies[i].Name == body) return i * 4;
            return -1;
        }

        /// <summary>From standing at rest to a seat. Once, before the first Sit.</summary>
        public void TakeSeat(float size)
        {
            transform.localRotation = Quaternion.identity; transform.localScale = Vector3.one * size;
            hands = new Transform[2]; handAxes = new Quaternion[2];
            foreach (var t in GetComponentsInChildren<Transform>(true)) { if (t.name == "handL") hands[0] = t; if (t.name == "handR") hands[1] = t; }
            Quaternion toFigure = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < 2; i++)
            {
                if (hands[i] == null) hands[i] = End(i == 0 ? J.ForeL : J.ForeR);
                handAxes[i] = toFigure * hands[i].rotation;
            }
            upperL = Apart(J.ArmL, joint[(int)J.ForeL]); lowerL = Apart(J.ForeL, hands[0]); upperR = Apart(J.ArmR, joint[(int)J.ForeR]); lowerR = Apart(J.ForeR, hands[1]);
            if (handset != null) handset.gameObject.SetActive(false);
            foreach (var r in GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }   // as the rest of the cabin
        }

        /// <summary>Something worn on the chest: a place that rides along with it and measures as the figure does at rest,
        /// standing. After TakeSeat, before the first Sit.</summary>
        public Transform Worn(string name)
        {
            var t = new GameObject(name).transform; Transform chest = joint[(int)J.Chest]; t.SetParent(chest, false);
            Vector3 c = chest.lossyScale, f = transform.lossyScale; t.localScale = new Vector3(f.x / c.x, f.y / c.y, f.z / c.z);
            t.position = transform.position; t.rotation = transform.rotation;
            return t;
        }

        // The simple figure has no wrist of its own.
        Transform End(J fore)
        {
            var t = new GameObject("hand").transform; t.SetParent(joint[(int)fore], false); t.localPosition = new Vector3(0f, -0.25f, 0f);
            return t;
        }

        float Apart(J a, Transform b) { return (joint[(int)a].position - b.position).magnitude; }

        public void Sit(Seated s)
        {
            float size = transform.localScale.x;
            transform.localPosition = Vector3.zero;
            Turn(J.Hips, X(-s.Lean * 0.6f));
            Quaternion undo = X(s.Lean * 0.6f);
            // Thighs a little up towards the knees and a little apart, the shins forward into the footwell.
            Turn(J.ThighL, undo * Quaternion.Euler(-83f, -7f, 0f)); Turn(J.ThighR, undo * Quaternion.Euler(-83f, 6f, 0f));
            Turn(J.ShinL, X(47f)); Turn(J.ShinR, X(52f)); Turn(J.FootL, X(12f)); Turn(J.FootR, X(8f));
            Turn(J.Spine, Quaternion.Euler(-s.Lean * 0.4f, s.Twist * 0.5f, s.Tip * 0.5f));
            Turn(J.Chest, Quaternion.Euler(s.Lean * 0.15f, s.Twist * 0.5f, s.Tip * 0.5f));
            Turn(J.Head, Quaternion.Euler(s.Lean * 0.85f + s.LookDown, s.LookTurn - s.Twist, s.LookTilt - s.Tip * 0.8f));
            Transform cabin = transform.parent; Vector3 up = cabin.up, right = cabin.right;
            bodyRoot.localPosition = bodyRest; Vector3 hip = (joint[(int)J.ThighL].position + joint[(int)J.ThighR].position) * 0.5f;
            transform.position += cabin.TransformPoint(s.Hips) - hip;
            Reach(J.ArmL, J.ForeL, 0, upperL, lowerL, cabin.TransformPoint(s.LeftHand), s.LeftOut.sqrMagnitude < 1e-6f ? -up * 0.8f - right * 0.6f - cabin.forward * 0.4f : cabin.rotation * s.LeftOut, cabin.rotation * s.LeftTurn);
            Reach(J.ArmR, J.ForeR, 1, upperR, lowerR, cabin.TransformPoint(s.RightHand), s.RightOut.sqrMagnitude < 1e-6f ? -up * 0.8f + right * 0.6f - cabin.forward * 0.4f : cabin.rotation * s.RightOut, cabin.rotation * s.RightTurn);
        }

        /// <summary>Where an elbow is now, in the world: 0 the left one, 1 the right one.</summary>
        public Vector3 ElbowNow(int side) { return joint[(int)(side == 0 ? J.ForeL : J.ForeR)].position; }

        /// <summary>Two bones to a place, the elbow towards out.</summary>
        void Reach(J arm, J fore, int side, float a, float b, Vector3 to, Vector3 elbow, Quaternion turn)
        {
            Transform up = joint[(int)arm], low = joint[(int)fore], hand = hands[side];
            Vector3 from = up.position, bend = Elbow(from, to, a, b, elbow);
            up.localRotation = rest[(int)arm]; low.localRotation = rest[(int)fore];
            up.rotation = Quaternion.FromToRotation(low.position - from, bend - from) * up.rotation;
            low.rotation = Quaternion.FromToRotation(hand.position - low.position, to - low.position) * low.rotation;
            // At rest the fingers hang down and the back of the hand faces away from the body.
            Quaternion hanging = Quaternion.LookRotation(Vector3.down, side == 0 ? Vector3.left : Vector3.right);
            hand.rotation = turn * Quaternion.Inverse(hanging) * handAxes[side];
        }

        /// <summary>Where the elbow of an arm of lengths a and b is, reaching from one place to another and bent towards pole.</summary>
        public static Vector3 Elbow(Vector3 from, Vector3 to, float a, float b, Vector3 pole)
        {
            Vector3 way = to - from; float d = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.998f); way = way.normalized;
            float along = (a * a - b * b + d * d) / (2f * d), off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            return from + way * along + (pole - way * Vector3.Dot(pole, way)).normalized * off;
        }
    }
}
