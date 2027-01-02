// Where grass may grow, and how wild: asked by TownGrass.cs, which draws the blades. Everything here is read from what the
// town was built from; nothing in the town is placed or moved by it.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        readonly List<bool> segPaved = new List<bool>();                 // per road piece: a pavement beside it
        readonly List<Vector3> islands = new List<Vector3>();            // roundabout middles: x, z, radius
        readonly Dictionary<long, List<Strip>> strips = new Dictionary<long, List<Strip>>();   // gravel paths and drives

        struct Strip { public Vector2 At, Along, Out; public float Half, Reach; }

        /// <summary>A new number each time the town is laid out again.</summary>
        public int GrassVersion { get; private set; }

        void GrassReset() { segPaved.Clear(); islands.Clear(); strips.Clear(); GrassVersion++; }

        void GrassRoad(Lane lane, float hw, bool rural)
        {
            while (segPaved.Count < segA.Count) segPaved.Add(!rural);
            if (lane.IsRing && lane.Radius > hw) { Vector2 c = P(lane.Center); islands.Add(new Vector3(c.x, c.y, (float)lane.Radius - hw)); }
        }

        void GrassBare(Vector2 at, Vector2 along, Vector2 out_, float half, float reach)
        {
            var s = new Strip { At = at, Along = along, Out = out_, Half = half, Reach = reach }; Vector2 a = at + along * half, b = at - along * half, c = a - out_ * reach, d = b - out_ * reach;
            int x0 = Mathf.FloorToInt(Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)) / Cell), x1 = Mathf.FloorToInt(Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)) / Cell);
            int y0 = Mathf.FloorToInt(Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) / Cell), y1 = Mathf.FloorToInt(Mathf.Max(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y)) / Cell);
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { List<Strip> l; long k = CellKey(x, y); if (!strips.TryGetValue(k, out l)) strips[k] = l = new List<Strip>(); l.Add(s); }
        }

        /// <summary>Does grass grow here? ground: the height it stands on. wild: 0 a mown lawn or verge, 1 a field.</summary>
        public bool GrassAt(Vector2 p, out float ground, out float wild)
        {
            ground = -0.045f; wild = 0f;   // SceneLook lowers the grass plane by this much
            foreach (var i in islands) { float d2 = (new Vector2(i.x, i.y) - p).sqrMagnitude; if (d2 < i.z * i.z) { ground = 0.02f; return d2 < (i.z - 0.15f) * (i.z - 0.15f) && Clear(p); } }
            float edge = Cell; bool country = false;
            foreach (int k in SegmentsRound(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)))
            {
                Vector2 a = segA[k], ab = segB[k] - a; float len2 = ab.sqrMagnitude, t = len2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
                float d = (a + ab * t - p).magnitude - segHw[k] - (segPaved[k] ? PavementWidth + 0.06f : 0.2f); if (d < edge) { edge = d; country = !segPaved[k]; }
                if (edge < 0f) return false;
            }
            if (!Clear(p)) return false;
            wild = (country ? 1f : Mathf.SmoothStep(0f, 1f, ((p - townCentre).magnitude / townRadius - 0.95f) / 0.3f)) * Mathf.Clamp01((edge - 0.5f) / 2.5f);   // the roadside is mown
            if (wild > 0f && HouseNear(p, 9f)) wild *= 0.15f;
            return true;
        }

        /// <summary>No house, gravel or street thing stands on it. Grass does grow in under a tree.</summary>
        bool Clear(Vector2 p)
        {
            foreach (var o in placed.Near(p)) { float r = o.z * 0.4f; if ((new Vector2(o.x, o.y) - p).sqrMagnitude < r * r) return false; }
            List<Strip> l;
            if (strips.TryGetValue(CellKey(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out l))
                foreach (var s in l) { Vector2 q = p - s.At; float x = Vector2.Dot(q, s.Along), y = -Vector2.Dot(q, s.Out); if (Mathf.Abs(x) < s.Half + 0.05f && y > -0.05f && y < s.Reach + 0.05f) return false; }
            return !HouseNear(p, 0.15f);
        }
    }
}
