// How the houses, trees, street things and parked cars get on screen (Kirill, 2027-01-02: "build the whole city with
// instanced meshes", "memory streaming for the world").
//
// Before this every house had triangles of its own, merged square by square: some 6 million vertices in memory round the
// learner, and more with every house added. Now a house is a line in a list - which variant, where, turned how - and the
// variants are shared by the whole town. A variant is one drawing of a kind (SwedishHouse, SwedishTree): so wide, this
// seed, these free ends. The graphics card draws all houses of one variant in one call per surface.
//
// Streaming: a variant is built the first time it is wanted, one a frame, and its detailed version is thrown away when
// nobody has been near one for half a minute. While a detailed version is on its way the plain one is shown.
//
// What is drawn is decided per camera (the learner's, each mirror, the road's reflection): squares and then single things
// outside its view are left out, small things are left out far away, and sooner on a phone.
//
// The plain version has all its surfaces in one mesh and one call (TownFar.shader, the pictures in an array); leaves and
// what else is cut out of a picture keep their own. The detailed version has a call per surface, with relief.
//
// The lamp glasses are not instanced: their shader (Look/Glow) is shared with signs and has no instancing. They are a few
// triangles each and stay merged, one mesh a square.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        struct Piece { public Mesh Mesh; public Surf S; public bool AllInOne; public Material Own; public int Sub; public Matrix4x4 Local; }   // Own: a part of one of the game's car models
        sealed class Variant
        {
            public Lot Like; public bool AlwaysPlain; public Piece[] Far, Near; public int Wanted; public float R, MidY, NearM = float.MaxValue;
            public readonly Crowd InFar = new Crowd(), InFarShade = new Crowd(), InNear = new Crowd();   // InFarShade: near enough to throw a shadow
        }
        sealed class Crowd
        {
            public Matrix4x4[] At = new Matrix4x4[16]; public int N;
            public void Add(ref Matrix4x4 m) { if (N == At.Length) System.Array.Resize(ref At, N * 2); At[N++] = m; }
        }
        struct Instance { public Matrix4x4 At; public Vector3 Mid; public float R, MaxM; public Variant Of; }

        readonly Dictionary<long, Variant> variants = new Dictionary<long, Variant>();
        readonly List<Variant> allVariants = new List<Variant>(), drawn = new List<Variant>();
        readonly Plane[] view = new Plane[6];
        int builtInFrame = -1;
        const int MostAtOnce = 500, KeepFrames = 1800;   // a call takes 511 at most; half a minute at 60 pictures a second
        const float MirrorM = 260f, MirrorDetailM = 35f, BehindM = 60f, TallestM = 45f;   // BehindM: what stands behind the learner still throws its shadow into view

        /// <summary>Widths come in steps, so that houses share their drawings.</summary>
        static float Snap(float w) { return w < 12f ? Mathf.Floor(w) : Mathf.Floor(w * 0.5f) * 2f; }

        /// <summary>How many different houses of a kind and width there are.</summary>
        static int Drawings(HouseKind k)
        {
            switch (k)
            {
                case HouseKind.CarPark: case HouseKind.Church: return 1;
                case HouseKind.Plaza: case HouseKind.Lamell: case HouseKind.Tower: case HouseKind.Folkhem: case HouseKind.Shed: return 4;
                case HouseKind.Stone: case HouseKind.Governor: case HouseKind.TownWood: return 7;
                default: return 5;
            }
        }

        // ---- from the layout to the list

        /// <summary>Turns every lot of every square into an instance. The lots themselves are not needed after this.</summary>
        IEnumerable<float> Instances()
        {
            int done = 0; Matrix4x4 town = transform.localToWorldMatrix;
            foreach (var q in squares.Values)
            {
                var all = new List<Instance>(); var glass = new HouseMesh();
                foreach (var l in q.Lots)
                {
                    Add(all, l, town);
                    if (l.Kind == HouseKind.CarPark) foreach (var c in SwedishHouse.CarsIn(l.W, l.D, l.Seed))
                        Add(all, new Lot { Extra = 6, P = l.P + l.Along * c.At.x + l.Front * c.At.y, Front = c.Out ? l.Front : -l.Front, Seed = c.Seed }, town);
                }
                foreach (var l in q.Extras)
                {
                    Add(all, l, town);
                    if (l.Extra == 5 && (l.Thing == Thing.Lamp || l.Thing == Thing.OldLamp)) DrawLot(glass, l, false);
                }
                q.Items = all.ToArray(); q.Lots.Clear(); q.Extras.Clear();
                var g = glass.Parts[(int)Surf.Glow];
                if (g != null)
                {
                    var go = Child("lamp glasses", transform); go.AddComponent<MeshFilter>().sharedMesh = MeshOf(g, "lamp glasses");
                    var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = HouseMat(Surf.Glow); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                yield return 0.5f * ++done / squares.Count;
            }
            for (int i = 0; i < allVariants.Count; i++) { Plain(allVariants[i]); if (i % 8 == 7) yield return 0.5f + 0.5f * i / allVariants.Count; }
        }

        void Add(List<Instance> into, Lot l, Matrix4x4 town)
        {
            // like: the same thing standing at the origin and looking along +Z, in a standard size; s: what makes it this one.
            Vector3 s = Vector3.one, at = V(l.P, 0f), front = new Vector3(l.Front.x, 0f, l.Front.y); float maxM; int seeds; var like = new Lot { Extra = l.Extra, Front = new Vector2(0f, 1f) };
            bool phone = Application.isMobilePlatform; float all = phone ? HousesPhoneM : HousesM;
            switch (l.Extra)
            {
                case 1: case 2:
                    Vector2 d = l.B - l.A; float len = d.magnitude, std = Mathf.Max(1f, Mathf.Round(len)); if (len < 0.3f) return;
                    d = d / len; like.A = new Vector2(-std * 0.5f, 0f); like.B = new Vector2(std * 0.5f, 0f); like.W = std; s.x = len / std; at = V((l.A + l.B) * 0.5f, 0f); front = new Vector3(-d.y, 0f, d.x); seeds = 1; maxM = phone ? 130f : 380f; break;
                case 3: like.W = 3.2f; s.x = l.W / like.W; seeds = 4; maxM = phone ? 200f : 400f; break;
                case 4:
                    bool tree = l.Green < Green.Lilac; like.Green = l.Green; like.W = StandardHeight(l.Green); s = Vector3.one * (l.W / like.W); seeds = tree ? 6 : 3; maxM = tree ? all : phone ? 70f : 170f;
                    float turn = (l.Seed & 1023) * 0.00613f; front = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn)); break;
                case 5: like.Thing = l.Thing; at.y = l.W; seeds = l.Thing == Thing.Board ? 8 : l.Thing == Thing.Bikes ? 6 : 3; maxM = l.Thing == Thing.Lamp || l.Thing == Thing.OldLamp ? all * 0.6f : phone ? 90f : 230f; break;
                case 6: seeds = 24; maxM = phone ? 120f : 450f; break;
                default:
                    bool town_ = l.Kind < HouseKind.Cottage || l.Kind == HouseKind.Office;
                    like.Kind = l.Kind; like.W = l.W; like.D = l.D; like.Behind = l.Behind || l.Kind == HouseKind.CarPark && phone; like.Free = town_ ? l.Free : 0; maxM = l.Kind == HouseKind.Shed ? all * 0.35f : all;
                    seeds = Drawings(l.Kind); break;
            }
            int seed = (int)((uint)l.Seed % (uint)seeds); like.Seed = 1 + seed * 7919 + l.Extra * 31 + (int)like.Kind * 131;
            long key = l.Extra; key = key * 32 + (int)like.Kind + (int)like.Green + (int)like.Thing; key = key * 1024 + Mathf.RoundToInt(like.W * 10f); key = key * 1024 + Mathf.RoundToInt(like.D * 10f); key = key * 32 + seed; key = key * 8 + like.Free * 2 + (like.Behind ? 1 : 0);
            Variant v;
            if (!variants.TryGetValue(key, out v))
            {
                variants[key] = v = new Variant { Like = like, AlwaysPlain = like.Behind }; if (l.Extra == 6) v.NearM = phone ? 18f : 45f; allVariants.Add(v);
                var m = new HouseMesh(); DrawLot(m, like, false); float r2 = 0f, top = 0f;
                foreach (var p in m.Parts) if (p != null) foreach (var x in p.V) { r2 = Mathf.Max(r2, x.x * x.x + x.z * x.z); top = Mathf.Max(top, x.y); }
                if (top == 0f && r2 == 0f) { r2 = 1f; top = 1f; }   // a tuft of grass has no plain version
                v.MidY = top * 0.5f; v.R = Mathf.Sqrt(r2 + v.MidY * v.MidY); v.Far = Pieces(m, false);
            }
            Matrix4x4 place = town * Matrix4x4.TRS(at, Quaternion.LookRotation(front, Vector3.up), s);
            into.Add(new Instance { At = place, Mid = place.MultiplyPoint3x4(new Vector3(0f, v.MidY, 0f)), R = v.R * Mathf.Max(s.x, s.y), MaxM = maxM, Of = v });
        }

        static float StandardHeight(Green g)
        {
            switch (g) { case Green.Birch: return 8.6f; case Green.Linden: return 7.2f; case Green.Spruce: return 9.5f; case Green.Pine: return 10.5f; case Green.Grass: return 0.55f; case Green.Lilac: return 1.9f; case Green.Spirea: return 1.2f; default: return 1f; }
        }

        // ---- the variants

        void Plain(Variant v) { if (v.Far != null) return; var m = new HouseMesh(); DrawLot(m, v.Like, false); v.Far = Pieces(m, false); }
        void Detailed(Variant v) 
        {
            v.Wanted = Time.frameCount; if (v.Like.Extra == 6 && (v.Near = CarModel(v.Like.Seed)) != null) return;
            var m = new HouseMesh(); DrawLot(m, v.Like, true); v.Near = Pieces(m, true);
        }

        // ---- parked cars: near by the same models as the traffic, where they are installed; further off a simple shape in the same colour

        static GameObject[] carModels;
        static GameObject CarAsset(int seed)
        {
            if (carModels == null) carModels = System.Array.FindAll(Resources.LoadAll<GameObject>(CarFolder), a => a.name != LearnersCar);
            return carModels.Length == 0 ? null : carModels[seed % carModels.Length];
        }
        const string CarFolder = "DriveSim/LocalVehicles", LearnersCar = "car-sedan-a";   // as in CarBody

        static void DrawParked(HouseMesh into, bool detail, Lot l, Vector3 front)
        {
            var asset = CarAsset(l.Seed); Color paint = CarBody.TrafficColour("parked" + l.Seed); int type = -1;
            if (asset != null)
            {
                string path = CarFolder + "/" + asset.name, shape = LocalDriveSimModel.ShapeOf(path); paint = LocalDriveSimModel.PaintOf(path, paint);
                type = shape == "hatchback" ? 0 : shape == "estate" ? 2 : 1;
            }
            SwedishHouse.Car(into, detail, V(l.P, 0.03f), front, l.Seed, type, paint);
        }

        /// <summary>The middle version of a car model, taken apart into meshes and materials. Null without models.</summary>
        static Piece[] CarModel(int seed)
        {
            var asset = Application.isPlaying ? CarAsset(seed) : null; if (asset == null) return null;
            string path = CarFolder + "/" + asset.name; float width = 0f, length = LocalDriveSimModel.LengthOf(path); if (length <= 0f) length = 4.5f;
            var root = new GameObject("parked") { hideFlags = HideFlags.DontSave }; var all = new List<Piece>();
            if (LocalDriveSimModel.Place(asset, path, root.transform, Vector3.zero, Quaternion.identity, ref width, length, CarBody.TrafficColour("parked" + seed), seed))
            {
                var parts = root.GetComponentsInChildren<MeshRenderer>(true); bool levels = System.Array.Exists(parts, r => r.name == "mid");
                foreach (var r in parts)
                {
                    var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || levels && r.name != "mid") continue;
                    var mats = r.sharedMaterials;
                    for (int k = 0; k < mf.sharedMesh.subMeshCount && k < mats.Length; k++) if (mats[k] != null) all.Add(new Piece { Mesh = mf.sharedMesh, Own = mats[k], Sub = k, Local = r.transform.localToWorldMatrix });
                }
            }
            DestroyImmediate(root);
            return all.Count > 0 ? all.ToArray() : null;
        }

        static Piece[] Pieces(HouseMesh h, bool detail)
        {
            var all = new List<Piece>();
            if (!detail && FarMat() != null)
            {
                var one = new HouseMesh.Part(); var uv = new List<Vector3>();
                for (int s = 0; s < h.Parts.Length; s++)
                {
                    var p = h.Parts[s]; if (p == null || CutOut((Surf)s) || s == (int)Surf.Glow) continue;
                    int from = one.V.Count; one.V.AddRange(p.V); one.N.AddRange(p.N); one.C.AddRange(p.C);
                    foreach (var t in p.UV) uv.Add(new Vector3(t.x, t.y, s)); foreach (int i in p.I) one.I.Add(from + i);
                }
                if (one.I.Count > 0) all.Add(new Piece { Mesh = MeshOf(one, "far", uv), AllInOne = true });
            }
            for (int s = 0; s < h.Parts.Length; s++) if (h.Parts[s] != null && h.Parts[s].I.Count > 0 && s != (int)Surf.Glow && (detail || FarMat() == null || CutOut((Surf)s))) all.Add(new Piece { Mesh = MeshOf(h.Parts[s], (detail ? "near " : "far ") + (Surf)s), S = (Surf)s });
            return all.ToArray();
        }

        static Mesh MeshOf(HouseMesh.Part p, string name, List<Vector3> uvs = null)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = p.V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(p.V); m.SetNormals(p.N); m.SetColors(p.C);
            if (uvs != null) m.SetUVs(0, uvs); else { m.SetTangents(p.T); m.SetUVs(0, p.UV); }
            m.SetTriangles(p.I, 0);
            m.RecalculateBounds(); m.UploadMeshData(true);
            return m;
        }

        static Material farMat; static RenderTexture farPics; static bool noFar;

        /// <summary>The material of the plain versions, or null where the graphics card has no texture arrays. The pictures are
        /// copied into the array on the card, at 512: at 90 m and more that is finer than the screen.</summary>
        static Material FarMat()
        {
            if (noFar) return null;
            if (farMat != null && farPics != null && farPics.IsCreated()) return farMat;
            Shader sh = Resources.Load<Shader>("DriveSim/Houses/TownFar");
            if (sh == null || !sh.isSupported || !SystemInfo.supports2DArrayTextures) { noFar = true; return null; }
            const int size = 512;
            if (farPics == null) farPics = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32)
            { name = "Town pictures", hideFlags = HideFlags.DontSave, dimension = UnityEngine.Rendering.TextureDimension.Tex2DArray, volumeDepth = HouseMesh.Surfaces, useMipMap = true, autoGenerateMips = false, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var was = RenderTexture.active; farPics.Create(); var kinds = new Vector4[16];
            for (int s = 0; s < HouseMesh.Surfaces; s++)
            {
                Texture pic = CutOut((Surf)s) || s == (int)Surf.Glow ? null : HouseTexture((Surf)s, "");
                Graphics.Blit(pic != null ? pic : Texture2D.whiteTexture, farPics, 0, s);
                kinds[s] = new Vector4(Gloss[s], s == (int)Surf.Window || s == (int)Surf.Shop ? 1f : 0f, s == (int)Surf.Window ? 1f : 0f, 0f);
            }
            farPics.GenerateMips(); RenderTexture.active = was;
            if (farMat == null) farMat = new Material(sh) { name = "House far", hideFlags = HideFlags.DontSave, enableInstancing = true };
            farMat.SetTexture("_Pics", farPics); farMat.SetVectorArray("_Kinds", kinds);
            return farMat;
        }

        static void Drop(ref Piece[] pieces) { if (pieces != null) foreach (var p in pieces) if (p.Mesh != null && p.Own == null) Remove(p.Mesh); pieces = null; }
        void DropVariants() { foreach (var v in allVariants) { Drop(ref v.Far); Drop(ref v.Near); } allVariants.Clear(); variants.Clear(); drawn.Clear(); }

        /// <summary>The detailed drawings of what stands near here, before the learner sees it.</summary>
        IEnumerable<float> NearVariants(Vector3 eye)
        {
            float near = Application.isMobilePlatform ? DetailPhoneM : DetailM; int done = 0;
            foreach (var q in squares.Values)
            {
                done++; if (q.Items == null || Away(q, new Vector2(eye.x, eye.z)) > near + 30f) continue;
                foreach (var i in q.Items) if (i.Of.Near == null && !i.Of.AlwaysPlain && (i.Mid - eye).magnitude < Mathf.Min(near, i.Of.NearM) + 30f) { Detailed(i.Of); yield return (float)done / squares.Count; }
            }
        }

        /// <summary>Detailed drawings nobody has wanted for a while go, a few times a minute.</summary>
        void Forget()
        {
            if (Time.frameCount % 240 != 0) return;
            foreach (var v in allVariants) if (v.Near != null && Time.frameCount - v.Wanted > KeepFrames) Drop(ref v.Near);
        }

        // ---- drawing

        /// <summary>Called by Unity just before a camera works out what it sees.</summary>
        void DrawFor(Camera cam)
        {
            if (squares.Count == 0 || BuiltFor == null || cam.cameraType == CameraType.Preview || (cam.cullingMask & (1 << gameObject.layer)) == 0) return;
            bool first = !Application.isPlaying || cam == Camera.main; Vector3 eye = cam.transform.position; bool phone = Application.isMobilePlatform;
            float reach = Mathf.Min(cam.farClipPlane, first ? 1e6f : MirrorM), near = first ? phone ? DetailPhoneM : DetailM : MirrorDetailM;
            GeometryUtility.CalculateFrustumPlanes(cam, view);
            float shade = QualitySettings.shadowDistance; drawn.Clear(); Vector2 eye2 = new Vector2(eye.x, eye.z);
            foreach (var q in squares.Values)
            {
                if (q.Items == null || q.Items.Length == 0) continue;
                float away = Away(q, eye2); if (away > reach || away > HousesM) continue;
                bool close = first && away < BehindM;
                if (!close && !InView(new Vector3(q.Area.xMin + q.Area.width * 0.5f, TallestM * 0.5f, q.Area.yMin + q.Area.height * 0.5f), q.Area.width * 0.75f + 20f)) continue;
                var items = q.Items;
                for (int k = 0; k < items.Length; k++)
                {
                    float dx = items[k].Mid.x - eye.x, dz = items[k].Mid.z - eye.z, d2 = dx * dx + dz * dz, max = Mathf.Min(items[k].MaxM, reach);
                    if (d2 > max * max) continue;
                    float behind = BehindM + items[k].R;
                    if (!(first && d2 < behind * behind) && !InView(items[k].Mid, items[k].R)) continue;
                    var v = items[k].Of; float n = Mathf.Min(near, v.NearM) + items[k].R;
                    if (v.InFar.N + v.InFarShade.N + v.InNear.N == 0) drawn.Add(v);
                    if (!v.AlwaysPlain && d2 < n * n && Ready(v)) v.InNear.Add(ref items[k].At);
                    else if (shade > 0f && d2 < (shade + items[k].R) * (shade + items[k].R)) v.InFarShade.Add(ref items[k].At); else v.InFar.Add(ref items[k].At);
                }
            }
            var everywhere = new Bounds(eye, Vector3.one * (2f * HousesM + 200f));
            foreach (var v in drawn) { Show(cam, v.Far, v.InFarShade, true, everywhere); Show(cam, v.Far, v.InFar, false, everywhere); Show(cam, v.Near, v.InNear, true, everywhere); }
        }

        bool InView(Vector3 p, float r) { for (int k = 0; k < 4; k++) if (view[k].GetDistanceToPoint(p) < -r) return false; return true; }   // the four sides: distance is looked at elsewhere

        /// <summary>Is the detailed drawing there? If not, build it, unless one has been built in this picture already.</summary>
        bool Ready(Variant v)
        {
            if (v.Near == null)
            {
                if (Application.isPlaying) { if (settling || builtInFrame == Time.frameCount) return false; builtInFrame = Time.frameCount; }
                Detailed(v);
            }
            v.Wanted = Time.frameCount; return true;
        }

        void Show(Camera cam, Piece[] pieces, Crowd who, bool shadow, Bounds everywhere)
        {
            if (who.N == 0) return;
            if (pieces != null) foreach (var p in pieces)
            {
                // The glass is in the shadow too: the detailed walls have real holes, and without it the sun shines through the
                // house, in at one window and out at another.
                var how = new RenderParams(p.Own != null ? p.Own : p.AllInOne ? FarMat() : HouseMat(p.S))
                {
                    camera = cam, layer = gameObject.layer, worldBounds = everywhere, receiveShadows = true, lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off,
                    shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
                };
                if (p.Own != null) for (int k = 0; k < who.N; k++) Graphics.RenderMesh(how, p.Mesh, p.Sub, who.At[k] * p.Local);   // a dozen at most, and their materials are the traffic's
                else if (SystemInfo.supportsInstancing) for (int k = 0; k < who.N; k += MostAtOnce) Graphics.RenderMeshInstanced(how, p.Mesh, 0, who.At, Mathf.Min(MostAtOnce, who.N - k), k);
                else for (int k = 0; k < who.N; k++) Graphics.RenderMesh(how, p.Mesh, 0, who.At[k]);
            }
            who.N = 0;
        }
    }
}
