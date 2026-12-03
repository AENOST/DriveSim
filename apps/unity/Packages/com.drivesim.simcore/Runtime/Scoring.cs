// Scoring (docs/design/02-3d-foundation.md 3.3): four axes 0-100, weighted per track, plus the RunReport that is uploaded.
// FIRST DRAFT: the formulas are plausible, not calibrated against real learner data.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public sealed class RunReport
    {
        public string TrackId; public int TrackVersion, SimVersion; public uint Seed; public int Ticks; public double DurationS;
        public bool Finished, Passed; public int Score;
        public double Rules, Risk, Smooth, Eco;
        public List<Fault> Faults; public string StateHash;

        public Dictionary<string, object> ToDictionary()
        {
            var faults = new List<object>();
            foreach (var f in Faults)
            {
                var d = new Dictionary<string, object>(); d["t"] = Math.Round(f.T, 2); d["rule"] = f.RuleId;
                if (f.FactId != null) d["fact"] = f.FactId;
                d["severity"] = f.Severity.ToString().ToLowerInvariant();
                faults.Add(d);
            }
            var axes = new Dictionary<string, object>(); axes["rules"] = Rules; axes["risk"] = Risk; axes["smooth"] = Smooth; axes["eco"] = Eco;
            var r = new Dictionary<string, object>();
            r["schema"] = "drivesim.run-report/1"; r["track_id"] = TrackId; r["track_version"] = TrackVersion; r["sim_version"] = SimVersion;
            r["seed"] = (long)Seed; r["ticks"] = Ticks; r["duration_s"] = Math.Round(DurationS, 2); r["finished"] = Finished;
            r["score"] = Score; r["axes"] = axes; r["faults"] = faults; r["passed"] = Passed; r["state_hash"] = StateHash;
            return r;
        }

        public string ToJson() { return Json.Write(ToDictionary()); }
    }

    public static class Scorer
    {
        public const double MinorPenalty = 5, MajorPenalty = 15, CriticalPenalty = 40;

        static double Clamp100(double v) { return v < 0 ? 0 : (v > 100 ? 100 : Math.Round(v, 1)); }

        public static RunReport Build(Simulation sim)
        {
            var t = sim.Track;
            double pen = 0; bool critical = false;
            foreach (var f in sim.Faults)
            {
                if (f.Severity == Severity.Critical) { pen += CriticalPenalty; critical = true; }
                else if (f.Severity == Severity.Major) pen += MajorPenalty; else pen += MinorPenalty;
            }
            double ticks = Math.Max(1, sim.Tick);
            double minutes = Math.Max(sim.Time / 60.0, 1.0 / 60.0);
            double rules = Clamp100(100 - pen);
            double risk = Clamp100(100 - sim.Collisions * 60 - sim.NearMisses * 15);
            double jerkRms = Math.Sqrt(sim.SumJerkSq / ticks);
            double smooth = Clamp100(100 - jerkRms * 8 - sim.HarshBrakes * 10 - (sim.SteerReversals / minutes) * 0.5);
            double eco = Clamp100(100 - (sim.SumPosAccelSq / ticks) * 60);
            double weighted = t.WRules * rules + t.WRisk * risk + t.WSmooth * smooth + t.WEco * eco;
            int score = (int)Math.Round(weighted, MidpointRounding.AwayFromZero);
            bool passed = sim.Finished && score >= t.PassMinScore && !(t.PassNoCritical && critical);
            return new RunReport
            {
                TrackId = t.Id, TrackVersion = t.Version, SimVersion = Simulation.SimVersion, Seed = sim.Seed, Ticks = sim.Tick,
                DurationS = sim.Time, Finished = sim.Finished, Passed = passed, Score = score < 0 ? 0 : (score > 100 ? 100 : score),
                Rules = rules, Risk = risk, Smooth = smooth, Eco = eco, Faults = sim.Faults, StateHash = sim.StateHash
            };
        }
    }

    public static class Replay
    {
        /// <summary>Re-run a recorded input stream (held until the next change). The result must equal the original run.</summary>
        public static Simulation Run(Track track, uint seed, IList<InputFrame> frames, int maxTicks)
        {
            var sim = new Simulation(track, seed);
            int idx = 0; var cur = new VehicleInput(0, 0, 0);
            while (!sim.Done && sim.Tick < maxTicks)
            {
                while (idx < frames.Count && frames[idx].Tick <= sim.Tick) { cur = frames[idx].Input; idx++; }
                sim.Step(cur);
            }
            return sim;
        }
    }
}
