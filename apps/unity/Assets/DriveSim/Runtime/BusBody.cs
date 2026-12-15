// A town bus for the streets (Kirill, 2026-12-11: "mer trafik, mer liv i staden"). Built from primitives in the
// town's style: a long body in Skånetrafiken-ish green and yellow, a band of windows, doors on the kerb side, a
// destination sign and big wheels. Its origin sits where a car's does - on the road under the rear axle of a car,
// with the front 3.6 m ahead - so the simulation's reference point and gaps work for it unchanged.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class BusBody : MonoBehaviour
    {
        public static GameObject Build(string id, float length, Transform parent)
        {
            var root = new GameObject("npc:" + id);
            root.transform.SetParent(parent, false);
            float w = 2.5f, front = 3.6f, rear = front - length, cz = (front + rear) / 2f;
            // ---- LOOK: regional city bus; a subdued natural green distinguishes it from the learner's blue car.
            Color body = new Color(0.30f, 0.53f, 0.35f), band = new Color(0.86f, 0.76f, 0.30f);
            Color glass = VisualLook.Glass, trim = VisualLook.Graphite;
            // ---- END LOOK
            Box(root.transform, new Vector3(0, 1.65f, cz), new Vector3(w, 2.40f, length), body);
            Box(root.transform, new Vector3(0, 2.92f, cz), new Vector3(w - 0.08f, 0.24f, length - 0.12f), body, true);
            Box(root.transform, new Vector3(0, 0.58f, cz), new Vector3(w - 0.02f, 0.20f, length - 0.1f), band);
            Box(root.transform, new Vector3(0, 1.90f, front + 0.012f), new Vector3(w - 0.27f, 1.28f, 0.036f), glass, true);
            Box(root.transform, new Vector3(0, 2.67f, front + 0.013f), new Vector3(1.58f, 0.23f, 0.035f), trim, true);
            Box(root.transform, new Vector3(0, 2.0f, rear - 0.012f), new Vector3(w - 0.36f, 0.82f, 0.035f), glass, true);
            Box(root.transform, new Vector3(0, 0.57f, front + 0.012f), new Vector3(w - 0.12f, 0.21f, 0.045f), trim);
            Box(root.transform, new Vector3(0, 0.57f, rear - 0.012f), new Vector3(w - 0.12f, 0.21f, 0.045f), trim);

            // A band of individual windows with body-coloured pillars; right-hand boarding doors remain obvious.
            float windowSpan = length - 1.9f;
            int panes = Mathf.Clamp(Mathf.FloorToInt(windowSpan / 1.55f), 3, 8);
            float pitch = windowSpan / panes;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float x = sd * (w * 0.5f + 0.012f);
                for (int i = 0; i < panes; i++)
                {
                    float z = rear + 0.95f + (i + 0.5f) * pitch;
                    bool door = sd > 0 && (Mathf.Abs(z - (front - 1.4f)) < (pitch + 1.2f) * 0.5f
                        || Mathf.Abs(z - (front - 1.4f - length * 0.45f)) < (pitch + 1.2f) * 0.5f);
                    if (!door) Box(root.transform, new Vector3(x, 2.03f, z), new Vector3(0.028f, 0.85f, pitch - 0.10f), glass);
                }
                Box(root.transform, new Vector3(sd * (w * 0.5f - 0.34f), 0.87f, front + 0.035f), new Vector3(0.35f, 0.12f, 0.025f), new Color(0.94f, 0.97f, 1f));
                // Red rear position lights, not a brake signal that the model does not receive.
                Box(root.transform, new Vector3(sd * (w * 0.5f - 0.25f), 0.94f, rear - 0.035f), new Vector3(0.20f, 0.17f, 0.025f), new Color(0.64f, 0.05f, 0.07f));
            }
            for (int k = 0; k < 2; k++) // doors on the right, the kerb side
            {
                float z = front - 1.4f - k * (length * 0.45f);
                Box(root.transform, new Vector3(w / 2f + 0.025f, 1.35f, z), new Vector3(0.042f, 2.18f, 1.2f), glass);
                Box(root.transform, new Vector3(w / 2f + 0.050f, 1.35f, z), new Vector3(0.015f, 2.18f, 0.035f), trim);
                Box(root.transform, new Vector3(w / 2f + 0.05f, 0.49f, z), new Vector3(0.015f, 0.10f, 1.15f), band);
            }
            foreach (float z in new[] { front - 2.2f, rear + 2.5f })
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    var wh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.Destroy(wh.GetComponent<Collider>());
                    wh.transform.SetParent(root.transform, false);
                    wh.transform.localPosition = new Vector3(sd * (w / 2f - 0.15f), 0.5f, z);
                    wh.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    wh.transform.localScale = new Vector3(1.0f, 0.18f, 1.0f);
                    Paint(wh, trim);
                    var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.Destroy(rim.GetComponent<Collider>());
                    rim.transform.SetParent(root.transform, false);
                    rim.transform.localPosition = new Vector3(sd * (w / 2f + 0.035f), 0.5f, z);
                    rim.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    rim.transform.localScale = new Vector3(0.58f, 0.025f, 0.58f);
                    Paint(rim, VisualLook.Alloy);
                }
            return root;
        }

        static void Box(Transform parent, Vector3 pos, Vector3 size, Color c, bool chamfer = false)
        {
            GameObject g;
            if (chamfer)
            {
                g = new GameObject("bevelled bus part");
                g.AddComponent<MeshFilter>().sharedMesh = VisualLook.ChamferedBox;
                g.AddComponent<MeshRenderer>();
            }
            else
            {
                g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(g.GetComponent<Collider>());
            }
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = size;
            Paint(g, c);
        }

        static readonly System.Collections.Generic.Dictionary<Color, Material> mats = new System.Collections.Generic.Dictionary<Color, Material>();
        static void Paint(GameObject g, Color c)
        {
            Material m;
            if (!mats.TryGetValue(c, out m) || m == null)
            {
                bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
                Shader sh = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
                if (sh == null) return;
                m = new Material(sh) { color = c, hideFlags = HideFlags.DontSave };
                VisualLook.Matte(m, c == VisualLook.Glass ? 0.55f : 0.28f);
                mats[c] = m;
            }
            g.GetComponent<Renderer>().sharedMaterial = m;
        }
    }
}
