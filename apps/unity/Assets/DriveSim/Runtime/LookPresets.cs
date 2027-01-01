// What clear, rain and fog look like, by day and in the evening. Numbers only; LookDirector.cs puts them in place. The clear
// day is SceneLook's own.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public struct LookPreset
    {
        public Vector3 SunAngles; public Color Sun; public float SunPower, Shadow;
        public Color AmbientSky, AmbientHorizon, AmbientGround;
        public Color Haze; public float HazeStart, HazeEnd;            // Unity's own fog: the haze far away
        public Color SkyTop, SkyMiddle, Dusk; public float Cloud, Fair;   // Cloud: a grey ceiling. Fair: white clouds and the forest at the horizon
        public float Wet, Rain;                                        // the ground, and what falls
        public float FogPerMetre, FogHeight, FogPatchy, FogSun; public float NearHazeStart, NearHazeEnd;   // volumetric; and instead of it below full quality
        public float Exposure, Bloom;

        static Color C(float r, float g, float b) { return new Color(r, g, b); }

        /// <summary>Fog in which things are lost this many metres away: there 5 % of the contrast is left, the usual meaning of
        /// visibility. The banks drift less than in the usual fog, or the distance would not hold.</summary>
        public void Sight(float metres)
        {
            FogPerMetre = 3f / metres; FogPatchy = Mathf.Min(FogPatchy, 0.25f); NearHazeStart = 0f; NearHazeEnd = metres * 1.1f;
        }

        // ---- LOOK: the Visual lane may change anything below. Rules: docs/agents/figures.md
        public static LookPreset Of(LookPreset clearDay, Weather weather, bool evening)
        {
            var p = clearDay;
            p.Fair = weather == Weather.Clear ? 1f : 0f; p.Exposure = 1.9f; p.Bloom = 0.16f; p.FogSun = evening ? 0.22f : 0.55f;
            if (evening)
            {
                // Half an hour after sunset in October: a deep blue sky, the last orange in the west.
                p.SunAngles = new Vector3(9f, -68f, 0f); p.Sun = C(1f, 0.62f, 0.38f); p.SunPower = 0.26f; p.Shadow = 0.35f;
                p.AmbientSky = C(0.27f, 0.32f, 0.45f); p.AmbientHorizon = C(0.24f, 0.25f, 0.31f); p.AmbientGround = C(0.13f, 0.13f, 0.14f);
                p.SkyTop = C(0.07f, 0.12f, 0.25f); p.SkyMiddle = C(0.17f, 0.24f, 0.39f); p.Haze = C(0.30f, 0.33f, 0.42f); p.Dusk = C(0.62f, 0.30f, 0.10f);
                p.Exposure = 2.3f; p.Bloom = 0.24f;
            }
            if (weather == Weather.Rain)
            {
                p.Wet = 1f; p.Rain = 1f; p.Cloud = 1f; p.Shadow *= 0.35f; p.SunPower *= evening ? 0.3f : 0.32f; p.Dusk *= 0.25f;
                p.HazeStart = 60f; p.HazeEnd = 620f; p.FogPerMetre = evening ? 0.0045f : 0.0035f; p.FogHeight = 30f; p.FogPatchy = 0.4f; p.NearHazeStart = 40f; p.NearHazeEnd = 480f;
                if (evening) { p.Exposure = 2.7f; p.SkyTop = C(0.10f, 0.12f, 0.17f); p.SkyMiddle = C(0.15f, 0.17f, 0.23f); p.Haze = C(0.20f, 0.22f, 0.28f); }
                else
                {
                    p.Sun = C(0.92f, 0.95f, 1f); p.AmbientSky = C(0.62f, 0.66f, 0.72f); p.AmbientHorizon = C(0.55f, 0.57f, 0.60f); p.AmbientGround = C(0.31f, 0.32f, 0.31f);
                    p.SkyTop = C(0.50f, 0.54f, 0.59f); p.SkyMiddle = C(0.58f, 0.62f, 0.66f); p.Haze = C(0.65f, 0.69f, 0.73f);
                }
            }
            if (weather == Weather.Fog)
            {
                p.Wet = 0.45f; p.Cloud = 0.4f; p.Shadow *= 0.4f; p.SunPower *= 0.45f; p.Dusk *= 0.4f;
                p.HazeStart = 90f; p.HazeEnd = 520f; p.FogPerMetre = 0.021f; p.FogHeight = 16f; p.FogPatchy = 0.75f; p.NearHazeStart = 6f; p.NearHazeEnd = 150f;
                if (evening) { p.SkyTop = C(0.10f, 0.13f, 0.21f); p.SkyMiddle = C(0.17f, 0.20f, 0.29f); p.Haze = C(0.22f, 0.25f, 0.33f); }
                else
                {
                    p.AmbientSky = C(0.66f, 0.69f, 0.73f); p.AmbientHorizon = C(0.61f, 0.63f, 0.65f);
                    p.SkyTop = C(0.62f, 0.69f, 0.77f); p.SkyMiddle = C(0.70f, 0.75f, 0.80f); p.Haze = C(0.76f, 0.79f, 0.82f);
                }
            }
            return p;
        }

        public static readonly Color StreetLamp = C(1f, 0.74f, 0.44f);
        // ---- END LOOK
    }
}
