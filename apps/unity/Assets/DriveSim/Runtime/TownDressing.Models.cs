// CC0 models in the town (Kirill, 2026-12-22, after two mock-ups: "that looks much better"): Quaternius trees,
// bushes, flowers and grass, and the villas at the edge of town recoloured falu red and pale yellow. Licences and
// sources: apps/unity/ASSETS.md (ADR-0015, CC0 only).
//
// How they are drawn (2026-12-22, third version). Every model tree, bush and villa is a placement: which model, where,
// which colours. The town is cut into DetailCell squares. A square the camera is near is drawn from the models, merged
// into one mesh per colour (Mesh.CombineMeshes) when it comes near and thrown away when it is left behind; a square
// further off is drawn with light stand-ins in the same size and colours. So the models are everywhere the learner
// drives, and only a handful of squares cost anything. Earlier versions copied every triangle of every model into the
// town: 20.5 M triangles, then 11.1 M with a budget that ran out before the villa streets got a single birch
// (measured on Kirill's PC).
//
// The meshes must be readable: ThirdPartyModelImport (Editor) switches Read/Write on for everything under
// Assets/ThirdParty. If a model is missing or not readable, the code-built tree or house is drawn instead, so the
// town never has holes. Outside Play the Scene view shows the stand-ins.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        [Tooltip("Use the CC0 models (trees, bushes, villas) where they exist; off = everything code-built, as before.")]
        public bool UseModels = true;
        [Tooltip("Degrees to turn every model if their fronts do not face the road after import.")]
        public float ModelFrontYaw = 0f;
        [Tooltip("Squares of the town within this many metres of the camera are drawn with the models; the rest with light stand-ins.")]
        public float DetailM = 90f;
        [Tooltip("The same on a phone.")]
        public float DetailPhoneM = 60f;
        int modelTrees, modelVillas, modelBits;

        const string ModelRoot = "DriveSim/CC0/";
        // The lighter variants only (BirchTree_4 and CommonTree_1/2 are 2.3-2.9 k triangles; these 1.6-1.7 k).
        static readonly string[] Birches = { "BirchTree_1", "BirchTree_2", "BirchTree_3", "BirchTree_5" };
        static readonly string[] LeafTrees = { "CommonTree_3" };
        static readonly string[] Villas = { "1Story_GableRoof_Mat", "2Story_GableRoof_Mat", "2Story_Sidehouse_Mat" };
        static readonly string[] GardenBits = { "Bush_1", "Bush_2", "Flowers", "Grass_Short", "Plant_2" };   // not BushBerries (900 triangles)

        // ---- LOOK: the Visual lane may change anything between here and END LOOK. Rules: docs/agents/figures.md
        // Material name in the model -> colour. Quaternius ships linear colours; these are the same converted to sRGB,
        // as in the approved mock-up. "facade" and "roof" are replaced per house.
        static readonly Dictionary<string, Color> ModelColours = new Dictionary<string, Color>
        {
            { "Green", new Color(0.29f, 0.38f, 0.25f) }, { "DarkGreen", new Color(0.22f, 0.29f, 0.19f) },
            { "White", new Color(0.95f, 0.95f, 0.93f) }, { "Black", new Color(0.20f, 0.20f, 0.20f) },
            { "Wood", new Color(0.38f, 0.27f, 0.25f) }, { "DarkWood", new Color(0.28f, 0.18f, 0.12f) },
            { "Berry", new Color(0.64f, 0.15f, 0.19f) }, { "Cyan", new Color(0.36f, 0.42f, 0.70f) },
            { "Yellow", new Color(0.86f, 0.74f, 0.33f) }, { "Leaves", new Color(0.38f, 0.35f, 0.29f) },
            { "Light", new Color(0.95f, 0.94f, 0.89f) }, { "Dark", new Color(0.35f, 0.34f, 0.31f) },
            { "Glass", new Color(0.24f, 0.31f, 0.36f) }, { "Windows", new Color(0.24f, 0.31f, 0.36f) },
            { "DarkBrown", new Color(0.30f, 0.21f, 0.15f) },   // the flat-roofed villa's door (was drawn grey)
        };
        static readonly Color BirchBark = new Color(0.75f, 0.77f, 0.73f);
        static readonly Color[] VillaFacades = { new Color(0.55f, 0.18f, 0.12f), new Color(0.91f, 0.83f, 0.54f), new Color(0.55f, 0.18f, 0.12f), new Color(0.88f, 0.88f, 0.83f) };
        static readonly Color VillaRoof = new Color(0.23f, 0.25f, 0.27f);
        // ---- END LOOK

        sealed class ModelPart { public Vector3[] V, N; public int[] T; public string Mat; }
        sealed class ModelMesh { public readonly List<ModelPart> Parts = new List<ModelPart>(); public Vector3 Size; public Mesh Shared; public string[] Mats; }
        static readonly Dictionary<string, ModelMesh> modelCache = new Dictionary<string, ModelMesh>();
        static bool warnedUnreadable;
        static int townsAlive;

        /// <summary>The last town to go takes the shared model meshes with it: nothing else frees them, and in the editor
        /// every Play left another set in memory.</summary>
        void OnDisable()
        {
            if (--townsAlive > 0) return;
            townsAlive = 0;
            foreach (var mm in modelCache.Values) if (mm != null && mm.Shared != null) Remove(mm.Shared);
            modelCache.Clear();
        }

        /// <summary>The model's triangles in its own frame, moved so it stands on y = 0 centred over the origin. Null when
        /// it is not there or not readable (then the caller draws the code-built thing).</summary>
        ModelMesh LoadModel(string folder, string name)
        {
            if (!UseModels) return null;
            string key = folder + "/" + name;
            ModelMesh mm;
            if (modelCache.TryGetValue(key, out mm) && (mm == null || mm.Shared != null)) return mm;   // Shared can be gone after a reload
            modelCache[key] = null;
            var asset = Resources.Load<GameObject>(ModelRoot + key);
            if (asset == null) return null;
            mm = new ModelMesh();
            var arrays = new List<Vector3[]>();
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (var mf in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; if (mesh == null) continue;
                if (!mesh.isReadable)
                {
                    if (!warnedUnreadable) { Debug.LogWarning("TownDressing: " + key + " is not readable; drawing code-built trees and houses. Reimport Assets/ThirdParty (ThirdPartyModelImport turns Read/Write on)."); warnedUnreadable = true; }
                    return null;
                }
                var mr = mf.GetComponent<MeshRenderer>();
                Matrix4x4 m = mf.transform.localToWorldMatrix;   // the asset's own frame, axis conversion included
                Vector3[] v = mesh.vertices, n = mesh.normals;
                var wv = new Vector3[v.Length]; var wn = new Vector3[v.Length]; arrays.Add(wv);
                for (int i = 0; i < v.Length; i++)
                {
                    wv[i] = m.MultiplyPoint3x4(v[i]);
                    wn[i] = n.Length == v.Length ? m.MultiplyVector(n[i]).normalized : Vector3.up;
                    lo = Vector3.Min(lo, wv[i]); hi = Vector3.Max(hi, wv[i]);
                }
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    string mat = mr != null && sub < mr.sharedMaterials.Length && mr.sharedMaterials[sub] != null ? mr.sharedMaterials[sub].name : "";
                    mm.Parts.Add(new ModelPart { V = wv, N = wn, T = mesh.GetTriangles(sub), Mat = mat });
                }
            }
            if (mm.Parts.Count == 0 || hi.x <= lo.x) return null;
            Vector3 foot = new Vector3((lo.x + hi.x) * 0.5f, lo.y, (lo.z + hi.z) * 0.5f);
            foreach (var arr in arrays) for (int i = 0; i < arr.Length; i++) arr[i] -= foot;
            mm.Size = hi - lo;
            BuildShared(mm, name);
            modelCache[key] = mm;
            return mm;
        }

        /// <summary>One mesh per model, a submesh per material, each submesh with its own run of vertices so merging one
        /// colour never drags the others along.</summary>
        static void BuildShared(ModelMesh mm, string name)
        {
            var mats = new List<string>(); var v = new List<Vector3>(); var n = new List<Vector3>(); var tris = new List<List<int>>();
            foreach (var part in mm.Parts) if (!mats.Contains(part.Mat)) mats.Add(part.Mat);
            foreach (string mat in mats)
            {
                var t = new List<int>();
                foreach (var part in mm.Parts)
                {
                    if (part.Mat != mat) continue;
                    var index = new Dictionary<int, int>();
                    foreach (int i in part.T)
                    {
                        int at;
                        if (!index.TryGetValue(i, out at)) { index[i] = at = v.Count; v.Add(part.V[i]); n.Add(part.N[i]); }
                        t.Add(at);
                    }
                }
                tris.Add(t);
            }
            var mesh = new Mesh { name = "CC0 " + name, hideFlags = HideFlags.DontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.subMeshCount = tris.Count;
            for (int k = 0; k < tris.Count; k++) mesh.SetTriangles(tris[k], k);
            mm.Shared = mesh; mm.Mats = mats.ToArray(); mm.Parts.Clear();
        }

        // ---- squares of the town: the models near the camera, stand-ins further off

        struct Placement { public ModelMesh Model; public Matrix4x4 At; public System.Func<string, Color> ColourOf; }
        sealed class Square
        {
            public readonly List<Placement> Models = new List<Placement>();
            public readonly Dictionary<Color, Batch> Far = new Dictionary<Color, Batch>();
            public Rect Area; public GameObject FarGo, NearGo;
        }
        readonly Dictionary<long, Square> squares = new Dictionary<long, Square>();
        const float DetailCell = 125f;
        Camera eyeCam; bool firstLook;

        Square SquareAt(Vector2 p)
        {
            int x = Mathf.FloorToInt(p.x / DetailCell), y = Mathf.FloorToInt(p.y / DetailCell);
            Square q; long key = CellKey(x, y);
            if (!squares.TryGetValue(key, out q)) squares[key] = q = new Square { Area = new Rect(x * DetailCell, y * DetailCell, DetailCell, DetailCell) };
            return q;
        }

        /// <summary>A model standing at p, turned to yaw (degrees, Unity: +Z goes to (sin, cos)) and scaled by s.
        /// colourOf maps a material name to the colour drawn.</summary>
        void Stamp(ModelMesh mm, Vector2 p, float yaw, float s, System.Func<string, Color> colourOf)
        {
            SquareAt(p).Models.Add(new Placement { Model = mm, ColourOf = colourOf, At = Matrix4x4.TRS(V(p, 0f), Quaternion.Euler(0f, yaw + ModelFrontYaw, 0f), Vector3.one * s) });
        }

        /// <summary>Draw what `draw` draws into the stand-ins of p's square instead of the town itself.</summary>
        void StandIn(Vector2 p, System.Action draw)
        {
            var town = batches; batches = SquareAt(p).Far;
            try { draw(); } finally { batches = town; }
        }

        /// <summary>The stand-ins' meshes, all shown to begin with. Called at the end of Rebuild.</summary>
        void FlushSquares()
        {
            foreach (var q in squares.Values)
            {
                q.FarGo = Child("far", transform);
                foreach (var kv in q.Far) Draw(kv.Key, kv.Value, q.FarGo.transform);
                q.Far.Clear();
            }
            firstLook = true;
        }

        void ClearSquares()
        {
            foreach (var q in squares.Values) { DropNear(q); if (q.FarGo != null) DropMeshes(q.FarGo); }
            squares.Clear();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || squares.Count == 0) return;
            if (eyeCam == null || !eyeCam.isActiveAndEnabled) eyeCam = Camera.main;
            if (eyeCam == null) return;
            Vector3 at = transform.InverseTransformPoint(eyeCam.transform.position); Vector2 eye = new Vector2(at.x, at.z);
            float near = Application.isMobilePlatform ? DetailPhoneM : DetailM;
            int budget = firstLook ? int.MaxValue : 1;   // one new square a frame, so driving into it never stutters
            firstLook = false;
            foreach (var q in squares.Values)
            {
                float dx = Mathf.Max(0f, Mathf.Max(q.Area.xMin - eye.x, eye.x - q.Area.xMax)), dy = Mathf.Max(0f, Mathf.Max(q.Area.yMin - eye.y, eye.y - q.Area.yMax));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (q.NearGo == null) { if (d < near && budget > 0) { budget--; ShowNear(q); } }
                else if (d > near + 40f) DropNear(q);   // 40 m of slack: turning round on the spot does not flicker
            }
        }

        void ShowNear(Square q)
        {
            var byColour = new Dictionary<Color, List<CombineInstance>>();
            foreach (var pl in q.Models)
                for (int k = 0; k < pl.Model.Mats.Length; k++)
                {
                    Color c = pl.ColourOf(pl.Model.Mats[k]); List<CombineInstance> l;
                    if (!byColour.TryGetValue(c, out l)) byColour[c] = l = new List<CombineInstance>();
                    l.Add(new CombineInstance { mesh = pl.Model.Shared, subMeshIndex = k, transform = pl.At });
                }
            q.NearGo = Child("near", transform);
            foreach (var kv in byColour)
            {
                var m = new Mesh { name = "near", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(kv.Value.ToArray(), true, true);
                Show(m, kv.Key, q.NearGo.transform);
            }
            if (q.FarGo != null) q.FarGo.SetActive(false);
        }

        void DropNear(Square q)
        {
            if (q.NearGo == null) return;
            DropMeshes(q.NearGo); Remove(q.NearGo); q.NearGo = null;
            if (q.FarGo != null) q.FarGo.SetActive(true);
        }

        static string BaseName(string mat)
        {
            // Unity may suffix imported material names (" (Instance)", ".001"); match on the part before.
            int cut = mat.IndexOfAny(new[] { ' ', '.' });
            return cut > 0 ? mat.Substring(0, cut) : mat;
        }

        static Color NatureColour(string mat)
        {
            Color c; return ModelColours.TryGetValue(BaseName(mat), out c) ? c : new Color(0.5f, 0.5f, 0.5f);
        }

        /// <summary>A model tree (a birch two times in three). Height about 6.5 m x scale, like the code-built tree, so
        /// placement and the solid trunk are unchanged.</summary>
        bool ModelTree(Vector2 p, float scale)
        {
            if (!UseModels) return false;
            bool birch = rng.NextDouble() < 0.67;
            var mm = LoadModel("Nature", birch ? Birches[rng.Next(Birches.Length)] : LeafTrees[rng.Next(LeafTrees.Length)]);
            if (mm == null || mm.Size.y < 0.01f) return false;
            modelTrees++;
            float h = 6.5f * scale * (birch ? 1.1f : 0.95f), k = h / mm.Size.y, r = Mathf.Max(mm.Size.x, mm.Size.z) * k * 0.42f;
            Stamp(mm, p, (float)rng.NextDouble() * 360f, k, birch ? (System.Func<string, Color>)BirchColour : NatureColour);
            StandIn(p, () =>
            {
                Box(Get(birch ? BirchBark : ModelColours["Wood"]), V(p, 0f), 0.3f * scale, h * 0.45f, 0.3f * scale, 0f);
                Crown(Get(ModelColours["Green"]), V(p, h * 0.28f), r, h * 0.72f);
            });
            return true;
        }

        static Color BirchColour(string mat) { return BaseName(mat) == "White" ? BirchBark : NatureColour(mat); }

        /// <summary>Something small and green: a bush, flowers, a tuft of grass. Not solid, and not drawn from afar.</summary>
        bool ModelBit(Vector2 p, string name, float h)
        {
            var mm = LoadModel("Nature", name);
            if (mm == null || mm.Size.y < 0.01f) return false;
            modelBits++;
            Stamp(mm, p, (float)rng.NextDouble() * 360f, h / mm.Size.y, NatureColour);
            return true;
        }

        void GardenBit(Vector2 p)
        {
            string name = GardenBits[rng.Next(GardenBits.Length)];
            ModelBit(p, name, name.StartsWith("Bush") ? 1.1f : name == "Grass_Short" ? 0.45f : 0.7f);
        }

        /// <summary>A CC0 villa instead of a code-built box, its front to the road; recoloured falu red, pale yellow or
        /// white. Fitted to the lot's width along the road; the solid footprint is the model's own.</summary>
        bool ModelVilla(Vector2 p, Vector2 along, Vector2 out_, float w, float depth)
        {
            string model = Villas[rng.Next(Villas.Length)];
            var mm = LoadModel("Buildings", model);
            if (mm == null || mm.Size.x < 0.01f) return false;
            modelVillas++;
            float k = Mathf.Min(w / mm.Size.x, depth / Mathf.Max(0.01f, mm.Size.z));
            float yaw = Mathf.Atan2(-out_.x, -out_.y) * Mathf.Rad2Deg;   // front (+Z) towards the road
            Color facade = VillaFacades[rng.Next(VillaFacades.Length)];
            Stamp(mm, p, yaw, k, m =>
            {
                string b = BaseName(m);
                if (b == "Main" || b == "Bricks") return facade;
                if (b == "RoofBricks" || b == "Roof") return VillaRoof;
                return NatureColour(m);
            });
            StandIn(p, () => FarVilla(p, along, -out_, mm.Size * k, facade, model.Contains("Gable")));
            Solids.Add(Obstacle.Box(new Vec2(p.x, p.y), new Vec2(along.x, along.y), mm.Size.x * k * 0.5f, mm.Size.z * k * 0.5f));
            // A front garden between the house and the pavement.
            float front = mm.Size.z * k * 0.5f;
            for (int g = 0; g < 5; g++)
            {
                Vector2 q = p - out_ * (front + 1.2f + (float)rng.NextDouble() * 2.2f) + along * (((float)rng.NextDouble() - 0.5f) * w * 0.9f);
                if (RoadEdge(q) > 1.2f && Free(q, 0.5f)) GardenBit(q);
            }
            return true;
        }

        /// <summary>The villa seen from a distance: walls and a pitched roof with its gable to the road, as the gabled
        /// models have; the flat-roofed one is a box with a dark top.</summary>
        void FarVilla(Vector2 p, Vector2 along, Vector2 toRoad, Vector3 size, Color facade, bool gable)
        {
            float wall = gable ? size.y * 0.62f : size.y * 0.95f, hx = size.x * 0.5f, hz = size.z * 0.5f;
            float yaw = Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg;
            Box(Get(facade), V(p, 0f), size.x * 0.94f, wall, size.z * 0.94f, yaw);
            if (!gable) { Box(Get(VillaRoof), V(p, wall), size.x, size.y - wall, size.z, yaw); return; }
            Vector3 a = V(p - along * hx + toRoad * hz, wall), b = V(p + along * hx + toRoad * hz, wall);
            Vector3 c = V(p + along * hx - toRoad * hz, wall), d = V(p - along * hx - toRoad * hz, wall);
            Vector3 e = V(p + toRoad * hz, size.y), f = V(p - toRoad * hz, size.y);   // the ridge, front to back
            Batch roof = Get(VillaRoof), walls = Get(facade);
            Up(roof, a, e, f); Up(roof, a, f, d); Up(roof, b, e, f); Up(roof, b, f, c);
            Vector3 mid = V(p, wall);
            Outward(walls, a, b, e, mid); Outward(walls, d, c, f, mid);
        }

        static void Up(Batch t, Vector3 a, Vector3 b, Vector3 c) { if (Vector3.Cross(b - a, c - a).y >= 0f) t.Tri(a, b, c); else t.Tri(a, c, b); }
        static void Outward(Batch t, Vector3 a, Vector3 b, Vector3 c, Vector3 from)
        { if (Vector3.Dot(Vector3.Cross(b - a, c - a), a - from) >= 0f) t.Tri(a, b, c); else t.Tri(a, c, b); }
    }
}
