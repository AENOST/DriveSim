// A look at the town without a person: compiles the shaders, checks the textures, takes pictures: six on a clear day, then rain, fog and evening. Outside Assets on purpose:
// copy it to Assets/DriveSim/Editor of a TEST worktree, and do not commit it there. Then:
//   Unity.exe -batchmode -projectPath <worktree>\apps\unity -executeMethod DriveSim.EditorTools.TownCheck.Run -logFile <results>\towncheck.log
// (no -nographics and no -quit: it needs the graphics card, and quits by itself). Pictures and report.txt go to the
// folder in the environment variable TOWNCHECK_OUT. Exit code 0 = no shader or import problem found.
using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text;
using DriveSim.Game; using DriveSim.Sim; using UnityEditor; using UnityEditor.Rendering; using UnityEditor.SceneManagement; using UnityEngine;
namespace DriveSim.EditorTools
{
    public static class TownCheck
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static object Get(object o, string f) { return o.GetType().GetField(f, Any).GetValue(o); }
        static object Call(object o, string m, params object[] a) { return o.GetType().GetMethod(m, Any).Invoke(o, a); }
        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("TOWNCHECK_OUT"); if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath("TownCheck"); Directory.CreateDirectory(dir);
            var r = new StringBuilder(); bool bad = false; int code = 1;
            try
            {
                r.AppendLine(Application.unityVersion + ", " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType + ", colour space " + QualitySettings.activeColorSpace);
                foreach (string n in new[] { "Houses/TownHouse", "Houses/TownLeaf", "Sky", "Look/Surface", "Look/Glow", "Look/Rain", "Look/Post" })
                {
                    var s = Resources.Load<Shader>("DriveSim/" + n);
                    if (s == null) { r.AppendLine("SHADER MISSING " + n); bad = true; continue; }
                    r.AppendLine("shader " + s.name + ": supported " + s.isSupported + ", errors " + ShaderUtil.ShaderHasError(s)); if (!s.isSupported || ShaderUtil.ShaderHasError(s)) bad = true;
                    foreach (var m in ShaderUtil.GetShaderMessages(s)) r.AppendLine("  " + m.severity + " line " + m.line + ": " + m.message + " [" + m.platform + "]");
                }
                foreach (string f in new[] { "DriveSim/Houses/", "DriveSim/CC0/Houses/" }) foreach (var t in Resources.LoadAll<Texture>(f))
                {
                    var ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter; bool normal = t.name.EndsWith("_n");
                    bool ok = t is Texture2D && ti != null && (ti.textureType == TextureImporterType.NormalMap) == normal; if (!ok) bad = true;
                    r.AppendLine((ok ? "texture " : "TEXTURE WRONG ") + t.name + " " + t.GetType().Name + " " + t.width + "x" + t.height + " " + (ti != null ? ti.textureType.ToString() : "?") + " mips " + t.mipmapCount);
                }
                SandboxSceneBuilder.Build();
                foreach (var l in UnityEngine.Object.FindObjectsByType<SceneLook>()) Call(l, "Awake");
                foreach (var v in UnityEngine.Object.FindObjectsByType<TrackView>()) v.Rebuild();   // the scene builder names the track after the view has drawn the default one
                var town = UnityEngine.Object.FindObjectsByType<TownDressing>()[0]; var watch = System.Diagnostics.Stopwatch.StartNew(); town.Rebuild(); r.AppendLine("town rebuilt in " + watch.ElapsedMilliseconds + " ms (editor, whole town drawn far)");
                var cam = Camera.main; cam.transform.SetParent(null); foreach (var b in cam.GetComponents<MonoBehaviour>()) b.enabled = false; foreach (var g in GameObject.Find("EgoRoot").GetComponentsInChildren<Renderer>(true)) g.enabled = false;
                cam.fieldOfView = 42.6f; cam.nearClipPlane = 0.1f;   // the mock-ups' 26 mm lens on 36 mm film, 16:9
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                var shots = new[] {
                    Tuple.Create("1-centre", new Vector3(-170f, 1.5f, -3.2f), new Vector3(-140f, 2.0f, -4.2f)), Tuple.Create("2-wooden-street", new Vector3(-470f, 1.35f, 156.4f), new Vector3(-435f, 3.0f, 157f)),
                    Tuple.Create("3-villas", new Vector3(-330f, 1.35f, -781.9f), new Vector3(-295f, 2.2f, -781f)), Tuple.Create("4-country-road", new Vector3(-1180f, 1.35f, 1058.2f), new Vector3(-1140f, 2.2f, 1058.6f)),
                    Tuple.Create("5-junction", new Vector3(-120f, 1.35f, -1.9f), new Vector3(-90f, 1.6f, -1.9f)), Tuple.Create("6-close-up", new Vector3(-155f, 1.6f, -4.2f), new Vector3(-150f, 1.4f, -9f)) };
                var director = UnityEngine.Object.FindObjectsByType<LookDirector>()[0]; var runs = new List<Tuple<string, Vector3, Vector3, Weather, bool, GraphicsLevel>>();
                foreach (var s in shots) runs.Add(Tuple.Create(s.Item1, s.Item2, s.Item3, Weather.Clear, false, GraphicsLevel.Full));
                foreach (int k in new[] { 0, 1 }) foreach (bool evening in new[] { false, true }) foreach (Weather w in new[] { Weather.Clear, Weather.Rain, Weather.Fog })
                    if (evening || w != Weather.Clear) runs.Add(Tuple.Create(shots[k].Item1 + "-" + w.ToString().ToLowerInvariant() + (evening ? "-evening" : "-day"), shots[k].Item2, shots[k].Item3, w, evening, GraphicsLevel.Full));
                foreach (var g in new[] { GraphicsLevel.Medium, GraphicsLevel.Simple }) runs.Add(Tuple.Create("1-centre-rain-evening-" + g.ToString().ToLowerInvariant(), shots[0].Item2, shots[0].Item3, Weather.Rain, true, g));
                foreach (var shot in runs)
                {
                    foreach (var q in ((IDictionary)Get(town, "squares")).Values)
                    {
                        var a = (Rect)Get(q, "Area"); Vector3 p = shot.Item2; float dx = Mathf.Max(0f, Mathf.Max(a.xMin - p.x, p.x - a.xMax)), dy = Mathf.Max(0f, Mathf.Max(a.yMin - p.z, p.z - a.yMax));
                        bool near = Mathf.Sqrt(dx * dx + dy * dy) < town.DetailM;
                        if (near && Get(q, "NearGo") == null) { Call(town, "ShowNear", q); Call(town, "BuildHouses", q, int.MaxValue); } else if (!near) Call(town, "DropNear", q);
                    }
                    cam.transform.position = shot.Item2; cam.transform.LookAt(shot.Item3); cam.targetTexture = rt; director.Apply(shot.Item4, shot.Item5, shot.Item6); director.Follow(); cam.Render(); director.Follow(); cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
                    int pink = 0; foreach (var c in tex.GetPixels32()) if (c.r > 240 && c.g < 20 && c.b > 240) pink++; if (pink > 200) bad = true;
                    File.WriteAllBytes(Path.Combine(dir, shot.Item1 + ".jpg"), tex.EncodeToJPG(90)); r.AppendLine(shot.Item1 + ": pink pixels " + pink);
                }
                cam.targetTexture = null; RenderTexture.active = null; code = bad ? 2 : 0;
            }
            catch (Exception e) { r.AppendLine("FAILED: " + e); }
            r.AppendLine("exit code " + code); File.WriteAllText(Path.Combine(dir, "report.txt"), r.ToString()); Debug.Log(r.ToString()); EditorApplication.Exit(code);
        }
    }
}
