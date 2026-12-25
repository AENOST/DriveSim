// The map on the car's centre screen (Kirill, 2026-12-23: "the minimap is shown on the small screen, and like have some
// animation there"): the streets seen from behind the car at a slant, as a car's navigation shows them. They turn and move
// with the car, the planned way glows, and the view widens with the speed.
//
// The same pictures as the flat minimap (TownMap.cs), so the same truth: the route is the instructor's plan. The limit
// in force is a sign beside the speedometer (DriverCockpit.Gauges.cs), and only there. One pane with one shader (DashMap.shader) and no second camera, so it costs next to
// nothing beside the mirrors. The Karta button and the M key switch it off, and then the screen shows its menu.
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed partial class DriverCockpit
    {
        [Tooltip("Metres from the bottom to the top of the car's map screen where the car is, standing still and at 90 km/h.")]
        public float MapSlowM = 105f, MapFastM = 200f;
        const float ScreenW = 0.156f, ScreenH = 0.206f, StartUpS = 1.6f;

        GameObject map; Material mapMaterial; Minimap maps;
        float screenOn, mapTurn, mapWide;

        void MapScreen()
        {
            Vector3 face = ScreenAt + ScreenTurn * new Vector3(0f, 0.006f, -0.0130f);
            Shader look = LookMat.Find("DashMap");
            if (look != null)
            {
                map = Child("map", root, face, ScreenTurn).gameObject;
                map.AddComponent<MeshFilter>().sharedMesh = CockpitMirror.Pane(ShapeSink.Outline(ScreenW, ScreenH, 0.008f), ScreenW, ScreenH, false);
                var r = map.AddComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                r.sharedMaterial = mapMaterial = new Material(look) { name = "car map", hideFlags = HideFlags.DontSave };
                mapMaterial.SetFloat("_Aspect", ScreenW / ScreenH); mapMaterial.SetFloat("_Up", 0.40f);
            }
            ShowsMap = map != null;
        }

        void ScreenMap(bool reverse)
        {
            screenOn = Mathf.Clamp(Runner.EngineSeconds, 0f, StartUpS);   // starts up with the car, not with the view
            if (map == null) return;
            if (maps == null) maps = Runner.GetComponent<Minimap>();
            bool on = maps != null && GameSettings.Minimap && !reverse && maps.Map.Ensure(Runner, maps.ViewM);
            On(map, on);
            if (!on) return;
            TownMap town = maps.Map; var ego = Runner.Sim.Ego; float dt = Time.deltaTime;
            // Where the car is drawn, not where the last step left it, or the map would move in jerks.
            Vector3 p = Runner.EgoDrawPos; float heading = (90f - transform.eulerAngles.y) * Mathf.Deg2Rad;
            float want = Mathf.Lerp(MapSlowM, MapFastM, Mathf.Clamp01(Mathf.Abs((float)ego.Speed) * 3.6f / 90f));
            bool fresh = mapWide <= 0f;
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
