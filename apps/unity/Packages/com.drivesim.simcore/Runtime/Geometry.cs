// 2D geometry in metres. x east, y north, heading 0 = +x, counter-clockwise positive.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public struct Vec2
    {
        public readonly double X, Y;
        public Vec2(double x, double y) { X = x; Y = y; }
        public static Vec2 operator +(Vec2 a, Vec2 b) { return new Vec2(a.X + b.X, a.Y + b.Y); }
        public static Vec2 operator -(Vec2 a, Vec2 b) { return new Vec2(a.X - b.X, a.Y - b.Y); }
        public static Vec2 operator *(Vec2 a, double k) { return new Vec2(a.X * k, a.Y * k); }
        public double Length { get { return Math.Sqrt(X * X + Y * Y); } }
        public static double Distance(Vec2 a, Vec2 b) { return (a - b).Length; }
    }

    /// <summary>A lane is either a polyline or a ring (circle). PointAt(s) walks s metres along it.</summary>
    public sealed class Lane
    {
        public string Id;
        public double SpeedLimitKmh;
        public bool IsRing;
        // ring
        public Vec2 Center; public double Radius; public bool Ccw;
        // polyline
        public Vec2[] Points;
        double[] cum;
        // Per run of BlockSegs segments, the box around it: ProjectS skips a run whose box is further away than the
        // best point so far. A route through the big town has hundreds of points and is projected onto many times a
        // step; the answer is the same as measuring every segment.
        const int BlockSegs = 8;
        double[] boxes;   // minX, minY, maxX, maxY per run
        double[] bendAt;  // per segment: how far along the next change of direction lies (the lane's end if none)

        public double Length
        {
            get { return IsRing ? 2 * Math.PI * Radius : cum[cum.Length - 1]; }
        }

        public static Lane Polyline(string id, double limitKmh, Vec2[] pts)
        {
            var l = new Lane { Id = id, SpeedLimitKmh = limitKmh, Points = pts, cum = new double[pts.Length] };
            for (int i = 1; i < pts.Length; i++) l.cum[i] = l.cum[i - 1] + Vec2.Distance(pts[i - 1], pts[i]);
            int runs = (pts.Length - 1 + BlockSegs - 1) / BlockSegs;
            l.boxes = new double[runs * 4];
            for (int r = 0; r < runs; r++)
            {
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                for (int i = r * BlockSegs; i <= Math.Min(pts.Length - 1, (r + 1) * BlockSegs); i++)
                { x0 = Math.Min(x0, pts[i].X); y0 = Math.Min(y0, pts[i].Y); x1 = Math.Max(x1, pts[i].X); y1 = Math.Max(y1, pts[i].Y); }
                l.boxes[r * 4] = x0; l.boxes[r * 4 + 1] = y0; l.boxes[r * 4 + 2] = x1; l.boxes[r * 4 + 3] = y1;
            }
            l.bendAt = new double[pts.Length];
            for (int i = pts.Length - 1; i >= 1; i--)
            {
                if (i == pts.Length - 1) { l.bendAt[i] = l.cum[i]; continue; }
                Vec2 u = pts[i] - pts[i - 1], w = pts[i + 1] - pts[i];
                bool on = Math.Abs(u.X * w.Y - u.Y * w.X) <= 1e-6 * u.Length * w.Length && u.X * w.X + u.Y * w.Y > 0;
                l.bendAt[i] = on ? l.bendAt[i + 1] : l.cum[i];
            }
            return l;
        }

        /// <summary>Does the lane run dead straight from s for the next d metres (or to its end)?</summary>
        public bool StraightFor(double s, double d)
        {
            if (IsRing) return false;
            double at = bendAt[SegmentAt(s)];
            return at >= cum[cum.Length - 1] || at >= s + d;
        }

        /// <summary>The first point at or past s, found by halving: the segment s lies on ends there.</summary>
        int SegmentAt(double s)
        {
            int lo = 1, hi = cum.Length - 1;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (cum[mid] < s) lo = mid + 1; else hi = mid; }
            return lo;
        }

        public static Lane Ring(string id, double limitKmh, Vec2 center, double radius, bool ccw)
        {
            return new Lane { Id = id, SpeedLimitKmh = limitKmh, IsRing = true, Center = center, Radius = radius, Ccw = ccw };
        }

        /// <summary>Arc-length position of the point on the lane closest to p (ring: counter-clockwise angle * radius, normalised to [0, length)).</summary>
        public double ProjectS(Vec2 p)
        {
            if (IsRing)
            {
                double ang = Math.Atan2(p.Y - Center.Y, p.X - Center.X);
                if (!Ccw) ang = -ang;
                if (ang < 0) ang += 2 * Math.PI;
                return ang * Radius;
            }
            double best = 0, bestD = double.MaxValue;
            for (int r = 0; r * 4 < boxes.Length; r++)
            {
                if (bestD < double.MaxValue)
                {
                    double bx = Math.Max(0, Math.Max(boxes[r * 4] - p.X, p.X - boxes[r * 4 + 2])), by = Math.Max(0, Math.Max(boxes[r * 4 + 1] - p.Y, p.Y - boxes[r * 4 + 3]));
                    double reach = bestD + 1e-6;   // a hair wider, so rounding never skips the run with the answer
                    if (bx * bx + by * by > reach * reach) continue;
                }
                int end = Math.Min(Points.Length - 1, (r + 1) * BlockSegs);
                for (int i = r * BlockSegs + 1; i <= end; i++)
                {
                    Vec2 a = Points[i - 1], b = Points[i], ab = b - a;
                    double len2 = ab.X * ab.X + ab.Y * ab.Y;
                    double k = len2 <= 0 ? 0 : ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2;
                    k = k < 0 ? 0 : (k > 1 ? 1 : k);
                    double d = Vec2.Distance(p, a + ab * k);
                    if (d < bestD) { bestD = d; best = cum[i - 1] + k * Math.Sqrt(len2); }
                }
            }
            return best;
        }

        /// <summary>The same, but only looking between from and to along the lane: a car asking who is ahead of it needs the
        /// next stretch, not its whole way through town. A point that is closest somewhere else gets the nearest place in here.</summary>
        public double ProjectS(Vec2 p, double from, double to)
        {
            if (IsRing) return ProjectS(p);
            double best = 0, bestD = double.MaxValue;
            for (int i = SegmentAt(Math.Max(0, from)); i < Points.Length; i++)
            {
                Vec2 a = Points[i - 1], ab = Points[i] - a;
                double len2 = ab.X * ab.X + ab.Y * ab.Y;
                double k = len2 <= 0 ? 0 : ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2;
                k = k < 0 ? 0 : (k > 1 ? 1 : k);
                double dx = a.X + ab.X * k - p.X, dy = a.Y + ab.Y * k - p.Y, d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = cum[i - 1] + k * Math.Sqrt(len2); }
                if (cum[i] >= to) break;
            }
            return best;
        }

        /// <summary>Position after s metres. Rings wrap around; s = 0 is angle 0 (east of the centre).</summary>
        public Vec2 PointAt(double s)
        {
            if (IsRing)
            {
                double ang = s / Radius * (Ccw ? 1 : -1);
                return new Vec2(Center.X + Radius * Math.Cos(ang), Center.Y + Radius * Math.Sin(ang));
            }
            if (s <= 0) return Points[0];
            double total = cum[cum.Length - 1];
            if (s >= total) return Points[Points.Length - 1];
            // The first point at or past s - by halving, not walking from the start: a town car's route is kilometres
            // of points and this is called many times per car per step (same answer as the walk it replaced).
            int i = SegmentAt(s);
            double seg = cum[i] - cum[i - 1];
            double k = seg <= 0 ? 0 : (s - cum[i - 1]) / seg;
            return Points[i - 1] + (Points[i] - Points[i - 1]) * k;
        }
    }

    /// <summary>Something solid beside the road that the learner's car cannot drive through: a tree trunk or a lamp
    /// post (a circle) or a house (a box, centre plus a unit axis along its length). Not part of the track file -
    /// the 3D town that draws them hands them over (Simulation.SetObstacles), so the simulation stops the car where
    /// the picture has something in the way (Kirill, 2026-12-14: "man inte ska kunna åka igenom de").</summary>
    public struct Obstacle
    {
        public Vec2 Center, Axis; public double HalfLength, HalfWidth, Radius; public bool IsBox;
        public static Obstacle Circle(Vec2 c, double r) { return new Obstacle { Center = c, Radius = r, Axis = new Vec2(1, 0) }; }
        public static Obstacle Box(Vec2 c, Vec2 axis, double halfLength, double halfWidth)
        {
            double l = Math.Sqrt(axis.X * axis.X + axis.Y * axis.Y);
            var a = l > 1e-9 ? new Vec2(axis.X / l, axis.Y / l) : new Vec2(1, 0);
            return new Obstacle { Center = c, Axis = a, HalfLength = halfLength, HalfWidth = halfWidth, IsBox = true, Radius = Math.Sqrt(halfLength * halfLength + halfWidth * halfWidth) };
        }
    }

    public sealed class Zone
    {
        public string Id;
        public bool IsCircle;
        public Vec2 Center; public double Radius;      // circle
        public Vec2 Min, Max;                          // rect
        /// <summary>The middle of the zone, for either shape.</summary>
        public Vec2 Mid { get { return IsCircle ? Center : (Min + Max) * 0.5; } }

        public bool Contains(Vec2 p)
        {
            if (IsCircle) return Vec2.Distance(p, Center) <= Radius;
            return p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y;
        }

        /// <summary>Straight-line metres from p to the nearest edge; 0 inside.</summary>
        public double DistanceTo(Vec2 p)
        {
            if (IsCircle) return Math.Max(0, Vec2.Distance(p, Center) - Radius);
            double dx = Math.Max(Math.Max(Min.X - p.X, 0), p.X - Max.X);
            double dy = Math.Max(Math.Max(Min.Y - p.Y, 0), p.Y - Max.Y);
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
