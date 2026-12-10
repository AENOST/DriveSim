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

        public double Length
        {
            get { return IsRing ? 2 * Math.PI * Radius : cum[cum.Length - 1]; }
        }

        public static Lane Polyline(string id, double limitKmh, Vec2[] pts)
        {
            var l = new Lane { Id = id, SpeedLimitKmh = limitKmh, Points = pts, cum = new double[pts.Length] };
            for (int i = 1; i < pts.Length; i++) l.cum[i] = l.cum[i - 1] + Vec2.Distance(pts[i - 1], pts[i]);
            return l;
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
            for (int i = 1; i < Points.Length; i++)
            {
                Vec2 a = Points[i - 1], b = Points[i], ab = b - a;
                double len2 = ab.X * ab.X + ab.Y * ab.Y;
                double k = len2 <= 0 ? 0 : ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2;
                k = k < 0 ? 0 : (k > 1 ? 1 : k);
                double d = Vec2.Distance(p, a + ab * k);
                if (d < bestD) { bestD = d; best = cum[i - 1] + k * Math.Sqrt(len2); }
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
            int i = 1;
            while (cum[i] < s) i++;
            double seg = cum[i] - cum[i - 1];
            double k = seg <= 0 ? 0 : (s - cum[i - 1]) / seg;
            return Points[i - 1] + (Points[i] - Points[i - 1]) * k;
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
