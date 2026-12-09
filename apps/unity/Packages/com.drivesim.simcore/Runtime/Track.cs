// Track definition (contract: packages/sim-contracts, schema drivesim.track/1) and its loader.
// The loader validates structure and cross-references and reports ALL problems at once.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum Severity { Minor = 0, Major = 1, Critical = 2 }

    public sealed class RuleSpec
    {
        public string Id, Type, FactId, Zone, ConflictPoint, ToLane;
        public Severity Severity;
        public double Kmh, ToleranceKmh, MinGapS, MinS;
    }

    /// <summary>A road sign (ADR-0014). Signs are content, not decoration: each names the rule fact it stands for,
    /// and a junction whose priority comes from a sign is only fair if that sign is drawn.</summary>
    public sealed class Sign
    {
        public string Id, Type, FactId;  // Type: "b1" (väjningsplikt), "b2" (stopplikt) or "c31" (hastighetsbegränsning)
        public string RuleId; public double Kmh;   // c31 only: the max_speed rule the sign puts in force, and its limit
        public Vec2 Pos; public double FacingDeg;   // the way the face looks, in sim degrees (0 = east)
        public bool HasLine; public Vec2 LineA, LineB;   // the give-way or stop line on the road, if any
    }

    public sealed class NpcSpec
    {
        public string Id, Lane;
        public double S0, SpeedKmh, SpawnT;
    }

    public sealed class Track
    {
        public string Id; public int Version; public string Family;
        public string[] LearningGoals;
        public double Friction;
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
        public RoadNetwork Network;      // optional (ADR-0014): roads and junctions a route can be planned on
    }

    public sealed class TrackFormatException : Exception
    {
        public readonly List<string> Problems;
        public TrackFormatException(List<string> problems) : base("Invalid track: " + string.Join("; ", problems)) { Problems = problems; }
    }

    public static class TrackLoader
    {
        static readonly string[] Predicates = { "max_speed", "must_yield", "min_following_time", "must_stop" };
        static readonly string[] SignTypes = { "b1", "b2", "c31" };

        public static Track Parse(string json)
        {
            var problems = new List<string>();
            Track t = null;
            try { t = Build(Json.Parse(json), problems); }
            catch (JsonException ex) { problems.Add(ex.Message); }
            if (problems.Count > 0 || t == null) throw new TrackFormatException(problems);
            return t;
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
                    t.Signs.Add(sg);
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
                    if (!t.Lanes.ContainsKey(spec.Lane)) problems.Add("npc " + spec.Id + ": unknown lane " + spec.Lane);
                    if (spec.S0 < 0 || spec.SpeedKmh < 0 || spec.SpawnT < 0) problems.Add("npc " + spec.Id + ": negative value");
                    t.Npcs.Add(spec);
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
