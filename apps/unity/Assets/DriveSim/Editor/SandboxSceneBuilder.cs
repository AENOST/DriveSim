// Builds the sandbox scene from code, so nobody has to wire cubes, prefabs and camera offsets by hand.
// Menu: DriveSim -> Build sandbox scene. Safe to run again: it replaces the scene and its own assets.
//
// This exists because the hand-built version is easy to get subtly wrong. The camera offset in particular:
// parent a camera to the car body and the body's scale multiplies every offset you give it.
using System.IO;
using DriveSim.Game;
using DriveSim.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.EditorTools
{
    public static class SandboxSceneBuilder
    {
        const string SceneDir = "Assets/DriveSim/Scenes";
        const string ScenePath = SceneDir + "/TrackSandbox.unity";
        const string PrefabDir = "Assets/DriveSim/Prefabs";
        const string NpcPrefabPath = PrefabDir + "/Npc.prefab";
        const string MaterialDir = "Assets/DriveSim/Materials";
        // Hela stan (the whole town, 2026-12-13) is the default; Storgatan and the first block keep menu entries.
        const string TownTrack = "track.town.helastan.001.json", StorgatanTrack = "track.town.storgatan.001.json", FirstBlockTrack = "track.town.block.001.json";

        // Metres, 1:1 with the sim. Length lies on z: TrackRunner sets the root's rotation to 90 - heading,
        // so local +z points along travel. Everything is measured up from the road, which is y = 0.
        const float CarWidth = 1.80f;
        const float CarLength = 4.50f;
        const float WheelRadius = 0.33f;
        const float WheelWidth = 0.22f;
        // Taken from the simulation rather than typed again, so the drawn wheelbase cannot drift from the
        // one the maths turns the car on.
        static readonly float WheelBase = (float)new VehicleParams().WheelBase;
        // The car is drawn with its REAR AXLE on the origin, because that is what VehicleState.Pos means.
        // Centring the body here instead makes the car pivot about its middle like a board-game piece.
        static readonly float BodyCentreZ = WheelBase * 0.5f;

        [MenuItem("DriveSim/Build sandbox scene")]
        public static void Build() { BuildWith(TownTrack); }

        [MenuItem("DriveSim/Build sandbox scene (Storgatan)")]
        public static void BuildStorgatan() { BuildWith(StorgatanTrack); }

        [MenuItem("DriveSim/Build sandbox scene (first block)")]
        public static void BuildFirstBlock() { BuildWith(FirstBlockTrack); }

        static void BuildWith(string trackFile)
        {
            // Runs straight away. Deferring through EditorApplication.delayCall was there to get the save
            // prompt out of the menu's IMGUI callback; with the prompt gone it bought nothing and added a
            // way for the click to do nothing at all - a queued delegate is dropped by a domain reload.
            Debug.Log("Sandbox scene: menu item clicked.");
            // No "save your open scene?" prompt. It was the one modal in the path, it is what triggered the
            // OnGUIDepth complaint, and a prompt that can silently swallow the whole build is worse than
            // losing a throwaway scene. Save your work before running this.
            try { Construct(trackFile); }
            catch (System.Exception ex)
            {
                // Without this the only trace of a mid-build failure is a half-written scene.
                Debug.LogError("Sandbox scene build FAILED: " + ex);
                throw;
            }
        }

        static void Construct(string trackFile)
        {
            Debug.Log("Sandbox scene: building...");
            Directory.CreateDirectory(SceneDir);
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(MaterialDir);
            AssetDatabase.Refresh();

            Material egoMat = MakeMaterial("Ego", VisualLook.LearnerPaint);
            Material npcMat = MakeMaterial("Npc", new Color(0.57f, 0.62f, 0.68f));
            Material groundMat = MakeMaterial("Ground", new Color(0.40f, 0.52f, 0.31f));   // grass: the town sits in green, not grey
            Material wheelMat = MakeMaterial("Wheel", VisualLook.Graphite);
            rimMat = MakeMaterial("Rim", new Color(0.27f, 0.33f, 0.40f));   // light alloy rims, so the wheels read as wheels
            wheelHubMat = MakeMaterial("Spoke", VisualLook.Alloy);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 6 x 6 km of ground at y = 0, which is road level for everything else here. Hela stan with its country
            // road spans about 3 x 2.4 km; the rest is fields running out into the fog, so no edge is ever seen.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(35f, 0f, 10f);
            ground.transform.localScale = new Vector3(600f, 1f, 600f);
            Paint(ground, groundMat);

            // The root is deliberately unscaled. Children inherit scale, so hanging the camera off a body
            // scaled 1.8/1.4/4.5 would turn "7 m behind" into 31.5 m and skew its rotation with it.
            var egoRoot = new GameObject("EgoRoot");
            egoRoot.transform.position = Vector3.zero;

            Transform[] frontHubs;
            BuildCar(egoRoot.transform, egoMat, wheelMat, out frontHubs);

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 60f;
                // Not parented: ChaseCamera follows with a little lag, so turns swing the picture like a real camera.
                cam.transform.SetParent(null, false);
                cam.transform.position = new Vector3(0f, 2.6f, -6.4f);
                var chase = cam.GetComponent<ChaseCamera>();
                if (chase == null) chase = cam.gameObject.AddComponent<ChaseCamera>();
                chase.Target = egoRoot.transform;
                cam.farClipPlane = 1800f;
                // The driver's view: dashboard, wheel, bonnet. Shown only from the seat (button beside Paus, or C).
                chase.Cockpit = egoRoot.AddComponent<DriverCockpit>();
            }
            // Sun, sky, haze, grass.
            new GameObject("Look").AddComponent<SceneLook>();

            // The track itself: lanes and zones drawn from the same JSON the sim loads. Sits just above the
            // ground plane so the road does not fight it for the same pixels.
            var viewGo = new GameObject("TrackView");
            viewGo.transform.position = new Vector3(0f, 0.02f, 0f);
            TrackView view = viewGo.AddComponent<TrackView>();
            view.TrackFile = trackFile;

            // Pavements, houses, trees and lamps, placed from where the roads are. Decoration only.
            var townGo = new GameObject("Town");
            TownDressing town = townGo.AddComponent<TownDressing>();
            town.TrackFile = trackFile;
            town.LaneWidth = view.LaneWidth;

            GameObject npcPrefab = BuildNpcPrefab(npcMat, wheelMat);

            var runnerGo = new GameObject("TrackRunner");
            TrackRunner runner = runnerGo.AddComponent<TrackRunner>();
            runner.TrackFile = trackFile;
            runner.Seed = 0;   // a different town every drive; the seed is logged
            runner.EgoView = egoRoot.transform;
            runner.NpcPrefab = npcPrefab;
            runner.SteeredWheels = frontHubs;
            // Pedals, steering (buttons / wheel / tilt, saved per device) and blinkers. The keyboard still works.
            runner.Controls = runnerGo.AddComponent<TouchControls>();
            // The learner's car shows their blinkers and brake lights.
            CarBody egoBody = egoRoot.GetComponentInChildren<CarBody>();
            if (egoBody != null) egoBody.Controls = runner.Controls;
            // Body lean, nose dip and rolling wheels, read from the sim.
            var feel = egoRoot.AddComponent<CarFeel>();
            feel.Runner = runner; feel.Body = egoBody != null ? egoBody.transform : null; feel.WheelRadius = WheelRadius;
            if (cam != null) { var ch = cam.GetComponent<ChaseCamera>(); ch.Runner = runner; if (ch.Cockpit != null) ch.Cockpit.Runner = runner; }
            // The speedometer, under the pause button.
            runnerGo.AddComponent<Speedometer>().Runner = runner;
            runnerGo.AddComponent<Minimap>().Runner = runner;
            runnerGo.AddComponent<FaultCoach>().Runner = runner;
            // Pause button and the settings menu (language, voice, volume, text, steering, restart, stop).
            runnerGo.AddComponent<PauseMenu>().Runner = runner;
            // The instructor plans a new route through the block each run; LessonFile is the fallback when this is off.
            runner.PlanRoute = true;
            // In the whole town a lesson of 3-5 decisions never leaves the west end; 5-9 reaches over a kilometre in
            // (measured in SimCore.Tests/HelaStan.cs, which tests with the same numbers).
            if (trackFile == TownTrack) { runner.MinDecisions = 5; runner.MaxDecisions = 9; }
            runner.LessonFile = "lesson.roundabout.exit.001.json";
#if DRIVESIM_VOICE
            // Clips are optional: missing ones are logged once and the line stays on screen.
            var voice = runnerGo.AddComponent<VoicePlayer>();
            voice.Runner = runner;
#endif

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("Sandbox scene built: " + ScenePath + " - open it and press Play.");
        }

        /// <summary>A car shape from primitives: body, cabin and four wheels. Returns the front hubs, which
        /// TrackRunner turns to the simulation's road-wheel angle.</summary>
        static void BuildCar(Transform root, Material paintMat, Material wheelMat, out Transform[] frontHubs)
        {
            // The body is built in code by CarBody (profile, glass, lamps, blinkers); the colour comes from the
            // material the caller made, so the ego car and other road users still differ at a glance.
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(root, false);
            CarBody body = bodyGo.AddComponent<CarBody>();
            body.Paint = paintMat != null ? paintMat.color : body.Paint;
            body.Length = CarLength; body.Width = CarWidth; body.CentreZ = BodyCentreZ;
            body.Rebuild();

            // Rear axle on the origin, front axle one wheelbase ahead - the geometry the model integrates.
            float track = CarWidth * 0.5f - WheelWidth * 0.5f;
            frontHubs = new Transform[2];
            // Facing +z in left-handed Unity, the car's left is -x.
            frontHubs[0] = Wheel(root, wheelMat, "WheelFL", new Vector3(-track, WheelRadius, WheelBase));
            frontHubs[1] = Wheel(root, wheelMat, "WheelFR", new Vector3(track, WheelRadius, WheelBase));
            Wheel(root, wheelMat, "WheelRL", new Vector3(-track, WheelRadius, 0f));
            Wheel(root, wheelMat, "WheelRR", new Vector3(track, WheelRadius, 0f));
        }

        /// <summary>A hub that can be steered, with the wheel mesh under it. The mesh carries the 90 degree
        /// roll that lays a cylinder on its side, so steering the hub stays a clean yaw.</summary>
        static Material rimMat, wheelHubMat;

        static Transform Wheel(Transform root, Material mat, string name, Vector3 localPos)
        {
            var hub = new GameObject(name);
            hub.transform.SetParent(root, false);
            hub.transform.localPosition = localPos;

            GameObject tyre = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tyre.name = "Tyre";
            tyre.transform.SetParent(hub.transform, false);
            tyre.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            // A Unity cylinder is 1 across and 2 tall at scale 1, so height halves into the width.
            tyre.transform.localScale = new Vector3(WheelRadius * 2f, WheelWidth * 0.5f, WheelRadius * 2f);
            Paint(tyre, mat);
            // The rim: a lighter disc a touch wider than the tyre, so it shows on both faces.
            GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rim.name = "Rim";
            rim.transform.SetParent(hub.transform, false);
            rim.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            rim.transform.localScale = new Vector3(WheelRadius * 1.25f, WheelWidth * 0.5f + 0.006f, WheelRadius * 1.25f);
            Paint(rim, rimMat);
            UnityEngine.Object.DestroyImmediate(rim.GetComponent<Collider>());
            // Five spokes on each face of the rim, dark between them, so a turning wheel is visible as turning.
            for (int side = -1; side <= 1; side += 2)
                for (int k = 0; k < 5; k++)
                {
                    GameObject spoke = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    spoke.name = "Spoke";
                    spoke.transform.SetParent(hub.transform, false);
                    spoke.transform.localRotation = Quaternion.Euler(k * 72f, 0f, 0f);
                    spoke.transform.localPosition = new Vector3(side * (WheelWidth * 0.5f + 0.012f), 0f, 0f) + spoke.transform.localRotation * new Vector3(0, WheelRadius * 0.28f, 0);
                    spoke.transform.localScale = new Vector3(0.012f, WheelRadius * 0.55f, 0.05f);
                    Paint(spoke, wheelHubMat);
                    UnityEngine.Object.DestroyImmediate(spoke.GetComponent<Collider>());
                }
            return hub.transform;
        }

        static GameObject BuildNpcPrefab(Material paintMat, Material wheelMat)
        {
            var temp = new GameObject("Npc");
            Transform[] unusedHubs;
            BuildCar(temp.transform, paintMat, wheelMat, out unusedHubs);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, NpcPrefabPath);
            UnityEngine.Object.DestroyImmediate(temp);
            return prefab;
        }

        static void Paint(GameObject go, Material mat)
        {
            if (mat == null) return;   // leave the default material rather than assigning null and going magenta
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        static Material MakeMaterial(string name, Color colour)
        {
            string path = MaterialDir + "/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) { existing.color = colour; return existing; }

            // Ask which pipeline is actually active rather than guessing from which shader exists: the URP
            // package can be installed without being the active pipeline, and picking the wrong shader for
            // the active one renders everything magenta.
            bool scriptable = GraphicsSettings.currentRenderPipeline != null;
            Shader shader = Shader.Find(scriptable ? "Universal Render Pipeline/Lit" : "Standard");
            if (shader == null) shader = Shader.Find(scriptable ? "Standard" : "Universal Render Pipeline/Lit");
            if (shader == null) { Debug.LogError("Sandbox scene: no usable shader found."); return null; }
            var m = new Material(shader);
            m.color = colour;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
