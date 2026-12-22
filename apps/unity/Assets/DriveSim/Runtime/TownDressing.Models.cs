// CC0 models in the town (Kirill, 2026-12-22, after two mock-ups: "that looks much better"): Quaternius trees,
// bushes, flowers and grass, and the villas at the edge of town recoloured falu red and pale yellow. Licences and
// sources: apps/unity/ASSETS.md (ADR-0015, CC0 only).
//
// The models are not placed as GameObjects. Their triangles are copied into the town's per-colour batches, the
// same way the code-built houses are, so a whole town of them is still a few dozen draw calls on a phone. That
// needs the meshes readable: ThirdPartyModelImport (Editor) switches Read/Write on for everything under
// Assets/ThirdParty. If a model is missing or not readable, the code-built tree or house is drawn instead, so the
// town never has holes.
//
// NOT YET SEEN IN THE EDITOR. Two things to check first: that the models stand upright and face the road (front
// assumed to be the model's +Z after import; ModelFrontYaw turns them if not), and the frame rate - a model tree has
// about ten times the triangles of a code-built one, which is why the countryside keeps code-built trees.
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

        const string ModelRoot = "DriveSim/CC0/";
        static readonly string[] Birches = { "BirchTree_1", "BirchTree_2", "BirchTree_3", "BirchTree_4", "BirchTree_5" };
        static readonly string[] LeafTrees = { "CommonTree_1", "CommonTree_2", "CommonTree_3" };
        static readonly string[] Villas = { "1Story_GableRoof_Mat", "2Story_GableRoof_Mat", "2Story_Sidehouse_Mat" };
        static readonly string[] GardenBits = { "Bush_1", "Bush_2", "BushBerries_1", "Flowers", "Grass_Short", "Plant_2" };
        bool inCountry;   // the country road keeps the lighter code-built trees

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
        };
        static readonly Color BirchBark = new Color(0.75f, 0.77f, 0.73f);
        static readonly Color[] VillaFacades = { new Color(0.55f, 0.18f, 0.12f), new Color(0.91f, 0.83f, 0.54f), new Color(0.55f, 0.18f, 0.12f), new Color(0.88f, 0.88f, 0.83f) };
        static readonly Color VillaRoof = new Color(0.23f, 0.25f, 0.27f);
        // ---- END LOOK

        sealed class ModelPart { public Vector3[] V, N; public int[] T; public string Mat; }
        sealed class ModelMesh { public readonly List<ModelPart> Parts = new List<ModelPart>(); public Vector3 Size; }
        static readonly Dictionary<string, ModelMesh> modelCache = new Dictionary<string, ModelMesh>();
        static bool warnedUnreadable;

        /// <summary>The model's triangles in its own frame, moved so it stands on y = 0 centred over the origin. Null when
        /// it is not there or not readable (then the caller draws the code-built thing).</summary>
        ModelMesh LoadModel(string folder, string name)
        {
            if (!UseModels) return null;
            string key = folder + "/" + name;
            ModelMesh mm;
            if (modelCache.TryGetValue(key, out mm)) return mm;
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
            modelCache[key] = mm;
            return mm;
        }

        /// <summary>Copies a model into the colour batches at p, turned to yaw (degrees, Unity: +Z goes to
        /// (sin, cos)), scaled by s. colourOf maps a material name to the colour drawn.</summary>
        void Stamp(ModelMesh mm, Vector2 p, float yaw, Vector3 s, System.Func<string, Color> colourOf)
        {
            Quaternion q = Quaternion.Euler(0f, yaw + ModelFrontYaw, 0f);
            Vector3 at = V(p, 0f);
            foreach (var part in mm.Parts)
            {
                var b = Get(colourOf(part.Mat));
                for (int t = 0; t + 2 < part.T.Length; t += 3)
                {
                    int i0 = part.T[t], i1 = part.T[t + 1], i2 = part.T[t + 2];
                    b.Tri(at + q * Vector3.Scale(part.V[i0], s), at + q * Vector3.Scale(part.V[i1], s), at + q * Vector3.Scale(part.V[i2], s),
                          q * part.N[i0], q * part.N[i1], q * part.N[i2]);
                }
            }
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

        /// <summary>A model tree where the town has one (a birch two times in three), the old code-built one otherwise.
        /// Height about 6.5 m x scale, like the code-built tree, so placement and the solid trunk are unchanged.</summary>
        bool ModelTree(Vector2 p, float scale)
        {
            if (inCountry) return false;
            bool birch = rng.NextDouble() < 0.67;
            var mm = LoadModel("Nature", birch ? Birches[rng.Next(Birches.Length)] : LeafTrees[rng.Next(LeafTrees.Length)]);
            if (mm == null || mm.Size.y < 0.01f) return false;
            float k = 6.5f * scale * (birch ? 1.1f : 0.95f) / mm.Size.y;
            Stamp(mm, p, (float)rng.NextDouble() * 360f, Vector3.one * k, m => birch && BaseName(m) == "White" ? BirchBark : NatureColour(m));
            return true;
        }

        /// <summary>Something small and green in a front garden: a bush, berries, flowers, a tuft of grass. Not solid.</summary>
        void GardenBit(Vector2 p)
        {
            string name = GardenBits[rng.Next(GardenBits.Length)];
            var mm = LoadModel("Nature", name);
            if (mm == null) { if (name.StartsWith("Bush")) Bush(p, 0.5f); return; }
            float h = name.StartsWith("Bush") ? 1.1f : name == "Grass_Short" ? 0.45f : 0.7f;
            Stamp(mm, p, (float)rng.NextDouble() * 360f, Vector3.one * (h / Mathf.Max(0.01f, mm.Size.y)), NatureColour);
        }

        /// <summary>A CC0 villa instead of a code-built box, its front to the road; recoloured falu red, pale yellow or
        /// white. Fitted to the lot's width along the road; the solid footprint is the model's own.</summary>
        bool ModelVilla(Vector2 p, Vector2 along, Vector2 out_, float w, float depth)
        {
            var mm = LoadModel("Buildings", Villas[rng.Next(Villas.Length)]);
            if (mm == null || mm.Size.x < 0.01f) return false;
            float k = Mathf.Min(w / mm.Size.x, depth / Mathf.Max(0.01f, mm.Size.z));
            float yaw = Mathf.Atan2(-out_.x, -out_.y) * Mathf.Rad2Deg;   // front (+Z) towards the road
            Color facade = VillaFacades[rng.Next(VillaFacades.Length)];
            Stamp(mm, p, yaw, Vector3.one * k, m =>
            {
                string b = BaseName(m);
                if (b == "Main" || b == "Bricks") return facade;
                if (b == "RoofBricks" || b == "Roof") return VillaRoof;
                return NatureColour(m);
            });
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
    }
}
