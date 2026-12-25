// Track definition (contract: packages/sim-contracts, schema drivesim.track/1) and its loader.
// The loader validates structure and cross-references and reports ALL problems at once.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum Severity { Minor = 0, Major = 1, Critical = 2 }

    public sealed class RuleSpec
    {
        public string Id, Type, FactId, Zone, ConflictPoint, ToLane, WalkZone;   // WalkZone: must_yield_pedestrian
        public string Signal; public Severity YellowSeverity = Severity.Major;   // must_stop_at_signal
        /// <summary>Optional, must_yield and must_stop_at_signal: judged only while the car points this way (track
        /// degrees, 0 = east), within HeadingTolDeg. A junction approached from four sides has four sets of rules on
        /// overlapping ground; the heading says which approach a rule belongs to. NaN = any heading.</summary>
        public double HeadingDeg = double.NaN, HeadingTolDeg = 45;
        public Severity Severity;
        public double Kmh, ToleranceKmh, MinGapS, MinS;
    }

    /// <summary>A road sign (ADR-0014). Signs are content, not decoration: each names the rule fact it stands for,
    /// and a junction whose priority comes from a sign is only fair if that sign is drawn.</summary>
    public sealed class Sign
    {
        public string Id, Type, FactId;  // Type: "b1" (väjningsplikt), "b2" (stopplikt), "c31" (hastighetsbegränsning) or "a30" (varning för cirkulationsplats)
        public string RuleId; public double Kmh;   // c31 only: the max_speed rule the sign puts in force, and its limit
        public Vec2 Pos; public double FacingDeg;   // the way the face looks, in sim degrees (0 = east)
        public bool HasLine; public Vec2 LineA, LineB;   // the give-way or stop line on the road, if any
        /// <summary>A warning sign's T2 plate (avstånd): metres to what the sign warns of, as printed. NaN = no plate.
        /// It warns, it puts no rule in force - nothing is scored against it.</summary>
        public double DistanceM = double.NaN;
    }

    /// <summary>A person walking across the road on a fixed timetable (ADR-0014, pedestrian crossings). Walks from A to
    /// B, waits out the rest of the period, walks back B to A, and so on: a pure function of time, like the NPC cars.</summary>
    public sealed class PedestrianSpec
    {
        public string Id; public Vec2 A, B; public double SpeedKmh, SpawnT, PeriodS;
        /// <summary>Optional, per end (A, B): a point along the pavement where they stroll while waiting, instead of
        /// standing at the kerb the whole time - a person who stands at a zebra looks as if they are about to cross
        /// (Kirill, 2026-12-14). They come back and stand at the kerb, facing the road, for KerbS before they go.
        /// Never on the road: it only changes where they are while not crossing.</summary>
        public Vec2? StrollA, StrollB;
        public const double KerbS = 1.0;
        /// <summary>Optional ("vary": true): each run starts this person at a different point of their walk-wait
        /// cycle, drawn from the run's seed - so the same street is not the same street every lesson (Kirill,
        /// 2026-12-22: "more active ... almost like a free will"). Off by default: an authored lesson keeps its timing.</summary>
        public bool Vary;
        /// <summary>Optional (needs vary and strolls): how far along the pavement it may wander from either kerb, as two
        /// offsets, one each way. Each wait it picks a way and a distance, and now and then it does not cross but walks on
        /// for a while (2026-12-22). Who is on the crossing, and the second at the kerb before it, mean what they did.</summary>
        public Vec2? RoamBack, RoamOn;
        /// <summary>Optional ("loop"), instead of a path: a closed way round a block that this person keeps walking (2026-12-23,
        /// Kirill: more people, more real). It is all pavement, never a road, so they turn corners instead of pacing to and
        /// fro. No crossing rule ever sees them (PedestrianState.Active stays false); hitting one still counts.</summary>
        public WalkLoop Loop;
        /// <summary>With a loop: metres along it at t = 0 (plus this run's offset), and how far to the left of it they walk.</summary>
        public double StartM, SideM;
        /// <summary>With a loop: they stand still at this many metres along it, for this long, once a lap (a shop window, a chat).</summary>
        public double PauseAtM, PauseS;
        /// <summary>With a loop: people with the same group walk together and share this run's offset. Empty: alone.</summary>
        public string Group;
        /// <summary>A child playing by the road (ChildrenNear.cs), instead of a walk; null = everybody else.</summary>
        public ChildSpec Child;
        public double WalkS { get { return Vec2.Distance(A, B) / (SpeedKmh / 3.6); } }
    }

    /// <summary>A closed way along the pavement round one block, in the direction it is walked.</summary>
    public sealed class WalkLoop
    {
        public readonly string Id; public readonly Vec2[] Points; public readonly double Length; public readonly Vec2 Min, Max;
        readonly double[] upTo;   // metres along it at each point; the last entry is back at the first point
        public WalkLoop(string id, Vec2[] points)
        {
            Id = id; Points = points; upTo = new double[points.Length + 1];
            Min = Max = points[0];
            for (int i = 0; i < points.Length; i++)
            {
                upTo[i + 1] = upTo[i] + Vec2.Distance(points[i], points[(i + 1) % points.Length]);
                Min = new Vec2(Math.Min(Min.X, points[i].X), Math.Min(Min.Y, points[i].Y)); Max = new Vec2(Math.Max(Max.X, points[i].X), Math.Max(Max.Y, points[i].Y));
            }
            Length = upTo[points.Length];
        }
        /// <summary>The place s metres along (any s: it goes round), and the direction of travel there in radians.</summary>
        public Vec2 At(double s, out double heading)
        {
            s -= Math.Floor(s / Length) * Length;
            int lo = 0, hi = Points.Length - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (upTo[mid] <= s) lo = mid; else hi = mid - 1; }
            Vec2 a = Points[lo], d = Points[(lo + 1) % Points.Length] - a; double l = upTo[lo + 1] - upTo[lo];
            heading = Math.Atan2(d.Y, d.X);
            return l < 1e-9 ? a : a + d * ((s - upTo[lo]) / l);
        }
    }

    /// <summary>A zebra crossing as drawn: the centre line across the road (A to B) and how wide the stripes run along it.
    /// The rule is a separate must_yield_pedestrian rule; this is what makes it fair - the learner can see it.</summary>
    public sealed class Crossing
    {
        public string Id; public Vec2 A, B; public double Width;
    }

    public enum SignalLight { Red, RedYellow, Green, Yellow }

    /// <summary>A three-light vehicle signal (VMF 3 kap.) on a fixed cycle, in the legal order red, red+yellow,
    /// green, yellow, red. A pure function of time: offset_s is how far into the red phase the cycle is at t = 0.</summary>
    public sealed class TrafficSignal
    {
        public string Id; public Vec2 Pos; public double FacingDeg; public Vec2 LineA, LineB;
        public double RedS, RedYellowS, GreenS, YellowS, OffsetS;
        public double CycleS { get { return RedS + RedYellowS + GreenS + YellowS; } }

        public SignalLight At(double t)
        {
            double c = CycleS, x = ((t + OffsetS) % c + c) % c;
            if (x < RedS) return SignalLight.Red;
            x -= RedS; if (x < RedYellowS) return SignalLight.RedYellow;
            x -= RedYellowS; if (x < GreenS) return SignalLight.Green;
            return SignalLight.Yellow;
        }
    }

    public enum CentreLine { None, Dashed, Solid }

    /// <summary>A two-way road surface (ADR-0014, two-way streets): its centreline, how wide it is and the marking down
    /// the middle. Lanes are where cars drive; a carriageway is what the learner sees, and what keep_right is judged
    /// against - right of the middle in the direction of travel. A track with carriageways draws them instead of lanes.</summary>
    public sealed class Carriageway
    {
        public string Id; public Lane Line; public double Width; public CentreLine Centre;
        /// <summary>A country road: drawn without pavements, houses or street lamps (optional, default false).</summary>
        public bool Rural;

        /// <summary>Signed metres from the centreline, positive to the left of the carriageway's own direction, and
        /// whether p lies on the surface at all (within the width and between the ends).</summary>
        public bool Offset(Vec2 p, out double left, out Vec2 tangent)
        {
            double s = Line.ProjectS(p), len = Line.Length;
            Vec2 c = Line.PointAt(s), q = Line.PointAt(Math.Min(len, s + 0.5)), b = Line.PointAt(Math.Max(0, s - 0.5));
            Vec2 d = q - b; double dl = d.Length;
            tangent = dl > 1e-9 ? d * (1.0 / dl) : new Vec2(1, 0);
            Vec2 r = p - c;
            left = tangent.X * r.Y - tangent.Y * r.X;
            double along = (p.X - c.X) * tangent.X + (p.Y - c.Y) * tangent.Y;   // beyond an end, the foot is the end point
            return Math.Abs(left) <= Width / 2 && Math.Abs(along) < 0.5;
        }

        /// <summary>Within margin metres of this carriageway's surface (sideways and past its ends).</summary>
        public bool Near(Vec2 p, double margin)
        {
            double s = Line.ProjectS(p);
            Vec2 c = Line.PointAt(s);
            return Vec2.Distance(c, p) <= Width / 2 + margin;
        }
    }

    public sealed class NpcSpec
    {
        public string Id, Lane;
        public double S0, SpeedKmh, SpawnT;
        /// <summary>"fixed" (default): a pure function of time at constant speed - what the older tracks and their
        /// tests are built on. "careful": drives like a real road user - keeps its distance, stops at red and
        /// yellow, waits for people on crossings (ADR-0014, 2026-12-10).</summary>
        public bool Careful;
        /// <summary>Careful NPCs only: drive at the signed limit where they are (2 km/h under it), up to SpeedKmh, and
        /// slow down in good time for a lower one ahead - 70 on the country road, 40 in town (2026-12-14). Off by
        /// default, so older tracks drive exactly as before.</summary>
        public bool FollowLimits;
        /// <summary>Careful NPCs only: where on its own way it must let others go first - a left turn across
        /// oncoming traffic, say. It waits a few metres short of the point while anyone heading for it would arrive
        /// within GapS (ADR-0014, NPCs that turn, 2026-12-10).</summary>
        public List<NpcYield> Yields = new List<NpcYield>();
        /// <summary>Careful NPCs only: places it stops at for a while - a bus at its stops (2026-12-11).</summary>
        public List<NpcStop> Stops = new List<NpcStop>();
        /// <summary>Body length in metres; 4.5 for a car, about 10 for a town bus. The body runs from 3.6 m ahead of
        /// the NPC's reference point back to LengthM behind its front, as the learner's car does.</summary>
        public double LengthM = 4.5;
        /// <summary>What it is, for the view and nothing else: "car" (default), "van", "lorry" or "bus". The simulation
        /// only ever uses LengthM; a renderer picks a body from this (2026-12-21, denser and more varied traffic).</summary>
        public string Kind = "car";
        public static readonly string[] Kinds = { "car", "van", "lorry", "bus" };
        /// <summary>Careful NPCs only: once it has driven off the end of its way, it comes back to the start S0
        /// RespawnS seconds later, as soon as nobody is standing there - so a town stays busy for the whole drive
        /// instead of emptying once every timetabled car has passed through. 0 (default): it leaves for good, as on
        /// the older tracks. Respawning NPCs also wait for a clear entry on their first appearance.</summary>
        public double RespawnS;
        /// <summary>Careful NPCs with FollowLimits only: how far under the signed limit it drives. Default 2 km/h;
        /// a spread of 1-6 between drivers is what makes a queue form and a gap open, as on a real street. Never
        /// negative: other road users in a learning app keep to the limit.</summary>
        public double MarginKmh = 2;
        /// <summary>Respawning NPCs only: each run moves its first appearance, and each return, by up to VaryS seconds,
        /// drawn from the run's seed. 0 (default): the timetable in the file, the same every run.</summary>
        public double VaryS;
        /// <summary>Respawning NPCs only: already on the road when the run starts, this far along its lane and at speed, in
        /// most runs (four in five, drawn from the seed); in the others it drives in by its timetable. 0 (default):
        /// always the timetable. Without it a big town starts empty and takes minutes to fill (2026-12-23).</summary>
        public double StartS;
        /// <summary>Careful NPCs: the time gap it keeps to the vehicle in front (default 2 s) and how hard it pulls
        /// away (default 2 m/s²). Drivers differ: some sit closer and pull away briskly, some hang back.</summary>
        public double FollowS = 2.0, AccelMps2 = 2.0;
        /// <summary>Respawning NPCs only: other ways it may take when it comes back, each another NPC's lane that starts
        /// where its own does (2026-12-22, Kirill: NPCs "almost like a free will"). Each return it picks one of its own
        /// way and these, from the run's seed; its first appearance always takes its own, so a lesson's opening traffic
        /// is as designed. Alts holds the resolved specs: the same driver, that lane and that lane's give-way points.</summary>
        public List<string> AltLanes = new List<string>();
        public List<NpcSpec> Alts = new List<NpcSpec>();

        /// <summary>This driver on another way: same habits, that lane, its give-way points.</summary>
        public NpcSpec On(string lane, List<NpcYield> yields)
        {
            var c = (NpcSpec)MemberwiseClone();
            c.Lane = lane; c.Yields = yields; c.AltLanes = new List<string>(); c.Alts = new List<NpcSpec>();
            return c;
        }
    }

    public sealed class NpcStop { public Vec2 At; public double WaitS; }

    /// <summary>A speed bump (farthinder) across a street: where, which way the street runs, how deep along the road.
    /// It slows careful NPCs to BumpKmh and makes the car's body bounce in the view. No rule is scored on it: the
    /// catalogue holds no fact about speed bumps, so the limit that matters stays the signed one.</summary>
    public sealed class Bump { public string Id; public Vec2 At; public double HeadingDeg, Width; public const double BumpKmh = 20; }

    public sealed class NpcYield
    {
        /// <summary>A lane id, or "ego" for the learner.</summary>
        public string To; public Vec2 At; public double GapS;
    }

    public sealed class Track
    {
        public string Id; public int Version; public string Family;
        public string[] LearningGoals;
        public double Friction;
        /// <summary>How far the driver sees on this drive, in metres; 0 = not judged (Sight.cs). Set by the scenario, with the
        /// rule it goes by, before the Simulation is made.</summary>
        public double SightM; public string SightFactId;
        /// <summary>In the dark: from how far someone without a reflector is seen, in metres; 0 = not judged (Sight.cs).</summary>
        public double DarkSeenM; public string DarkFactId;
        /// <summary>Vans parked before zebra crossings (HiddenPeople.Park), and the rule the drive is judged by; null = none.</summary>
        public List<ParkedVan> ParkedVans; public string HiddenFactId;
        /// <summary>Children by the road (ChildrenNear.Place), and the rule the drive is judged by; null = none.</summary>
        public List<ChildrenSpot> Children; public string ChildrenFactId;
        /// <summary>Buses letting people on and off (StandingBuses.Place), and the rule the drive is judged by; null = none.</summary>
        public List<StandingBus> Buses; public string BusFactId;
        public Dictionary<string, Lane> Lanes = new Dictionary<string, Lane>();
        public Dictionary<string, Zone> Zones = new Dictionary<string, Zone>();
        public Dictionary<string, Vec2> ConflictPoints = new Dictionary<string, Vec2>();
        public Vec2 EgoPos; public double EgoHeadingRad, EgoSpeedMps;
        public List<NpcSpec> Npcs = new List<NpcSpec>();
        public string EndZone; public double TimeoutS;
        public List<RuleSpec> Rules = new List<RuleSpec>();
        public double WRules, WRisk, WSmooth, WEco;
        public int PassMinScore; public bool PassNoCritical;
        public List<Sign> Signs = new List<Sign>();
        public List<PedestrianSpec> Pedestrians = new List<PedestrianSpec>();
        public List<Crossing> Crossings = new List<Crossing>();
        public Dictionary<string, WalkLoop> WalkLoops = new Dictionary<string, WalkLoop>();
        public List<TrafficSignal> Signals = new List<TrafficSignal>();
        public List<Carriageway> Carriageways = new List<Carriageway>();
        public List<Bump> Bumps = new List<Bump>();

        /// <summary>The speed limit in force at p, for the speedometer (2026-12-13): the lowest of the max_speed rules
        /// whose zone contains p - the one a driver would be faulted under first - with that rule's tolerance. False
        /// where no limit rule covers p: then there is no limit to show, rather than a guessed one.</summary>
        public bool SpeedLimitAt(Vec2 p, out double kmh, out double toleranceKmh) { return SpeedLimitAt(p, Rules, out kmh, out toleranceKmh); }

        /// <summary>The same, looking only at these rules: for many points close together, take SpeedRulesIn a box round them
        /// first. A big town has hundreds of rules.</summary>
        public bool SpeedLimitAt(Vec2 p, List<RuleSpec> among, out double kmh, out double toleranceKmh)
        {
            kmh = double.PositiveInfinity; toleranceKmh = 0;
            foreach (var r in among)
            {
                if (r.Type != "max_speed" || r.Kmh >= kmh) continue;
                Zone z;
                if (r.Zone == null || !Zones.TryGetValue(r.Zone, out z) || !z.Contains(p)) continue;
                kmh = r.Kmh; toleranceKmh = r.ToleranceKmh;
            }
            if (double.IsPositiveInfinity(kmh)) { kmh = 0; return false; }
            return true;
        }

        /// <summary>The speed rules, in their own order, that can hold anywhere in the box from lo to hi.</summary>
        public List<RuleSpec> SpeedRulesIn(Vec2 lo, Vec2 hi)
        {
            var found = new List<RuleSpec>();
            foreach (var r in Rules)
            {
                Zone z;
                if (r.Type != "max_speed" || r.Zone == null || !Zones.TryGetValue(r.Zone, out z)) continue;
                Vec2 reach = new Vec2(z.Radius, z.Radius), a = z.IsCircle ? z.Center - reach : z.Min, b = z.IsCircle ? z.Center + reach : z.Max;
                if (a.X <= hi.X && b.X >= lo.X && a.Y <= hi.Y && b.Y >= lo.Y) found.Add(r);
            }
            return found;
        }

        public RoadNetwork Network;     // optional (ADR-0014): roads and junctions a route can be planned on

        /// <summary>Start the drive somewhere else than the track says: standing on this road, so many metres along its lane.</summary>
        /// <summary>The same roads and road users, with conditions of its own: where it starts, how far one sees, the grip. For a drive on a
        /// track that others use too.</summary>
        public Track ForDrive()
        {
            var t = (Track)MemberwiseClone();
            if (Network != null) t.Network = new RoadNetwork { StartRoad = Network.StartRoad, Roads = Network.Roads, Junctions = Network.Junctions };
            return t;
        }

        public void StartOn(string road, double atM)
        {
            Road r;
            if (Network == null || !Network.Roads.TryGetValue(road, out r)) throw new ArgumentException("no road " + road + " on " + Id);
            var lane = Lanes[r.Lane];
            if (atM < 0 || atM + 1 > lane.Length) throw new ArgumentException("road " + road + " is " + lane.Length.ToString("0") + " m, cannot start at " + atM);
            Vec2 a = lane.PointAt(atM), b = lane.PointAt(atM + 1);
            EgoPos = a; EgoHeadingRad = Math.Atan2(b.Y - a.Y, b.X - a.X); EgoSpeedMps = 0;
            Network.StartRoad = road;
        }
    }

    public sealed class TrackFormatException : Exception
    {
        public readonly List<string> Problems;
        public TrackFormatException(List<string> problems) : base("Invalid track: " + string.Join("; ", problems)) { Problems = problems; }
    }

    public static class TrackLoader
    {
        static readonly string[] Predicates = { "max_speed", "must_yield", "min_following_time", "must_stop", "must_yield_pedestrian", "must_stop_at_signal", "keep_right" };
        static readonly string[] SignTypes = { "b1", "b2", "c31", "a30" };

        public static Track Parse(string json)
        {
            var problems = new List<string>();
            Track t = null;
            try { t = Build(Json.Parse(json), problems); }
            catch (JsonException ex) { problems.Add(ex.Message); }
            if (problems.Count > 0 || t == null) throw new TrackFormatException(problems);
            return t;
        }

        static bool ParseSeverity(string s, out Severity v)
        {
            v = Severity.Minor;
            if (s == "minor") return true;
            if (s == "major") { v = Severity.Major; return true; }
            if (s == "critical") { v = Severity.Critical; return true; }
            return false;
        }

        static Vec2 Pt(object o, string what)
        {
            var a = Json.Arr(o, what);
            if (a.Count != 2) throw new JsonException(what + " must be [x, y]");
            return new Vec2(Json.Num(a[0], what + "[0]"), Json.Num(a[1], what + "[1]"));
        }

        static Track Build(object root, List<string> problems)
        {
            var r = Json.Obj(root, "track");
            var t = new Track();
            if (Json.Str(Json.Get(r, "schema", "track"), "schema") != "drivesim.track/1") problems.Add("schema must be drivesim.track/1");
            t.Id = Json.Str(Json.Get(r, "id", "track"), "id");
            t.Version = (int)Json.Num(Json.Get(r, "version", "track"), "version");
            if (t.Version < 1) problems.Add("version must be >= 1");
            t.Family = Json.Str(Json.Get(r, "family", "track"), "family");

            var goals = Json.Arr(Json.Get(r, "learning_goals", "track"), "learning_goals");
            if (goals.Count == 0) problems.Add("learning_goals needs at least one fact");
            t.LearningGoals = new string[goals.Count];
            for (int i = 0; i < goals.Count; i++) t.LearningGoals[i] = Json.Str(goals[i], "learning_goals[" + i + "]");

            var cond = Json.Obj(Json.Get(r, "conditions", "track"), "conditions");
            t.Friction = Json.Num(Json.Get(cond, "friction", "conditions"), "friction");
            if (t.Friction <= 0 || t.Friction > 1) problems.Add("friction must be in (0, 1]");

            var map = Json.Obj(Json.Get(r, "map", "track"), "map");
            foreach (var lo in Json.Arr(Json.Get(map, "lanes", "map"), "lanes"))
            {
                var l = Json.Obj(lo, "lane");
                string id = Json.Str(Json.Get(l, "id", "lane"), "lane.id");
                double lim = Json.Num(Json.Get(l, "speed_limit_kmh", "lane " + id), "speed_limit_kmh");
                if (t.Lanes.ContainsKey(id)) { problems.Add("duplicate lane " + id); continue; }
                bool hasRing = l.ContainsKey("ring"), hasPts = l.ContainsKey("points");
                if (hasRing == hasPts) { problems.Add("lane " + id + ": exactly one of points / ring"); continue; }
                if (hasRing)
                {
                    var ring = Json.Obj(l["ring"], "ring");
                    double rad = Json.Num(Json.Get(ring, "radius", "ring"), "radius");
                    if (rad <= 0) { problems.Add("lane " + id + ": radius must be > 0"); continue; }
                    t.Lanes[id] = Lane.Ring(id, lim, Pt(Json.Get(ring, "center", "ring"), "center"), rad, Json.Bool(Json.Get(ring, "ccw", "ring"), "ccw"));
                }
                else
                {
                    var pa = Json.Arr(l["points"], "points");
                    if (pa.Count < 2) { problems.Add("lane " + id + ": needs at least 2 points"); continue; }
                    var pts = new Vec2[pa.Count];
                    for (int i = 0; i < pa.Count; i++) pts[i] = Pt(pa[i], "lane " + id + " point");
                    t.Lanes[id] = Lane.Polyline(id, lim, pts);
                }
            }
            if (t.Lanes.Count == 0) problems.Add("map needs lanes");

            foreach (var zo in Json.Arr(Json.Get(map, "zones", "map"), "zones"))
            {
                var z = Json.Obj(zo, "zone");
                string id = Json.Str(Json.Get(z, "id", "zone"), "zone.id");
                if (t.Zones.ContainsKey(id)) { problems.Add("duplicate zone " + id); continue; }
                string shape = Json.Str(Json.Get(z, "shape", "zone " + id), "shape");
                if (shape == "circle")
                {
                    double rad = Json.Num(Json.Get(z, "radius", "zone " + id), "radius");
                    if (rad <= 0) { problems.Add("zone " + id + ": radius must be > 0"); continue; }
                    t.Zones[id] = new Zone { Id = id, IsCircle = true, Center = Pt(Json.Get(z, "center", "zone " + id), "center"), Radius = rad };
                }
                else if (shape == "rect")
                {
                    var mn = Pt(Json.Get(z, "min", "zone " + id), "min"); var mx = Pt(Json.Get(z, "max", "zone " + id), "max");
                    if (mn.X >= mx.X || mn.Y >= mx.Y) { problems.Add("zone " + id + ": min must be below max"); continue; }
                    t.Zones[id] = new Zone { Id = id, Min = mn, Max = mx };
                }
                else problems.Add("zone " + id + ": unknown shape " + shape);
            }
            object cps;
            if (map.TryGetValue("conflict_points", out cps))
                foreach (var po in Json.Arr(cps, "conflict_points"))
                {
                    var p = Json.Obj(po, "conflict point");
                    t.ConflictPoints[Json.Str(Json.Get(p, "id", "conflict point"), "id")] = Pt(Json.Get(p, "pos", "conflict point"), "pos");
                }
            object signs;
            if (map.TryGetValue("signs", out signs))
                foreach (var so in Json.Arr(signs, "signs"))
                {
                    var sd = Json.Obj(so, "sign");
                    var sg = new Sign { Id = Json.Str(Json.Get(sd, "id", "sign"), "sign.id"), Type = Json.Str(Json.Get(sd, "type", "sign"), "sign.type") };
                    if (Array.IndexOf(SignTypes, sg.Type) < 0) problems.Add("sign " + sg.Id + ": unknown type " + sg.Type);
                    sg.Pos = Pt(Json.Get(sd, "pos", "sign " + sg.Id), "pos");
                    sg.FacingDeg = Json.Num(Json.Get(sd, "facing_deg", "sign " + sg.Id), "facing_deg");
                    sg.FactId = Json.Str(Json.Get(sd, "fact", "sign " + sg.Id), "fact");
                    object line;
                    if (sd.TryGetValue("line", out line))
                    {
                        var la = Json.Arr(line, "line");
                        if (la.Count != 2) problems.Add("sign " + sg.Id + ": line needs two points");
                        else { sg.HasLine = true; sg.LineA = Pt(la[0], "line[0]"); sg.LineB = Pt(la[1], "line[1]"); }
                    }
                    object rule;
                    if (sd.TryGetValue("rule", out rule)) sg.RuleId = Json.Str(rule, "rule");
                    if (sg.Type == "c31" && sg.RuleId == null) problems.Add("sign " + sg.Id + ": a c31 sign needs the max_speed rule it puts in force");
                    if (sg.Type != "c31" && sg.RuleId != null) problems.Add("sign " + sg.Id + ": only c31 signs name a rule");
                    object dist;
                    if (sd.TryGetValue("distance_m", out dist))
                    {
                        sg.DistanceM = Json.Num(dist, "distance_m");
                        if (sg.Type != "a30") problems.Add("sign " + sg.Id + ": only a warning sign carries a distance plate");
                        if (!(sg.DistanceM > 0)) problems.Add("sign " + sg.Id + ": distance_m must be > 0");
                    }
                    t.Signs.Add(sg);
                }
            object loops;
            if (map.TryGetValue("walk_loops", out loops))
                foreach (var lo in Json.Arr(loops, "walk_loops"))
                {
                    var ld = Json.Obj(lo, "walk_loop"); string id = Json.Str(Json.Get(ld, "id", "walk_loop"), "walk_loop.id");
                    var pts = Json.Arr(Json.Get(ld, "points", "walk_loop " + id), "points"); var ring = new Vec2[pts.Count];
                    for (int i = 0; i < ring.Length; i++) ring[i] = Pt(pts[i], "points[" + i + "]");
                    if (ring.Length < 3) { problems.Add("walk_loop " + id + ": needs at least three points"); continue; }
                    if (t.WalkLoops.ContainsKey(id)) { problems.Add("walk_loop " + id + ": used twice"); continue; }
                    var wl = new WalkLoop(id, ring);
                    if (wl.Length < 20) { problems.Add("walk_loop " + id + ": shorter than 20 m"); continue; }
                    t.WalkLoops[id] = wl;
                }
            object peds;
            if (map.TryGetValue("pedestrians", out peds))
                foreach (var po in Json.Arr(peds, "pedestrians"))
                {
                    var pd = Json.Obj(po, "pedestrian");
                    var ps = new PedestrianSpec { Id = Json.Str(Json.Get(pd, "id", "pedestrian"), "pedestrian.id") };
                    object onLoop;
                    if (pd.TryGetValue("loop", out onLoop))
                    {
                        WalkLoop wl; object x;
                        if (!t.WalkLoops.TryGetValue(Json.Str(onLoop, "loop"), out wl)) { problems.Add("pedestrian " + ps.Id + ": no such walk_loop"); continue; }
                        ps.Loop = wl; double h; ps.A = wl.At(0, out h); ps.B = wl.At(wl.Length / 2, out h);
                        ps.SpeedKmh = Json.Num(Json.Get(pd, "speed_kmh", "pedestrian " + ps.Id), "speed_kmh");
                        if (ps.SpeedKmh <= 0 || ps.SpeedKmh > 15) { problems.Add("pedestrian " + ps.Id + ": speed_kmh must be in (0, 15]"); continue; }
                        if (pd.TryGetValue("start_m", out x)) ps.StartM = Json.Num(x, "start_m");
                        if (pd.TryGetValue("side_m", out x)) ps.SideM = Json.Num(x, "side_m");
                        if (pd.TryGetValue("pause", out x))
                        {
                            var pa = Json.Arr(x, "pause");
                            if (pa.Count != 2) problems.Add("pedestrian " + ps.Id + ": pause needs [metres, seconds]");
                            else { ps.PauseAtM = Json.Num(pa[0], "pause[0]"); ps.PauseS = Json.Num(pa[1], "pause[1]"); }
                            if (ps.PauseAtM < 0 || ps.PauseAtM > wl.Length || ps.PauseS < 0) problems.Add("pedestrian " + ps.Id + ": pause must lie on the loop and last a while");
                        }
                        if (pd.TryGetValue("group", out x)) ps.Group = Json.Str(x, "group");
                        if (Math.Abs(ps.SideM) > 0.5) problems.Add("pedestrian " + ps.Id + ": side_m must be within 0.5 m");
                        if (pd.TryGetValue("vary", out x)) ps.Vary = Json.Bool(x, "vary");
                        t.Pedestrians.Add(ps); continue;
                    }
                    var path = Json.Arr(Json.Get(pd, "path", "pedestrian " + ps.Id), "path");
                    if (path.Count != 2) { problems.Add("pedestrian " + ps.Id + ": path needs two points"); continue; }
                    ps.A = Pt(path[0], "path[0]"); ps.B = Pt(path[1], "path[1]");
                    ps.SpeedKmh = Json.Num(Json.Get(pd, "speed_kmh", "pedestrian " + ps.Id), "speed_kmh");
                    ps.SpawnT = Json.Num(Json.Get(pd, "spawn_t", "pedestrian " + ps.Id), "spawn_t");
                    ps.PeriodS = Json.Num(Json.Get(pd, "period_s", "pedestrian " + ps.Id), "period_s");
                    if (ps.SpeedKmh <= 0 || ps.SpeedKmh > 15) { problems.Add("pedestrian " + ps.Id + ": speed_kmh must be in (0, 15]"); continue; }
                    if (Vec2.Distance(ps.A, ps.B) < 1) { problems.Add("pedestrian " + ps.Id + ": path shorter than 1 m"); continue; }
                    if (ps.SpawnT < 0) problems.Add("pedestrian " + ps.Id + ": spawn_t must be >= 0");
                    if (ps.PeriodS < ps.WalkS + 1) problems.Add("pedestrian " + ps.Id + ": period_s must leave at least 1 s after the walk");
                    object vy;
                    if (pd.TryGetValue("vary", out vy)) ps.Vary = Json.Bool(vy, "vary");
                    object roam;
                    if (pd.TryGetValue("roam", out roam))
                    {
                        var ro = Json.Arr(roam, "roam");
                        if (ro.Count != 2) problems.Add("pedestrian " + ps.Id + ": roam needs two offsets, one each way");
                        else
                        {
                            ps.RoamBack = Pt(ro[0], "roam[0]"); ps.RoamOn = Pt(ro[1], "roam[1]");
                            if (ps.RoamBack.Value.Length > 40 || ps.RoamOn.Value.Length > 40) problems.Add("pedestrian " + ps.Id + ": roam must be within 40 m");
                        }
                        if (!ps.Vary || !pd.ContainsKey("strolls")) problems.Add("pedestrian " + ps.Id + ": roam needs vary and strolls");
                    }
                    object strolls;
                    if (pd.TryGetValue("strolls", out strolls) && strolls != null)
                    {
                        var sa = Json.Arr(strolls, "strolls");
                        if (sa.Count != 2) problems.Add("pedestrian " + ps.Id + ": strolls needs two entries, one per end (null for none)");
                        else
                        {
                            if (sa[0] != null) ps.StrollA = Pt(sa[0], "strolls[0]");
                            if (sa[1] != null) ps.StrollB = Pt(sa[1], "strolls[1]");
                            if (ps.StrollA.HasValue && Vec2.Distance(ps.StrollA.Value, ps.A) > 40) problems.Add("pedestrian " + ps.Id + ": strolls[0] must be within 40 m of path[0]");
                            if (ps.StrollB.HasValue && Vec2.Distance(ps.StrollB.Value, ps.B) > 40) problems.Add("pedestrian " + ps.Id + ": strolls[1] must be within 40 m of path[1]");
                        }
                    }
                    t.Pedestrians.Add(ps);
                }
            object xws;
            if (map.TryGetValue("crossings", out xws))
                foreach (var xo in Json.Arr(xws, "crossings"))
                {
                    var xd = Json.Obj(xo, "crossing");
                    var x = new Crossing { Id = Json.Str(Json.Get(xd, "id", "crossing"), "crossing.id") };
                    x.A = Pt(Json.Get(xd, "a", "crossing " + x.Id), "a"); x.B = Pt(Json.Get(xd, "b", "crossing " + x.Id), "b");
                    x.Width = Json.Num(Json.Get(xd, "width", "crossing " + x.Id), "width");
                    if (x.Width < 2 || x.Width > 8) problems.Add("crossing " + x.Id + ": width must be 2-8 m");
                    t.Crossings.Add(x);
                }
            object sigs;
            if (map.TryGetValue("signals", out sigs))
                foreach (var so in Json.Arr(sigs, "signals"))
                {
                    var sd = Json.Obj(so, "signal");
                    var sg = new TrafficSignal { Id = Json.Str(Json.Get(sd, "id", "signal"), "signal.id") };
                    string at = "signal " + sg.Id;
                    sg.Pos = Pt(Json.Get(sd, "pos", at), "pos");
                    sg.FacingDeg = Json.Num(Json.Get(sd, "facing_deg", at), "facing_deg");
                    var la = Json.Arr(Json.Get(sd, "stop_line", at), "stop_line");
                    if (la.Count != 2) { problems.Add(at + ": stop_line needs two points"); continue; }
                    sg.LineA = Pt(la[0], "stop_line[0]"); sg.LineB = Pt(la[1], "stop_line[1]");
                    var ph = Json.Obj(Json.Get(sd, "phases", at), "phases");
                    sg.RedS = Json.Num(Json.Get(ph, "red_s", at), "red_s");
                    sg.RedYellowS = Json.Num(Json.Get(ph, "red_yellow_s", at), "red_yellow_s");
                    sg.GreenS = Json.Num(Json.Get(ph, "green_s", at), "green_s");
                    sg.YellowS = Json.Num(Json.Get(ph, "yellow_s", at), "yellow_s");
                    object off; sg.OffsetS = ph.TryGetValue("offset_s", out off) ? Json.Num(off, "offset_s") : 0;
                    // Short phases are a trap, not a lesson: a yellow under 3 s cannot be stopped for from 50 km/h.
                    if (sg.RedS < 5 || sg.GreenS < 5 || sg.YellowS < 3 || sg.YellowS > 6 || sg.RedYellowS < 1 || sg.RedYellowS > 3)
                        problems.Add(at + ": phases out of range (red, green >= 5 s; yellow 3-6 s; red+yellow 1-3 s)");
                    t.Signals.Add(sg);
                }
            object cws;
            if (map.TryGetValue("carriageways", out cws))
                foreach (var co in Json.Arr(cws, "carriageways"))
                {
                    var cd = Json.Obj(co, "carriageway");
                    var cw = new Carriageway { Id = Json.Str(Json.Get(cd, "id", "carriageway"), "carriageway.id") };
                    string at = "carriageway " + cw.Id;
                    object ringO;
                    if (cd.TryGetValue("ring", out ringO))
                    {
                        // A roundabout's ring road: a circle, driven counter-clockwise (TrF 3 kap. 13 §).
                        var rg = Json.Obj(ringO, at + " ring");
                        double rad = Json.Num(Json.Get(rg, "radius", at), "radius");
                        if (rad < 6 || rad > 40) problems.Add(at + ": ring radius must be 6-40 m");
                        cw.Line = Lane.Ring(cw.Id, 0, Pt(Json.Get(rg, "center", at), "center"), rad, true);
                    }
                    else
                    {
                        var pa = Json.Arr(Json.Get(cd, "points", at), "points");
                        if (pa.Count < 2) { problems.Add(at + ": needs at least 2 points"); continue; }
                        var pts = new Vec2[pa.Count];
                        for (int i = 0; i < pa.Count; i++) pts[i] = Pt(pa[i], at + " point");
                        cw.Line = Lane.Polyline(cw.Id, 0, pts);
                    }
                    cw.Width = Json.Num(Json.Get(cd, "width", at), "width");
                    if (cw.Width < 5 || cw.Width > 12) problems.Add(at + ": width must be 5-12 m");
                    string cl = Json.Str(Json.Get(cd, "centre_line", at), "centre_line");
                    if (cl == "dashed") cw.Centre = CentreLine.Dashed; else if (cl == "solid") cw.Centre = CentreLine.Solid;
                    else if (cl != "none") problems.Add(at + ": centre_line must be dashed, solid or none");
                    object ru; if (cd.TryGetValue("rural", out ru)) cw.Rural = Json.Bool(ru, "rural");
                    if (t.Carriageways.Exists(x => x.Id == cw.Id)) problems.Add("duplicate carriageway " + cw.Id);
                    t.Carriageways.Add(cw);
                }
            object bumpsO;
            if (map.TryGetValue("bumps", out bumpsO))
                foreach (var bo in Json.Arr(bumpsO, "bumps"))
                {
                    var bd = Json.Obj(bo, "bump");
                    var b = new Bump { Id = Json.Str(Json.Get(bd, "id", "bump"), "bump.id") };
                    b.At = Pt(Json.Get(bd, "at", "bump " + b.Id), "bump.at");
                    b.HeadingDeg = Json.Num(Json.Get(bd, "heading_deg", "bump " + b.Id), "heading_deg");
                    b.Width = Json.Num(Json.Get(bd, "width", "bump " + b.Id), "width");
                    if (b.Width < 2 || b.Width > 12) problems.Add("bump " + b.Id + ": width must be 2-12 m");
                    t.Bumps.Add(b);
                }
            object net;
            if (map.TryGetValue("network", out net)) t.Network = RoadNetwork.Build(Json.Obj(net, "network"), t, problems);

            var ego = Json.Obj(Json.Get(r, "ego", "track"), "ego");
            t.EgoPos = Pt(Json.Get(ego, "pos", "ego"), "ego.pos");
            t.EgoHeadingRad = Json.Num(Json.Get(ego, "heading_deg", "ego"), "heading_deg") * Math.PI / 180.0;
            t.EgoSpeedMps = Json.Num(Json.Get(ego, "speed_kmh", "ego"), "speed_kmh") / 3.6;
            if (t.EgoSpeedMps < 0) problems.Add("ego speed must be >= 0");

            object npcs;
            if (r.TryGetValue("npcs", out npcs))
                foreach (var no in Json.Arr(npcs, "npcs"))
                {
                    var n = Json.Obj(no, "npc");
                    var spec = new NpcSpec
                    {
                        Id = Json.Str(Json.Get(n, "id", "npc"), "npc.id"), Lane = Json.Str(Json.Get(n, "lane", "npc"), "npc.lane"),
                        S0 = Json.Num(Json.Get(n, "s0", "npc"), "s0"), SpeedKmh = Json.Num(Json.Get(n, "speed_kmh", "npc"), "speed_kmh"),
                        SpawnT = Json.Num(Json.Get(n, "spawn_t", "npc"), "spawn_t")
                    };
                    object drive;
                    if (n.TryGetValue("drive", out drive))
                    {
                        string dv = Json.Str(drive, "drive");
                        if (dv == "careful") spec.Careful = true; else if (dv != "fixed") problems.Add("npc " + spec.Id + ": drive must be fixed or careful");
                    }
                    object fl;
                    if (n.TryGetValue("follow_limits", out fl))
                    {
                        spec.FollowLimits = Json.Bool(fl, "follow_limits");
                        if (spec.FollowLimits && !spec.Careful) problems.Add("npc " + spec.Id + ": follow_limits needs drive: careful");
                    }
                    object ys;
                    if (n.TryGetValue("yield", out ys))
                        foreach (var yo in Json.Arr(ys, "yield"))
                        {
                            var y = Json.Obj(yo, "yield");
                            var ny = new NpcYield { To = Json.Str(Json.Get(y, "to", "npc " + spec.Id + " yield"), "to"), At = Pt(Json.Get(y, "at", "npc " + spec.Id + " yield"), "yield.at"), GapS = Json.Num(Json.Get(y, "gap_s", "npc " + spec.Id + " yield"), "gap_s") };
                            if (ny.To != "ego" && !t.Lanes.ContainsKey(ny.To)) problems.Add("npc " + spec.Id + ": yields to unknown lane " + ny.To);
                            if (ny.GapS < 1 || ny.GapS > 15) problems.Add("npc " + spec.Id + ": yield gap_s must be 1-15");
                            spec.Yields.Add(ny);
                        }
                    if (spec.Yields.Count > 0 && !spec.Careful) problems.Add("npc " + spec.Id + ": only a careful NPC can yield");
                    object stops;
                    if (n.TryGetValue("stops", out stops))
                        foreach (var so in Json.Arr(stops, "stops"))
                        {
                            var sd = Json.Obj(so, "stop");
                            var ns = new NpcStop { At = Pt(Json.Get(sd, "at", "npc " + spec.Id + " stop"), "stop.at"), WaitS = Json.Num(Json.Get(sd, "wait_s", "npc " + spec.Id + " stop"), "wait_s") };
                            if (ns.WaitS <= 0 || ns.WaitS > 60) problems.Add("npc " + spec.Id + ": stop wait_s must be 0-60");
                            spec.Stops.Add(ns);
                        }
                    if (spec.Stops.Count > 0 && !spec.Careful) problems.Add("npc " + spec.Id + ": only a careful NPC can stop at stops");
                    object len;
                    if (n.TryGetValue("length_m", out len))
                    {
                        spec.LengthM = Json.Num(len, "length_m");
                        if (spec.LengthM < 3 || spec.LengthM > 14) problems.Add("npc " + spec.Id + ": length_m must be 3-14");
                    }
                    object kind;
                    if (n.TryGetValue("kind", out kind))
                    {
                        spec.Kind = Json.Str(kind, "kind");
                        if (Array.IndexOf(NpcSpec.Kinds, spec.Kind) < 0) problems.Add("npc " + spec.Id + ": kind must be car, van, lorry or bus");
                    }
                    object rs;
                    if (n.TryGetValue("respawn_s", out rs))
                    {
                        spec.RespawnS = Json.Num(rs, "respawn_s");
                        if (spec.RespawnS < 5 || spec.RespawnS > 600) problems.Add("npc " + spec.Id + ": respawn_s must be 5-600");
                        if (!spec.Careful) problems.Add("npc " + spec.Id + ": respawn_s needs drive: careful");
                    }
                    object vs;
                    if (n.TryGetValue("vary_s", out vs))
                    {
                        spec.VaryS = Json.Num(vs, "vary_s");
                        if (spec.VaryS < 0 || spec.VaryS > 300) problems.Add("npc " + spec.Id + ": vary_s must be 0-300");
                        if (spec.RespawnS <= 0) problems.Add("npc " + spec.Id + ": vary_s needs respawn_s");
                    }
                    object ss;
                    if (n.TryGetValue("start_s", out ss))
                    {
                        spec.StartS = Json.Num(ss, "start_s");
                        if (spec.StartS < 0) problems.Add("npc " + spec.Id + ": start_s must not be negative");
                        if (spec.RespawnS <= 0) problems.Add("npc " + spec.Id + ": start_s needs respawn_s");
                    }
                    object fs;
                    if (n.TryGetValue("follow_s", out fs))
                    {
                        spec.FollowS = Json.Num(fs, "follow_s");
                        if (spec.FollowS < 1 || spec.FollowS > 4) problems.Add("npc " + spec.Id + ": follow_s must be 1-4");
                        if (!spec.Careful) problems.Add("npc " + spec.Id + ": follow_s needs drive: careful");
                    }
                    object ac;
                    if (n.TryGetValue("accel", out ac))
                    {
                        spec.AccelMps2 = Json.Num(ac, "accel");
                        if (spec.AccelMps2 < 1 || spec.AccelMps2 > 3.5) problems.Add("npc " + spec.Id + ": accel must be 1-3.5");
                        if (!spec.Careful) problems.Add("npc " + spec.Id + ": accel needs drive: careful");
                    }
                    object mk;
                    if (n.TryGetValue("margin_kmh", out mk))
                    {
                        spec.MarginKmh = Json.Num(mk, "margin_kmh");
                        if (spec.MarginKmh < 0 || spec.MarginKmh > 10) problems.Add("npc " + spec.Id + ": margin_kmh must be 0-10");
                        if (!spec.FollowLimits) problems.Add("npc " + spec.Id + ": margin_kmh needs follow_limits");
                    }
                    object al;
                    if (n.TryGetValue("alt", out al))
                    {
                        foreach (var a in Json.Arr(al, "alt")) spec.AltLanes.Add(Json.Str(a, "alt"));
                        if (spec.RespawnS <= 0) problems.Add("npc " + spec.Id + ": alt needs respawn_s");
                        if (spec.Stops.Count > 0) problems.Add("npc " + spec.Id + ": a bus keeps its route (alt with stops)");
                    }
                    if (!t.Lanes.ContainsKey(spec.Lane)) problems.Add("npc " + spec.Id + ": unknown lane " + spec.Lane);
                    if (spec.S0 < 0 || spec.SpeedKmh < 0 || spec.SpawnT < 0) problems.Add("npc " + spec.Id + ": negative value");
                    t.Npcs.Add(spec);
                }
            // Alternative ways: each must be some NPC's own lane (whose give-way points it then uses) and start where
            // this one's starts, so the car comes back from the same place.
            var yieldsOf = new Dictionary<string, List<NpcYield>>();
            foreach (var sp in t.Npcs) if (!yieldsOf.ContainsKey(sp.Lane)) yieldsOf[sp.Lane] = sp.Yields;
            foreach (var sp in t.Npcs)
                foreach (var al in sp.AltLanes)
                {
                    List<NpcYield> ys; Lane la, lb;
                    if (!yieldsOf.TryGetValue(al, out ys) || !t.Lanes.TryGetValue(al, out la)) { problems.Add("npc " + sp.Id + ": alt " + al + " is no NPC's lane"); continue; }
                    if (!t.Lanes.TryGetValue(sp.Lane, out lb)) continue;
                    if (Vec2.Distance(la.PointAt(0), lb.PointAt(0)) > 1.0) { problems.Add("npc " + sp.Id + ": alt " + al + " does not start where its lane does"); continue; }
                    sp.Alts.Add(sp.On(al, ys));
                }

            var end = Json.Obj(Json.Get(r, "end", "track"), "end");
            t.EndZone = Json.Str(Json.Get(end, "zone", "end"), "end.zone");
            t.TimeoutS = Json.Num(Json.Get(end, "timeout_s", "end"), "timeout_s");
            if (!t.Zones.ContainsKey(t.EndZone)) problems.Add("end zone " + t.EndZone + " does not exist");
            if (t.TimeoutS <= 0) problems.Add("timeout_s must be > 0");

            var seen = new HashSet<string>();
            foreach (var ro in Json.Arr(Json.Get(r, "rules", "track"), "rules"))
            {
                var o = Json.Obj(ro, "rule");
                var rs = new RuleSpec { Id = Json.Str(Json.Get(o, "id", "rule"), "rule.id"), Type = Json.Str(Json.Get(o, "type", "rule"), "rule.type"), FactId = Json.Str(Json.Get(o, "fact", "rule"), "rule.fact") };
                if (!seen.Add(rs.Id)) problems.Add("duplicate rule " + rs.Id);
                if (Array.IndexOf(Predicates, rs.Type) < 0) { problems.Add("rule " + rs.Id + ": unknown predicate " + rs.Type); continue; }
                string sev = Json.Str(Json.Get(o, "severity", "rule " + rs.Id), "severity");
                if (sev == "minor") rs.Severity = Severity.Minor; else if (sev == "major") rs.Severity = Severity.Major; else if (sev == "critical") rs.Severity = Severity.Critical;
                else problems.Add("rule " + rs.Id + ": bad severity " + sev);
                object hd;
                if (o.TryGetValue("heading_deg", out hd))
                {
                    rs.HeadingDeg = Json.Num(hd, "heading_deg");
                    object ht; if (o.TryGetValue("heading_tol_deg", out ht)) rs.HeadingTolDeg = Json.Num(ht, "heading_tol_deg");
                    if (rs.HeadingTolDeg <= 0 || rs.HeadingTolDeg > 90) problems.Add("rule " + rs.Id + ": heading_tol_deg must be 1-90");
                    if (rs.Type != "must_yield" && rs.Type != "must_stop_at_signal") problems.Add("rule " + rs.Id + ": heading_deg only applies to must_yield and must_stop_at_signal");
                }
                if (rs.Type == "max_speed")
                {
                    rs.Zone = Json.Str(Json.Get(o, "zone", "rule " + rs.Id), "zone"); rs.Kmh = Json.Num(Json.Get(o, "kmh", "rule " + rs.Id), "kmh"); rs.ToleranceKmh = Json.Num(Json.Get(o, "tolerance_kmh", "rule " + rs.Id), "tolerance_kmh");
                    if (!t.Zones.ContainsKey(rs.Zone)) problems.Add("rule " + rs.Id + ": unknown zone " + rs.Zone);
                    if (rs.Kmh <= 0 || rs.ToleranceKmh < 0) problems.Add("rule " + rs.Id + ": bad limit/tolerance");
                }
                else if (rs.Type == "must_yield")
                {
                    rs.Zone = Json.Str(Json.Get(o, "zone", "rule " + rs.Id), "zone"); rs.ConflictPoint = Json.Str(Json.Get(o, "conflict_point", "rule " + rs.Id), "conflict_point");
                    rs.ToLane = Json.Str(Json.Get(o, "to_lane", "rule " + rs.Id), "to_lane"); rs.MinGapS = Json.Num(Json.Get(o, "min_gap_s", "rule " + rs.Id), "min_gap_s");
                    if (!t.Zones.ContainsKey(rs.Zone)) problems.Add("rule " + rs.Id + ": unknown zone " + rs.Zone);
                    if (!t.ConflictPoints.ContainsKey(rs.ConflictPoint)) problems.Add("rule " + rs.Id + ": unknown conflict point " + rs.ConflictPoint);
                    if (!t.Lanes.ContainsKey(rs.ToLane)) problems.Add("rule " + rs.Id + ": unknown lane " + rs.ToLane);
                    if (rs.MinGapS <= 0) problems.Add("rule " + rs.Id + ": min_gap_s must be > 0");
                }
                else if (rs.Type == "must_stop_at_signal")
                {
                    // VMF 3 kap. 6 §: red (and red+yellow) - do not pass the stop line; yellow - the same, unless the car
                    // was too close to stop safely when it turned. `zone` starts at the stop line.
                    rs.Zone = Json.Str(Json.Get(o, "zone", "rule " + rs.Id), "zone");
                    rs.Signal = Json.Str(Json.Get(o, "signal", "rule " + rs.Id), "signal");
                    object ys;
                    if (o.TryGetValue("yellow_severity", out ys)) { Severity yv; if (ParseSeverity(Json.Str(ys, "yellow_severity"), out yv)) rs.YellowSeverity = yv; else problems.Add("rule " + rs.Id + ": bad yellow_severity"); }
                    if (!t.Zones.ContainsKey(rs.Zone)) problems.Add("rule " + rs.Id + ": unknown zone " + rs.Zone);
                    if (!t.Signals.Exists(x => x.Id == rs.Signal)) problems.Add("rule " + rs.Id + ": unknown signal " + rs.Signal);
                }
                else if (rs.Type == "must_yield_pedestrian")
                {
                    // Väjningsplikt mot gående på obevakat övergångsställe: entering `zone` (the crossing on the road)
                    // while anyone is in `walk_zone` (the crossing plus the kerb edges - "on it, or about to step on").
                    rs.Zone = Json.Str(Json.Get(o, "zone", "rule " + rs.Id), "zone");
                    rs.WalkZone = Json.Str(Json.Get(o, "walk_zone", "rule " + rs.Id), "walk_zone");
                    if (!t.Zones.ContainsKey(rs.Zone)) problems.Add("rule " + rs.Id + ": unknown zone " + rs.Zone);
                    if (!t.Zones.ContainsKey(rs.WalkZone)) problems.Add("rule " + rs.Id + ": unknown walk_zone " + rs.WalkZone);
                    if (t.Crossings.Count == 0) problems.Add("rule " + rs.Id + ": a pedestrian rule needs a crossing drawn on the map");
                }
                else if (rs.Type == "keep_right")
                {
                    // TrF 3 kap. 7 §: right of the middle in the direction of travel. Needs a road with a middle.
                    if (!t.Carriageways.Exists(x => x.Centre != CentreLine.None)) problems.Add("rule " + rs.Id + ": keep_right needs a carriageway with a centre line");
                }
                else if (rs.Type == "must_stop")
                {
                    rs.Zone = Json.Str(Json.Get(o, "zone", "rule " + rs.Id), "zone");
                    if (!t.Zones.ContainsKey(rs.Zone)) problems.Add("rule " + rs.Id + ": unknown zone " + rs.Zone);
                }
                else
                {
                    rs.MinS = Json.Num(Json.Get(o, "min_s", "rule " + rs.Id), "min_s");
                    if (rs.MinS <= 0) problems.Add("rule " + rs.Id + ": min_s must be > 0");
                }
                t.Rules.Add(rs);
            }
            if (t.Rules.Count == 0) problems.Add("at least one rule");
            // A speed-limit sign and the limit it shows must be the same thing: the rule it names is a max_speed rule,
            // cited to the same fact, so the number on the sign is the number that is enforced.
            foreach (var sg in t.Signs)
            {
                if (sg.RuleId == null) continue;
                RuleSpec rs = null;
                foreach (var r0 in t.Rules) if (r0.Id == sg.RuleId) { rs = r0; break; }
                if (rs == null || rs.Type != "max_speed") { problems.Add("sign " + sg.Id + ": rule " + sg.RuleId + " is not a max_speed rule"); continue; }
                if (rs.FactId != sg.FactId) problems.Add("sign " + sg.Id + ": its rule cites " + rs.FactId + ", not the sign's fact " + sg.FactId);
                sg.Kmh = rs.Kmh;
            }

            var w = Json.Obj(Json.Get(Json.Obj(Json.Get(r, "scoring", "track"), "scoring"), "weights", "scoring"), "weights");
            t.WRules = Json.Num(Json.Get(w, "rules", "weights"), "rules"); t.WRisk = Json.Num(Json.Get(w, "risk", "weights"), "risk");
            t.WSmooth = Json.Num(Json.Get(w, "smooth", "weights"), "smooth"); t.WEco = Json.Num(Json.Get(w, "eco", "weights"), "eco");
            if (t.WRules < 0 || t.WRisk < 0 || t.WSmooth < 0 || t.WEco < 0 || Math.Abs(t.WRules + t.WRisk + t.WSmooth + t.WEco - 1.0) > 1e-9) problems.Add("scoring weights must be >= 0 and sum to 1");

            var pass = Json.Obj(Json.Get(r, "pass", "track"), "pass");
            t.PassMinScore = (int)Json.Num(Json.Get(pass, "min_score", "pass"), "min_score");
            t.PassNoCritical = Json.Bool(Json.Get(pass, "no_critical_faults", "pass"), "no_critical_faults");
            if (t.PassMinScore < 0 || t.PassMinScore > 100) problems.Add("min_score must be 0-100");
            return t;
        }
    }
}
