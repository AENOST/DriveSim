// The last step of the picture (Post.shader): ambient occlusion, volumetric fog, bloom and ACES filmic tone mapping. Sits on
// the game's camera; LookDirector.cs adds it and tells it what to do. The mirrors' cameras do without: their pictures
// are part of this one and are tone mapped with it.
//   Full     everything, and from 50 km/h motion blur: what the road and the houses do while the shutter is open
//   Medium   bloom and tone mapping: one small chain of pictures and no depth picture, for a phone
//   Simple   nothing: the picture as it is drawn
using UnityEngine;

namespace DriveSim.Game
{
    [ExecuteAlways, RequireComponent(typeof(Camera))]
    public sealed class LookCamera : MonoBehaviour
    {
        [System.NonSerialized] public LookPreset Preset;
        [System.NonSerialized] public GraphicsLevel Level = GraphicsLevel.Simple;
        /// <summary>The town mirrored in the road, when there is one to show.</summary>
        [System.NonSerialized] public RenderTexture Mirror;
        /// <summary>The learner's car. Its own inside and outside are never blurred.</summary>
        [System.NonSerialized] public Transform Car;

        // Motion blur: none at town speed, all of it at 90 km/h. A learner must be able to read a sign, so the shutter is short and the smear has a limit.
        const float BlurFrom = 50f, BlurFull = 90f, Shutter = 1f / 190f, LongestSmear = 0.009f;
        static readonly Vector3 CarMid = new Vector3(0f, 0.86f, 1.35f), CarHalf = new Vector3(1.15f, 0.82f, 2.55f);
        Matrix4x4 before; Vector3 beforeAt; int beforeFrame = -9;

        /// <summary>How much the picture smears now: 0 standing still, in town, with a menu up, and in the first picture after a jump.</summary>
        float Smear()
        {
            Matrix4x4 now = cam.projectionMatrix * cam.worldToCameraMatrix; Vector3 at = cam.transform.position; float dt = Time.deltaTime, amount = 0f;
            bool next = beforeFrame == Time.frameCount - 1; float moved = (at - beforeAt).magnitude;
            if (Level == GraphicsLevel.Full && Car != null && next && dt > 1e-4f && moved < 4f)
            {
                amount = Mathf.InverseLerp(BlurFrom, BlurFull, moved / dt * 3.6f) * Mathf.Min(Shutter / dt, 1.5f);
                post.SetMatrix("_Before", before); post.SetMatrix("_ToCar", Car.worldToLocalMatrix);
            }
            before = now; beforeAt = at; beforeFrame = Time.frameCount; return amount;
        }

        Camera cam; Material post; Texture2D noFog;
        const int Sizes = 6; readonly RenderTexture[] chain = new RenderTexture[Sizes];

        void OnEnable()
        {
            cam = GetComponent<Camera>();
            Shader s = LookMat.Find("Post"); if (s == null) { enabled = false; return; }
            post = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
            noFog = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            noFog.SetPixel(0, 0, new Color(0f, 0f, 0f, 1f)); noFog.Apply();
        }

        void OnDisable()
        {
            if (post != null) DestroyImmediate(post);
            if (noFog != null) DestroyImmediate(noFog);
        }

        public void Set(LookPreset preset, GraphicsLevel level)
        {
            Preset = preset; Level = level;
            if (cam == null) cam = GetComponent<Camera>();
            if (level == GraphicsLevel.Full) cam.depthTextureMode |= DepthTextureMode.Depth; else cam.depthTextureMode &= ~DepthTextureMode.Depth;
            enabled = level != GraphicsLevel.Simple;
        }

        // Only this camera may show the mirrored town: it is mirrored for where this camera stands.
        void OnPreRender()
        {
            if (Mirror != null) Shader.SetGlobalTexture("_DSMirror", Mirror);
            Shader.SetGlobalVector("_DSMirrorOn", new Vector4(Mirror != null ? 1f : 0f, 0f, 0f, 0f));
        }
        void OnPostRender() { Shader.SetGlobalVector("_DSMirrorOn", Vector4.zero); }

