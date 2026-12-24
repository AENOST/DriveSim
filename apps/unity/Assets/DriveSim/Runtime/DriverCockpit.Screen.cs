// The map on the car's centre screen (Kirill, 2026-12-23: "the minimap is shown on the small screen, and like have some
// animation there"): the streets seen from behind the car at a slant, as a car's navigation shows them. They turn and move
// with the car, the planned way glows, and the view widens with the speed. Beside it the limit in force, as its sign.
//
// The same pictures as the flat minimap (TownMap.cs), so the same truth: the route is the instructor's plan, and where no
// rule sets a limit there is no sign. One pane with one shader (DashMap.shader) and no second camera, so it costs next to
// nothing beside the mirrors. The Karta button and the M key switch it off, and then the screen shows its menu.
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed partial class DriverCockpit
    {
        [Tooltip("Metres from the bottom to the top of the car's map screen where the car is, standing still and at 90 km/h.")]
        public float MapSlowM = 75f, MapFastM = 150f;
        const float ScreenW = 0.254f, ScreenH = 0.140f, StartUpS = 1.6f;

        GameObject map, limitSign; Material mapMaterial; Minimap maps; MeshFilter[] limitDigits;
        float screenOn, mapTurn, mapWide; int shownLimit = -1;

        void MapScreen()
        {
            Vector3 face = DashScreen + ScreenTurn * new Vector3(0f, 0f, -0.0120f);
            Shader look = LookMat.Find("DashMap");
            if (look != null)
            {
                map = Child("map", root, face, ScreenTurn).gameObject;
                map.AddComponent<MeshFilter>().sharedMesh = CockpitMirror.Pane(ShapeSink.Outline(ScreenW, ScreenH, 0.008f), ScreenW, ScreenH, false);
                var r = map.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.sharedMaterial = mapMaterial = new Material(look) { name = "car map", hideFlags = HideFlags.DontSave };
                mapMaterial.SetFloat("_Aspect", ScreenW / ScreenH);
            }
            ShowsMap = map != null;

            // The limit in force, as the Swedish C31 sign: yellow, red ring, black figures.
            const float R = 0.0215f; Vector3 at = face + ScreenTurn * new Vector3(ScreenW * 0.5f - R - 0.007f, ScreenH * 0.5f - R - 0.007f, -0.0016f);
            Transform sign = Child("limit sign", root, at, ScreenTurn); limitSign = sign.gameObject;
            var s = new ShapeSink();
            s.Turned(Mat(new Color(0.84f, 0f, 0.11f), true), new[] { R, 0f, R * 0.78f, 0f }, 40); s.Turned(Mat(new Color(0.98f, 0.80f, 0.10f), true), new[] { R * 0.78f, 0f, 0f, 0f }, 40);
            s.Flush(sign);
            limitDigits = new MeshFilter[3]; Material black = Mat(new Color(0.07f, 0.07f, 0.08f), true);
            for (int i = 0; i < 3; i++) limitDigits[i] = Glyph(sign, black, Vector3.zero, 1f);
            limitSign.SetActive(false);
        }

        void ShowLimit(int kmh)
        {
            On(limitSign, kmh > 0 && screenOn >= StartUpS && !(reversing != null && reversing.Glass.activeSelf));
            if (kmh == shownLimit || kmh <= 0) return;
            shownLimit = kmh; Figure(limitDigits, kmh);
            float size = kmh >= 100 ? 0.44f : 0.62f, step = FigureStep * size, shift = kmh >= 100 ? 0f : kmh >= 10 ? -0.5f : -1f;
            for (int i = 0; i < 3; i++) { limitDigits[i].transform.localPosition = new Vector3((i - 1 + shift) * step, 0f, -0.0006f); limitDigits[i].transform.localScale = new Vector3(size, size, 1f); }
        }

        void ScreenMap(bool reverse)
        {
            screenOn = Mathf.Min(StartUpS, screenOn + Time.deltaTime);
            if (map == null) return;
            if (maps == null) maps = Runner.GetComponent<Minimap>();
            bool on = maps != null && GameSettings.Minimap && !reverse && maps.Map.Ensure(Runner, maps.ViewM);
            On(map, on);
            if (!on) return;
            TownMap town = maps.Map; var ego = Runner.Sim.Ego; float dt = Time.deltaTime;
            // Where the car is drawn, not where the last step left it, or the map would move in jerks.
            Vector3 p = Runner.EgoDrawPos; float heading = (90f - transform.eulerAngles.y) * Mathf.Deg2Rad;
            float want = Mathf.Lerp(MapSlowM, MapFastM, Mathf.Clamp01(Mathf.Abs((float)ego.Speed) * 3.6f / 90f));
            bool fresh = mapWide <= 0f || screenOn <= dt;
            mapWide = fresh ? want : Mathf.Lerp(mapWide, want, 1f - Mathf.Exp(-dt / 1.5f));
            mapTurn = fresh ? heading : mapTurn + Mathf.DeltaAngle(mapTurn * Mathf.Rad2Deg, heading * Mathf.Rad2Deg) * Mathf.Deg2Rad * (1f - Mathf.Exp(-dt / 0.18f));

            Vector2 at = town.Uv(new Vec2(p.x, p.z)), per = town.UvPerMetre, end = town.HasFinish ? town.Uv(town.Finish) : Vector2.zero;
            mapMaterial.mainTexture = town.Streets; mapMaterial.SetTexture("_Route", town.Route != null ? town.Route : Texture2D.blackTexture);
            mapMaterial.SetVector("_Car", new Vector4(at.x, at.y, Mathf.Cos(mapTurn), Mathf.Sin(mapTurn)));
            mapMaterial.SetVector("_Scale", new Vector4(per.x, per.y, mapWide, screenOn / StartUpS));
            mapMaterial.SetVector("_Finish", new Vector4(end.x, end.y, town.HasFinish ? 1f : 0f, town.Route != null ? 1f : 0f));
        }
    }
}
