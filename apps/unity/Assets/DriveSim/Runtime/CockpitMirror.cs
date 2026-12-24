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

        /// <summary>The glass has that outline (w x h, from ShapeSink.Outline) at pos/rot in parent, facing local -z. The camera sits at eye, turned by look, and
        /// takes in fovWide degrees from side to side.</summary>
        public CockpitMirror(string name, Transform parent, Vector3 pos, Quaternion rot, Vector2[] outline, float w, float h, Vector3 eye, Quaternion look, float fovWide, int pixels)
        {
            Glass = new GameObject(name);
            Glass.transform.SetParent(parent, false); Glass.transform.localPosition = pos; Glass.transform.localRotation = rot;
            glass = Pane(outline, w, h, true);
            Glass.AddComponent<MeshFilter>().sharedMesh = glass;
            var r = Glass.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;

            int wide = Application.isMobilePlatform ? pixels / 2 : pixels;
            picture = new RenderTexture(wide, Mathf.Max(16, Mathf.RoundToInt(wide * h / w)), 16) { name = name, hideFlags = HideFlags.DontSave, antiAliasing = Application.isMobilePlatform ? 1 : 4 };
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            Shader pane = srp ? null : LookMat.Find("MirrorGlass");
            material = new Material(pane != null ? pane : Shader.Find(srp ? "Universal Render Pipeline/Unlit" : "Unlit/Texture")) { mainTexture = picture, hideFlags = HideFlags.DontSave };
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
            float hazeStart = RenderSettings.fogStartDistance, hazeEnd = RenderSettings.fogEndDistance;
            QualitySettings.shadowDistance = 0f; LookDirector.HazeForMirrors();   // the volumetric fog is not in this picture
            try { cam.Render(); } finally { QualitySettings.shadowDistance = shadows; RenderSettings.fogStartDistance = hazeStart; RenderSettings.fogEndDistance = hazeEnd; }
        }

        public void Release()
        {
            if (cam != null) cam.targetTexture = null;
            picture.Release();
            Object.Destroy(picture); Object.Destroy(material); Object.Destroy(glass);
        }

        /// <summary>A flat pane of that outline. In a mirror the picture is laid on it the other way round, left for right.</summary>
        internal static Mesh Pane(Vector2[] outline, float w, float h, bool mirrored)
        {
            int n = outline.Length;
            var v = new Vector3[n + 1]; var nn = new Vector3[n + 1]; var uv = new Vector2[n + 1]; var t = new int[n * 3];
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = i < n ? outline[i] : Vector2.zero;
                v[i] = new Vector3(p.x, p.y, 0f); nn[i] = Vector3.back; uv[i] = new Vector2(0.5f + (mirrored ? -p.x : p.x) / w, 0.5f + p.y / h);
            }
            for (int i = 0; i < n; i++) { t[i * 3] = n; t[i * 3 + 1] = i; t[i * 3 + 2] = (i + 1) % n; }   // the outline runs clockwise
            var m = new Mesh { name = "mirror glass", hideFlags = HideFlags.DontSave, vertices = v, normals = nn, uv = uv, triangles = t };
            m.RecalculateBounds();
            return m;
        }
    }
}