        static RenderTexture Temp(int w, int h, RenderTextureFormat f)
        {
            var t = RenderTexture.GetTemporary(Mathf.Max(1, w), Mathf.Max(1, h), 0, SystemInfo.SupportsRenderTextureFormat(f) ? f : RenderTextureFormat.Default, RenderTextureReadWrite.Linear);
            t.filterMode = FilterMode.Bilinear; t.wrapMode = TextureWrapMode.Clamp; return t;
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (post == null) { Graphics.Blit(src, dst); return; }
            bool full = Level == GraphicsLevel.Full, fog = full && Preset.FogPerMetre > 0f; int w = src.width, h = src.height;
            float tanY = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanX = tanY * cam.aspect; Transform t = cam.transform;
            post.SetVector("_Tan", new Vector4(tanX, tanY, 1f / w, 1f / h));
            post.SetVector("_RayX", t.right * tanX); post.SetVector("_RayY", t.up * tanY); post.SetVector("_RayZ", t.forward);
            post.SetVector("_Grade", new Vector4(Preset.Exposure, Preset.Bloom, 1.0f, 0.85f));

            post.SetVector("_CarMid", CarMid); post.SetVector("_CarHalf", CarHalf); post.SetVector("_Blur", new Vector4(Smear(), LongestSmear, 0f, 0f));

            post.SetVector("_Film", new Vector4(1f, full && LookDirector.IsEvening ? 0.13f : 0f, LookDirector.IsEvening ? 0.35f : 0.6f, 0f));   // phones get the colours, not the lines; darker corners less in the evening, people stand there

            RenderTexture ao = null, fogged = null;
            if (full)
            {
                ao = Temp(w / 2, h / 2, RenderTextureFormat.R8); Graphics.Blit(src, ao, post, 0);
                Soften(ref ao, 1, RenderTextureFormat.R8);
            }
            if (fog)
            {
                Color haze = Preset.Haze, sun = Preset.Sun * Preset.SunPower * Preset.FogSun; Vector3 toSun = -(Quaternion.Euler(Preset.SunAngles) * Vector3.forward);
                post.SetVector("_FogColour", haze * 0.92f); post.SetVector("_FogSun", sun); post.SetVector("_FogSunDir", toSun);
                post.SetVector("_FogShape", new Vector4(Preset.FogPerMetre, Preset.FogHeight, Preset.FogPatchy, 130f));
                fogged = Temp(w / 2, h / 2, RenderTextureFormat.ARGBHalf); Graphics.Blit(src, fogged, post, 2);
                Soften(ref fogged, 3, RenderTextureFormat.ARGBHalf);
            }
            post.SetTexture("_AO", ao != null ? (Texture)ao : Texture2D.whiteTexture);
            post.SetTexture("_Fog", fogged != null ? (Texture)fogged : noFog);

            post.SetFloat("_Fine", fogged != null ? 1f : 0f);

            // Bloom: what is brighter than white, smaller and smaller, then added back up.
            int n = 0, bw = w / (full ? 2 : 4), bh = h / (full ? 2 : 4), most = full ? Sizes : 4;
            var last = src;
            for (; n < most && bh >= 8; n++, bw /= 2, bh /= 2)
            {
                chain[n] = Temp(bw, bh, RenderTextureFormat.ARGBHalf);
                Graphics.Blit(last, chain[n], post, n == 0 ? 4 : 5); last = chain[n];
            }
            for (int i = n - 1; i > 0; i--) Graphics.Blit(chain[i], chain[i - 1], post, 6);
            post.SetTexture("_Bloom", n > 0 ? (Texture)chain[0] : Texture2D.blackTexture);
            Graphics.Blit(src, dst, post, 7);

            for (int i = 0; i < n; i++) { RenderTexture.ReleaseTemporary(chain[i]); chain[i] = null; }
            if (ao != null) RenderTexture.ReleaseTemporary(ao);
            if (fogged != null) RenderTexture.ReleaseTemporary(fogged);
        }

        void Soften(ref RenderTexture t, int pass, RenderTextureFormat f)
        {
            for (int k = 0; k < 2; k++)
            {
                var next = Temp(t.width, t.height, f);
                post.SetVector("_Step", k == 0 ? new Vector4(1f / t.width, 0f, 0f, 0f) : new Vector4(0f, 1f / t.height, 0f, 0f));
                Graphics.Blit(t, next, post, pass); RenderTexture.ReleaseTemporary(t); t = next;
            }
        }
    }
}
