// Checks the people models in the real Unity: import settings, joints, size, and pictures of everybody mid-stride. Not part of
// the game. Copy it to Assets/DriveSim/Editor of a TEST worktree and run:
//   Unity.exe -batchmode -projectPath <worktree>\apps\unity -executeMethod DriveSim.EditorTools.PeopleCheck.Run -logFile <results>\peoplecheck.log
// (no -nographics and no -quit: it needs the graphics card, and quits by itself). Pictures and people.txt go to the folder in
// the environment variable PEOPLECHECK_OUT. Exit code 0 = nothing wrong found.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DriveSim.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DriveSim.EditorTools
{
    public static class PeopleCheck
    {
        const string Folder = "Assets/ThirdParty/Mint/Resources/DriveSim/CC0/People";
        const int Bodies = 15, W = 1920, H = 1080;

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("PEOPLECHECK_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath("PeopleCheck");
            Directory.CreateDirectory(dir);
            var r = new StringBuilder(); bool bad = false; int code = 1;
            try
            {
                r.AppendLine(Application.unityVersion + ", " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType);
                foreach (string file in AssetDatabase.FindAssets("t:Model", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p))
                {
                    var im = (ModelImporter)AssetImporter.GetAtPath(file); var go = AssetDatabase.LoadAssetAtPath<GameObject>(file);
                    var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    bool ok = im.animationType == ModelImporterAnimationType.Generic && !im.optimizeGameObjects && skins.Length == 3 && skins.All(s => s.bones.Length > 0 && s.bones.All(b => b != null));
                    bad |= !ok;
                    r.AppendLine((ok ? "model " : "MODEL WRONG ") + go.name + ": " + im.animationType + ", animator " + (go.GetComponent<Animator>() != null) + ", " +
                        string.Join(", ", skins.Select(s => s.name + " " + s.sharedMesh.triangles.Length / 3 + " tris " + s.bones.Length + " bones").ToArray()));
                }

                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(45f, 150f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.52f, 0.56f);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 6f;
                var cam = new GameObject("cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.78f, 0.85f); cam.nearClipPlane = 0.05f;
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                cam.targetTexture = rt;

                var people = new List<PedestrianFigure>();
                for (int b = 0; b < Bodies; b++)
                {
                    var f = PedestrianFigure.Build(b * 4, null); f.Become("check" + b, b * 4); people.Add(f);
                    bool simple = f.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0; if (simple) { bad = true; r.AppendLine("STAND-IN DRAWN for body " + b); }
                    // One and a half seconds of walking towards the camera, so that everybody is caught mid-stride.
                    float x = (b - (Bodies - 1) / 2f) * 1.05f; const float dt = 1f / 60f;
                    for (int i = 0; i <= 90; i++) f.Pose(new Vector3(x, 0f, (90 - i) * dt * 1.3f), 180f, PedestrianFigure.Doing.Strolling, 0f, i == 0 ? 0f : dt);
                    var box = new Bounds(f.transform.position, Vector3.zero);
                    foreach (var s in f.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s.name.StartsWith("near"))
                    {
                        var m = new Mesh(); s.BakeMesh(m, true); foreach (var v in m.vertices) box.Encapsulate(s.transform.TransformPoint(v)); UnityEngine.Object.DestroyImmediate(m);
                    }
                    bool size = simple || box.size.y > 1f && box.size.y < 2.1f && box.min.y > -0.06f && box.min.y < 0.06f; bad |= !size;
                    r.AppendLine((size ? "size " : "SIZE WRONG ") + f.name + ": " + box.size.y.ToString("F2") + " m tall, lowest point " + box.min.y.ToString("F3"));
                }

                Action<string, Vector3, Vector3, float> shoot = (name, at, to, fov) =>
                {
                    cam.transform.position = at; cam.transform.LookAt(to); cam.fieldOfView = fov; cam.Render(); cam.Render();
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                    int pink = tex.GetPixels32().Count(c => c.r > 240 && c.g < 20 && c.b > 240); bad |= pink > 200;
                    File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90)); r.AppendLine(name + ": pink pixels " + pink);
                };
                shoot("people-1-all", new Vector3(0f, 1.4f, -14f), new Vector3(0f, 0.9f, 0f), 34f);
                for (int g = 0; g < 3; g++) { float x = (g - 1) * 5.25f; shoot("people-" + (g + 2) + "-close", new Vector3(x, 1.4f, -4.6f), new Vector3(x, 0.92f, 0f), 38f); }
                shoot("people-5-side", new Vector3(-13f, 1.4f, -2.5f), new Vector3(-6f, 0.9f, 0f), 34f);
                cam.targetTexture = null; RenderTexture.active = null; code = bad ? 2 : 0;
            }
            catch (Exception e) { r.AppendLine("FAILED: " + e); }
            r.AppendLine("exit code " + code);
            File.WriteAllText(Path.Combine(dir, "people.txt"), r.ToString()); Debug.Log(r.ToString());
            EditorApplication.Exit(code);
        }
    }
}
