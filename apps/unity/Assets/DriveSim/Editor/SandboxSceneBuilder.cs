// Builds the sandbox scene from code, so nobody has to wire cubes, prefabs and camera offsets by hand.
// Menu: DriveSim -> Build sandbox scene. Safe to run again: it replaces the scene and its own assets.
//
// This exists because the hand-built version is easy to get subtly wrong. The camera offset in particular:
// parent a camera to the car body and the body's scale multiplies every offset you give it.
using System.IO;
using DriveSim.Game;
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
        const string TrackFileName = "track.roundabout.yield.001.json";

        // A car is roughly 1.8 m wide, 1.4 m tall, 4.5 m long. The sim is 1:1 in metres, and the length has
        // to lie on z: TrackRunner sets the root's rotation to 90 - heading, so local +z points along travel.
        static readonly Vector3 CarSize = new Vector3(1.8f, 1.4f, 4.5f);

        [MenuItem("DriveSim/Build sandbox scene")]
        public static void Build()
        {
            // Runs straight away. Deferring through EditorApplication.delayCall was there to get the save
            // prompt out of the menu's IMGUI callback; with the prompt gone it bought nothing and added a
            // way for the click to do nothing at all - a queued delegate is dropped by a domain reload.
            Debug.Log("Sandbox scene: menu item clicked.");
            // No "save your open scene?" prompt. It was the one modal in the path, it is what triggered the
            // OnGUIDepth complaint, and a prompt that can silently swallow the whole build is worse than
            // losing a throwaway scene. Save your work before running this.
            try { Construct(); }
            catch (System.Exception ex)
            {
                // Without this the only trace of a mid-build failure is a half-written scene.
                Debug.LogError("Sandbox scene build FAILED: " + ex);
                throw;
            }
        }

        static void Construct()
        {
            Debug.Log("Sandbox scene: building...");
            Directory.CreateDirectory(SceneDir);
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(MaterialDir);
            AssetDatabase.Refresh();

            Material egoMat = MakeMaterial("Ego", new Color(0.85f, 0.25f, 0.20f));
            Material npcMat = MakeMaterial("Npc", new Color(0.20f, 0.45f, 0.85f));
            Material groundMat = MakeMaterial("Ground", new Color(0.32f, 0.33f, 0.35f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 200 x 200 m of ground, dropped half a car height so the body sits on it rather than in it.
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -CarSize.y * 0.5f, 0f);
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            Paint(ground, groundMat);

            // The root is deliberately unscaled. Children inherit scale, so hanging the camera off a body
            // scaled 1.8/1.4/4.5 would turn "7 m behind" into 31.5 m and skew its rotation with it.
            var egoRoot = new GameObject("EgoRoot");
            egoRoot.transform.position = Vector3.zero;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(egoRoot.transform, false);
            body.transform.localScale = CarSize;
            Paint(body, egoMat);

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 60f;
                cam.transform.SetParent(egoRoot.transform, false);
                cam.transform.localPosition = new Vector3(0f, 2.5f, -7f);
                cam.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
            }

            // The track itself: lanes and zones drawn from the same JSON the sim loads. Sits just above the
            // ground plane so the road does not fight it for the same pixels.
            var viewGo = new GameObject("TrackView");
            viewGo.transform.position = new Vector3(0f, -CarSize.y * 0.5f + 0.02f, 0f);
            TrackView view = viewGo.AddComponent<TrackView>();
            view.TrackFile = TrackFileName;

            GameObject npcPrefab = BuildNpcPrefab(npcMat);

            var runnerGo = new GameObject("TrackRunner");
            TrackRunner runner = runnerGo.AddComponent<TrackRunner>();
            runner.TrackFile = TrackFileName;
            runner.Seed = 1;
            runner.EgoView = egoRoot.transform;
            runner.NpcPrefab = npcPrefab;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("Sandbox scene built: " + ScenePath + " - open it and press Play.");
        }

        static GameObject BuildNpcPrefab(Material mat)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            temp.name = "Npc";
            temp.transform.localScale = CarSize;
            Paint(temp, mat);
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
