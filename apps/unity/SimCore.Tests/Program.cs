// Tests for SimCore. No test framework (the sandbox has no NuGet access): a tiny runner, run from CI with
//   dotnet build apps/unity/SimCore.Tests -p:UseAppHost=false && dotnet apps/unity/SimCore.Tests/bin/Debug/net8.0/SimCore.Tests.dll
// The fixtures under packages/sim-contracts are the contract with the JS side.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static class Program
    {
        static int n, failed;
        static void Ok(bool c, string m) { n++; if (!c) { failed++; Console.WriteLine("  FAIL " + m); } }
        static void Near(double a, double b, double tol, string m) { Ok(Math.Abs(a - b) <= tol, m + " (got " + a.ToString("F3", CultureInfo.InvariantCulture) + ", expected " + b.ToString("F3", CultureInfo.InvariantCulture) + " +-" + tol + ")"); }

        static string Repo
        {
            get
            {
                var d = new DirectoryInfo(AppContext.BaseDirectory);
                while (d != null && !File.Exists(Path.Combine(d.FullName, "package.json"))) d = d.Parent;
                if (d == null) throw new Exception("repo root not found");
                return d.FullName;
            }
        }

        static void Main()
        {
            string root = Repo;
            string trackPath = Path.Combine(root, "packages/sim-contracts/tracks/track.roundabout.yield.001.json");
            var track = TrackLoader.Parse(File.ReadAllText(trackPath));

            // ---- JSON reader
            Ok(Json.Num(((Dictionary<string, object>)Json.Parse("{\"a\":-1.5e2}"))["a"], "a") == -150, "json: numbers");
            Ok(Json.Str(((Dictionary<string, object>)Json.Parse("{\"a\":\"\\u00e5\\n\"}"))["a"], "a") == "å\n", "json: escapes");
            foreach (var bad in new[] { "{", "{\"a\":1,}", "[1 2]", "{\"a\":1,\"a\":2}", "nope", "{\"a\":01x}", "\"unterminated" })
            {
                bool threw = false;
                try { Json.Parse(bad); } catch (JsonException) { threw = true; }
                Ok(threw, "json: rejects " + bad);
            }
            Ok(Json.Write(new Dictionary<string, object> { { "b", 1.0 }, { "a", "x\"y" } }) == "{\"b\":1,\"a\":\"x\\\"y\"}", "json: writes in insertion order");

            // ---- Rng must match packages/core/src/rng.js exactly
            var fx = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/fixtures/rng.json"))), "fixture");
            foreach (var co in Json.Arr(Json.Get(fx, "cases", "fixture"), "cases"))
            {
                var c = Json.Obj(co, "case");
                object seed = Json.Get(c, "seed", "case");
                var rng = seed is string ? new Rng((string)seed) : new Rng((uint)Json.Num(seed, "seed"));
                var vals = Json.Arr(Json.Get(c, "values", "case"), "values");
                bool same = true;
                foreach (var v in vals) if (rng.Next() != Json.Num(v, "value")) same = false;
                Ok(same, "rng matches the JS fixture for seed " + seed);
            }

            // ---- track loader
            Ok(track.Id == "track.roundabout.yield.001" && track.Rules.Count == 2 && track.Npcs.Count == 1, "track: loads the sample");
            Near(track.Lanes["ring"].Length, 2 * Math.PI * 12, 1e-9, "track: ring length");
            Near(track.Lanes["approach"].Length, 48, 1e-9, "track: approach length");
            Ok(track.Zones["rbt_entry"].Contains(new Vec2(-14, 0)) && !track.Zones["rbt_entry"].Contains(new Vec2(0, 0)), "track: circle zone");
            Ok(track.Zones["approach_zone"].Contains(new Vec2(-30, 1)) && !track.Zones["approach_zone"].Contains(new Vec2(-30, 9)), "track: rect zone");
            Near(track.Lanes["ring"].ProjectS(new Vec2(-12, 0)), Math.PI * 12, 1e-6, "track: ProjectS on the ring");
            string raw = File.ReadAllText(trackPath);
            foreach (var broken in new[] {
                raw.Replace("\"drivesim.track/1\"", "\"drivesim.track/2\""),
                raw.Replace("\"rbt_entry\", \"conflict_point\"", "\"nope\", \"conflict_point\"").Replace("\"zone\": \"rbt_entry\"", "\"zone\": \"nope\""),
                raw.Replace("\"lane\": \"ring\"", "\"lane\": \"nope\""),
                raw.Replace("\"friction\": 0.8", "\"friction\": 0"),
                raw.Replace("\"eco\": 0.1", "\"eco\": 0.5"),
                raw.Replace("\"must_yield\"", "\"teleport\""),
                raw.Replace("\"critical\"", "\"fatal\"") })
            {
                bool threw = false;
                try { TrackLoader.Parse(broken); } catch (TrackFormatException) { threw = true; }
                Ok(threw, "track: a broken definition is refused");
            }

            // ---- vehicle: stopping distance must match the rule catalog
            var stop = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/fixtures/stopping-distance.json"))), "fixture");
            double reaction = Json.Num(Json.Get(stop, "reaction_s", "fixture"), "reaction_s");
            double mu = Json.Num(Json.Get(stop, "friction", "fixture"), "friction");
            double tolPct = Json.Num(Json.Get(stop, "tolerance_pct", "fixture"), "tolerance_pct");
            var vp = new VehicleParams();
            foreach (var co in Json.Arr(Json.Get(stop, "cases", "fixture"), "cases"))
            {
                var c = Json.Obj(co, "case");
                double kmh = Json.Num(Json.Get(c, "kmh", "case"), "kmh"), expect = Json.Num(Json.Get(c, "meters", "case"), "meters");
                var s = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = kmh / 3.6 };
                double t = 0;
                while (s.Speed > 0.05 && t < 30)
                {
                    var inp = t < reaction ? new VehicleInput(0, 0, 0) : new VehicleInput(0, 1, 0);
                    s = VehicleModel.Step(s, inp, mu, Simulation.Dt, vp); t += Simulation.Dt;
                }
                Near(s.Pos.X, expect, expect * tolPct / 100.0, "vehicle: stopping distance at " + kmh + " km/h");
            }
            {
                var s = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = 10 };
                var ice = s; var dry = s;
                for (int i = 0; i < 100; i++) { ice = VehicleModel.Step(ice, new VehicleInput(0, 1, 0), 0.15, Simulation.Dt, vp); dry = VehicleModel.Step(dry, new VehicleInput(0, 1, 0), 0.8, Simulation.Dt, vp); }
                Ok(ice.Pos.X > dry.Pos.X * 2, "vehicle: braking on ice takes much longer than on dry road");
                var back = VehicleModel.Step(new VehicleState { Speed = 0.1 }, new VehicleInput(0, 1, 0), 0.8, Simulation.Dt, vp);
                Ok(back.Speed == 0, "vehicle: braking never reverses the car");
                var nan = VehicleModel.Step(s, new VehicleInput(double.NaN, 5, -9), 0.8, Simulation.Dt, vp);
                Ok(!double.IsNaN(nan.Speed) && !double.IsNaN(nan.Pos.X), "vehicle: garbage input is clamped, never NaN");

                // ---- the wheels take time to move, which is what a turn is supposed to feel like
                var turn = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = 8 };
                var oneTick = VehicleModel.Step(turn, new VehicleInput(0, 0, 1), 0.8, Simulation.Dt, vp);
                double maxAtSpeed = vp.MaxSteerRad / (1.0 + (8.0 / vp.SteerSpeedRef) * (8.0 / vp.SteerSpeedRef));
                Ok(oneTick.SteerAngle > 0 && oneTick.SteerAngle < maxAtSpeed * 0.5,
                   "vehicle: full lock is not reached in a single tick");

                var winding = turn;
                for (int i = 0; i < 100; i++) winding = VehicleModel.Step(winding, new VehicleInput(0, 0, 1), 0.8, Simulation.Dt, vp);
                Ok(winding.SteerAngle > maxAtSpeed * 0.95, "vehicle: holding the input does reach full lock");

                var letGo = winding;
                for (int i = 0; i < 100; i++) letGo = VehicleModel.Step(letGo, new VehicleInput(0, 0, 0), 0.8, Simulation.Dt, vp);
                Ok(System.Math.Abs(letGo.SteerAngle) < 1e-9, "vehicle: releasing the input returns the wheels to centre");

                // Winding on is slower than letting go, the way a real wheel self-centres.
                int ticksOn = 0; var windOn = turn;
                while (windOn.SteerAngle < maxAtSpeed * 0.9 && ticksOn < 1000) { windOn = VehicleModel.Step(windOn, new VehicleInput(0, 0, 1), 0.8, Simulation.Dt, vp); ticksOn++; }
                int ticksOff = 0; var windOff = windOn;
                while (System.Math.Abs(windOff.SteerAngle) > maxAtSpeed * 0.1 && ticksOff < 1000) { windOff = VehicleModel.Step(windOff, new VehicleInput(0, 0, 0), 0.8, Simulation.Dt, vp); ticksOff++; }
                Ok(ticksOff < ticksOn, "vehicle: the wheel centres faster than it winds on");

                // The whole point: the same stab of steering turns the car less than it used to.
                var slow = turn; var instant = turn;
                for (int i = 0; i < 10; i++) slow = VehicleModel.Step(slow, new VehicleInput(0, 0, 1), 0.8, Simulation.Dt, vp);
                var ratedOff = new VehicleParams { SteerRateRadPerS = 1e6, SteerReturnRateRadPerS = 1e6 };
                for (int i = 0; i < 10; i++) instant = VehicleModel.Step(instant, new VehicleInput(0, 0, 1), 0.8, Simulation.Dt, ratedOff);
                Ok(System.Math.Abs(slow.Heading) < System.Math.Abs(instant.Heading),
                   "vehicle: a rate-limited wheel yaws the car less than one that snaps to lock");

                // ---- Pos is the rear axle, so the nose swings wide and the back wheels cut the corner.
                var arc = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = 7 };
                Vec2 prevRear = arc.Pos;
                Vec2 prevFront = new Vec2(arc.Pos.X + vp.WheelBase, arc.Pos.Y);
                double rearPath = 0, frontPath = 0;
                for (int i = 0; i < 250; i++)
                {
                    arc = VehicleModel.Step(arc, new VehicleInput(0.35, 0, 1), 0.8, Simulation.Dt, vp);
                    var front = new Vec2(arc.Pos.X + vp.WheelBase * System.Math.Cos(arc.Heading),
                                         arc.Pos.Y + vp.WheelBase * System.Math.Sin(arc.Heading));
                    rearPath += Vec2.Distance(arc.Pos, prevRear);
                    frontPath += Vec2.Distance(front, prevFront);
                    prevRear = arc.Pos; prevFront = front;
                }
                Ok(frontPath > rearPath * 1.02, "vehicle: through a turn the front axle travels further than the rear");
                Ok(System.Math.Abs(arc.Heading) > 0.5, "vehicle: that turn actually went somewhere");

                // The property that defines a bicycle model, and the reason the nose leads: the rear axle
                // never slides sideways, while the front axle tracks off at the steer angle. Checked as
                // geometry rather than as a radius, because speed keeps changing and with it the radius.
                System.Func<double, double, double> angDiff = (a, b) =>
                {
                    double d = (a - b) % (2 * System.Math.PI);
                    if (d > System.Math.PI) d -= 2 * System.Math.PI;
                    if (d < -System.Math.PI) d += 2 * System.Math.PI;
                    return System.Math.Abs(d);
                };
                System.Func<VehicleState, Vec2> frontAxle = st => new Vec2(
                    st.Pos.X + vp.WheelBase * System.Math.Cos(st.Heading),
                    st.Pos.Y + vp.WheelBase * System.Math.Sin(st.Heading));

                // Within grip: a gentle steer at a modest speed, wheel already wound on.
                var easy = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = 5 };
                for (int i = 0; i < 100; i++) easy = VehicleModel.Step(easy, new VehicleInput(0.08, 0, 0.6), 0.8, Simulation.Dt, vp);

                double worstRear = 0, worstFront = 0;
                for (int i = 0; i < 40; i++)
                {
                    var was = easy;
                    easy = VehicleModel.Step(easy, new VehicleInput(0.08, 0, 0.6), 0.8, Simulation.Dt, vp);
                    Vec2 dRear = easy.Pos - was.Pos;
                    Vec2 dFront = frontAxle(easy) - frontAxle(was);
                    worstRear = System.Math.Max(worstRear,
                        angDiff(System.Math.Atan2(dRear.Y, dRear.X), easy.Heading));
                    worstFront = System.Math.Max(worstFront,
                        angDiff(System.Math.Atan2(dFront.Y, dFront.X), easy.Heading + easy.SteerAngle));
                }
                Ok(worstRear < 1e-6, "vehicle: the rear axle never slides sideways - it goes where the car points");
                Ok(worstFront < 0.05, "vehicle: within grip the front axle tracks at the steer angle, so the nose leads");

                // Past grip: full lock at speed. The tyres cannot hold the yaw the geometry asks for, so the
                // car understeers - it turns less than the wheels are pointed, which is the point of the cap.
                var hard = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = 14 };
                for (int i = 0; i < 60; i++) hard = VehicleModel.Step(hard, new VehicleInput(0.5, 0, 1), 0.35, Simulation.Dt, vp);
                var hardBefore = hard;
                hard = VehicleModel.Step(hard, new VehicleInput(0.5, 0, 1), 0.35, Simulation.Dt, vp);
                double asked = hard.Speed * System.Math.Tan(hard.SteerAngle) / vp.WheelBase;
                double got = (hard.Heading - hardBefore.Heading) / Simulation.Dt;
                Ok(got < asked * 0.95, "vehicle: past the grip limit the car understeers rather than pivoting on command");
            }

            // ---- a careful drive passes, a reckless one does not
            var careful = Bots.Careful(track, 1);
            var report = Scorer.Build(careful);
            Ok(careful.Finished, "run: the careful driver reaches the finish");
            Ok(careful.Collisions == 0, "run: and hits nobody");
            Ok(!HasFault(careful, "yield_entry"), "run: and is not faulted for failing to give way");
            Ok(report.Passed, "run: the careful drive passes (score " + report.Score + ")");

            var reckless = Bots.Run(track, 1, 55);
            var rr = Scorer.Build(reckless);
            Ok(HasFault(reckless, "speed_approach"), "run: driving 55 in a 50 zone is a speeding fault");
            Ok(HasFault(reckless, "yield_entry"), "run: entering in front of a circulating car is a yield fault");
            Ok(!rr.Passed, "run: the reckless drive fails");
            Ok(rr.Score < report.Score, "run: and scores lower than the careful one");
            foreach (var f in reckless.Faults)
                if (f.RuleId != "collision") Ok(f.FactId != null && f.FactId.StartsWith("rf."), "run: fault " + f.RuleId + " references a rule fact");

            // ---- determinism and replay
            var a1 = Bots.Careful(track, 1); var a2 = Bots.Careful(track, 1);
            Ok(a1.StateHash == a2.StateHash, "determinism: the same drive gives the same state hash");
            var replayed = Replay.Run(track, 1, a1.Recorder.Frames, 5000);
            Ok(replayed.StateHash == a1.StateHash, "replay: the recorded input stream reproduces the run exactly");
            Ok(Scorer.Build(replayed).Score == Scorer.Build(a1).Score, "replay: and the same score");
            var held = new Simulation(track, 1);
            for (int i = 0; i < 100; i++) held.Step(new VehicleInput(0.3, 0, 0.1));
            Ok(held.Recorder.Frames.Count == 1, "replay: a held input is recorded once, not every tick");
            Ok(Replay.Run(track, 1, held.Recorder.Frames, 100).StateHash == held.StateHash, "replay: and replays identically");
            Ok(Bots.Run(track, 1, 55).StateHash != a1.StateHash, "determinism: a different drive gives a different hash");

            // ---- the report matches the schema the backend validates
            string json = report.ToJson();
            var rep = Json.Obj(Json.Parse(json), "report");
            Ok(Json.Str(Json.Get(rep, "schema", "r"), "schema") == "drivesim.run-report/1", "report: schema tag");
            Ok(Json.Num(Json.Get(rep, "score", "r"), "score") == Math.Floor(Json.Num(Json.Get(rep, "score", "r"), "score")), "report: score is a whole number (sim_run.score is an int)");
            Ok(report.Score >= 0 && report.Score <= 100, "report: score within 0-100");
            Ok(System.Text.RegularExpressions.Regex.IsMatch(Json.Str(Json.Get(rep, "state_hash", "r"), "hash"), "^[0-9a-f]{8}$"), "report: state hash format");
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "ds_run_report.json"), json);   // tests/sim-contracts.js can replay it

            Console.WriteLine(failed == 0
                ? "✔ SimCore OK – " + n + " assertions (json, rng parity with JS, track loader, vehicle vs catalog stopping distances, rules, scoring, determinism, replay)"
                : "✖ SimCore: " + failed + " of " + n + " assertions failed");
            Environment.Exit(failed == 0 ? 0 : 1);
        }

        static bool HasFault(Simulation s, string rule)
        {
            foreach (var f in s.Faults) if (f.RuleId == rule) return true;
            return false;
        }
    }
}
