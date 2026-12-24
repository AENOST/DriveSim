// Blurred sight, for the lap with late reactions (SimCore TwoLaps; Kirill asked for the alcohol drive on 2026-12-24). The picture the
// learner's camera has drawn is made small and then large again; the buttons and the speedometer on the screen stay sharp. How
// blurred is a teaching choice from the lesson, and the end screen says so. Works at every graphics quality.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class BlurredSight : MonoBehaviour
    {
        float strength;   // 0 to 1

        /// <summary>0 takes it away. On the game's camera, after LookCamera's own work.</summary>
        public static void Set(float strength)
        {
            var cam = Camera.main; if (cam == null) return;
            var b = cam.GetComponent<BlurredSight>();
            if (b == null) { if (strength <= 0f) return; b = cam.gameObject.AddComponent<BlurredSight>(); }
            b.strength = Mathf.Clamp01(strength); b.enabled = strength > 0f;
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            // Lines left at the smallest, whatever the screen: as blurred on a phone as on a big monitor.
            int lines = Mathf.RoundToInt(Mathf.Lerp(540f, 135f, strength)), h = src.height; RenderTexture from = src;
            while (h > lines) { h = Mathf.Max(lines, h / 2); from = Next(from, src, h); }
            while (h * 2 < src.height) { h *= 2; from = Next(from, src, h); }
            Graphics.Blit(from, dst);
            if (from != src) RenderTexture.ReleaseTemporary(from);
        }

        static RenderTexture Next(RenderTexture from, RenderTexture src, int h)
        {
            var t = RenderTexture.GetTemporary(Mathf.Max(1, src.width * h / src.height), h, 0, src.format);
            t.filterMode = FilterMode.Bilinear; t.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(from, t);
            if (from != src) RenderTexture.ReleaseTemporary(from);
            return t;
        }
    }
}
