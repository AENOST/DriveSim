// A mirror (or the reversing picture on the centre screen) that shows what is really behind the car: a second camera
// looking back, drawn on the glass (Kirill, 2026-12-22: "make the mirrors more usable"). Left and right are swapped,
// as in a mirror. The view is wider than flat glass this size would give, as a convex door mirror's is, so things look
// a little further away than they are. There is still a blind spot beside the car.
//
// Drawn without shadows and not further than Far metres: a mirror is small, and each one draws the street once more.
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed class CockpitMirror
    {
        const float Far = 260f;
        readonly Camera cam; readonly RenderTexture picture; readonly Material material; readonly Mesh glass;
        public readonly GameObject Glass;

        /// <summary>The glass is w x h at pos/rot in parent, facing local -z. The camera sits at eye, turned by look, and
        /// takes in fovWide degrees from side to side.</summary>
        public CockpitMirror(string name, Transform parent, Vector3 pos, Quaternion rot, float w, float h, Vector3 eye, Quaternion look, float fovWide, int pixels)
        {
            Glass = new GameObject(name);
            Glass.transform.SetParent(parent, false); Glass.transform.localPosition = pos; Glass.transform.localRotation = rot;
            glass = Pane(w, h);
            Glass.AddComponent<MeshFilter>().sharedMesh = glass;
            var r = Glass.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;

            int wide = Application.isMobilePlatform ? pixels / 2 : pixels;
            picture = new RenderTexture(wide, Mathf.Max(16, Mathf.RoundToInt(wide * h / w)), 16) { name = name, hideFlags = HideFlags.DontSave, antiAliasing = Application.isMobilePlatform ? 1 : 4 };
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            material = new Material(Shader.Find(srp ? "Universal Render Pipeline/Unlit" : "Unlit/Texture")) { mainTexture = picture, hideFlags = HideFlags.DontSave };
            r.sharedMaterial = material;

            var go = new GameObject(name + " camera");
            go.transform.SetParent(parent, false); go.transform.localPosition = eye; go.transform.localRotation = look;
            cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);   // the same sky and layers; it also copies where main stands, so put it back
            go.transform.localPosition = eye; go.transform.localRotation = look;
            cam.enabled = false;                    // drawn by Draw(), when its turn comes
            cam.targetTexture = picture;
            cam.aspect = w / h;
            cam.nearClipPlane = 0.2f; cam.farClipPlane = Far;
            cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(fovWide * 0.5f * Mathf.Deg2Rad) * h / w) * Mathf.Rad2Deg;
        }

        public void Draw()
        {
            float shadows = QualitySettings.shadowDistance;
            QualitySettings.shadowDistance = 0f;
            try { cam.Render(); } finally { QualitySettings.shadowDistance = shadows; }
        }

        public void Release()
        {
            if (cam != null) cam.targetTexture = null;
            picture.Release();
            Object.Destroy(picture); Object.Destroy(material); Object.Destroy(glass);
        }

        /// <summary>A flat pane with cut corners. The picture is laid on it the other way round, left for right.</summary>
        static Mesh Pane(float w, float h)
        {
            float x = w * 0.5f, y = h * 0.5f, c = Mathf.Min(w, h) * 0.12f;
            var v = new[] { new Vector3(-x, -y + c, 0f), new Vector3(-x, y - c, 0f), new Vector3(-x + c, y, 0f), new Vector3(x - c, y, 0f),
                            new Vector3(x, y - c, 0f), new Vector3(x, -y + c, 0f), new Vector3(x - c, -y, 0f), new Vector3(-x + c, -y, 0f) };
            var n = new Vector3[8]; var uv = new Vector2[8]; var t = new int[18];
            for (int i = 0; i < 8; i++) { n[i] = Vector3.back; uv[i] = new Vector2(0.5f - v[i].x / w, 0.5f + v[i].y / h); }
            for (int i = 0; i < 6; i++) { t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = i + 2; }
            var m = new Mesh { name = "mirror glass", hideFlags = HideFlags.DontSave, vertices = v, normals = n, uv = uv, triangles = t };
            m.RecalculateBounds();
            return m;
        }
    }
}
