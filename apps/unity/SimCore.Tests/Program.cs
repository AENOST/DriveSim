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
    public static partial class Program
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

        static void Main(string[] args)
        {
            string root = Repo;
            string trackPath = Path.Combine(root, "packages/sim-contracts/tracks/track.roundabout.yield.001.json");
            var track = TrackLoader.Parse(File.ReadAllText(trackPath));
            // Only the big town, for working on traffic (the full run takes minutes): dotnet SimCore.Tests.dll --only-helastan
            if (Array.IndexOf(args, "--only-helastan") >= 0)
            {
                HelaStan(root); Turning(root);
                Console.WriteLine(failed == 0 ? "✔ hela stan OK – " + n + " assertions" : "✖ hela stan: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only crashes: dotnet SimCore.Tests.dll --only-crash
            if (Array.IndexOf(args, "--only-crash") >= 0)
            {
                CrashTests(root);
                Console.WriteLine(failed == 0 ? "✔ crashes OK – " + n + " assertions" : "✖ crashes: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only how other road users turn, seconds: dotnet SimCore.Tests.dll --only-turning
            if (Array.IndexOf(args, "--only-turning") >= 0)
            {
                Turning(root);
                Console.WriteLine(failed == 0 ? "✔ turning OK – " + n + " assertions" : "✖ turning: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the first lessons' varied traffic and the people: dotnet SimCore.Tests.dll --only-lively
            if (Array.IndexOf(args, "--only-lively") >= 0)
            {
                LivelyLessons(root); CourseTests(root); PeopleRoundTheBlocks(root, "helastan", 1500); PeopleRoundTheBlocks(root, "storgatan", 200);
                Console.WriteLine(failed == 0 ? "✔ lively OK – " + n + " assertions" : "✖ lively: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the instructor's brake: dotnet SimCore.Tests.dll --only-instructor
            if (Array.IndexOf(args, "--only-instructor") >= 0)
            {
                InstructorBrakeTests(root);
                Console.WriteLine(failed == 0 ? "✔ instructor brake OK – " + n + " assertions" : "✖ instructor brake: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the instructor's brake for other vehicles: dotnet SimCore.Tests.dll --only-instructor-cars
            int cars = Array.IndexOf(args, "--only-instructor-cars"), carsPart = 0;
            if (cars >= 0)
            {
                if (cars + 1 < args.Length) int.TryParse(args[cars + 1], out carsPart);   // one part of it: 1 to 3
                InstructorCarBrakeTests(root, carsPart);
                Console.WriteLine(failed == 0 ? "✔ instructor brake for cars OK – " + n + " assertions" : "✖ instructor brake for cars: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the dashboard's engine: dotnet SimCore.Tests.dll --only-engine
            if (Array.IndexOf(args, "--only-engine") >= 0)
            {
                EngineTests();
                Console.WriteLine(failed == 0 ? "✔ engine OK – " + n + " assertions" : "✖ engine: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only reading the game's files, also on Android: dotnet SimCore.Tests.dll --only-files
            if (Array.IndexOf(args, "--only-files") >= 0)
            {
                GameFileTests(root);
                Console.WriteLine(failed == 0 ? "✔ files OK – " + n + " assertions" : "✖ files: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only how the car sounds: dotnet SimCore.Tests.dll --only-sound
            if (Array.IndexOf(args, "--only-sound") >= 0)
            {
                CarSoundTests();
                Console.WriteLine(failed == 0 ? "✔ car sound OK – " + n + " assertions" : "✖ car sound: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the instructor's steering: dotnet SimCore.Tests.dll --only-steering
            int only = Array.IndexOf(args, "--only-steering"), part = 0;
            if (only >= 0)
            {
                if (only + 1 < args.Length) int.TryParse(args[only + 1], out part);   // one part of it: --only-steering 3
                InstructorSteeringTests(root, part);
                Console.WriteLine(failed == 0 ? "✔ instructor steering OK – " + n + " assertions" : "✖ instructor steering: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the new route after a missed turn: dotnet SimCore.Tests.dll --only-reroute
            if (Array.IndexOf(args, "--only-reroute") >= 0)
            {
                int r = Array.IndexOf(args, "--only-reroute"), which = 0; if (r + 1 < args.Length) int.TryParse(args[r + 1], out which);
                RerouteTests(root, which);   // one part of it: --only-reroute 3 (1 on paper, 2-7 a drive each, 8 the rest)
                Console.WriteLine(failed == 0 ? "✔ new route OK – " + n + " assertions" : "✖ new route: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the learner's indicator: dotnet SimCore.Tests.dll --only-signals
            if (Array.IndexOf(args, "--only-signals") >= 0)
            {
                int w = Array.IndexOf(args, "--only-signals"), which = 0; if (w + 1 < args.Length) int.TryParse(args[w + 1], out which);
                SignallingTests(root, which);   // one part of it: --only-signals 2 (1-5 a kind of driver each, 6 the rest)
                Console.WriteLine(failed == 0 ? "✔ signalling OK – " + n + " assertions" : "✖ signalling: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the edge of the practice area: dotnet SimCore.Tests.dll --only-area
            int area = Array.IndexOf(args, "--only-area"), areaPart = 0;
            if (area >= 0)
            {
                if (area + 1 < args.Length) int.TryParse(args[area + 1], out areaPart);
                PracticeAreaTests(root, areaPart);
                Console.WriteLine(failed == 0 ? "✔ practice area OK – " + n + " assertions" : "✖ practice area: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the practice drives of the roadmap: dotnet SimCore.Tests.dll --only-drives
            if (Array.IndexOf(args, "--only-drives") >= 0)
            {
                ScenarioTests(root); if (Array.IndexOf(args, "--only-dark") < 0) ImpairedDriveTests(root); DarkDrive(root); if (Array.IndexOf(args, "--only-dark") < 0 && Array.IndexOf(args, "--no-fog") < 0) FogDrive(root);
                Console.WriteLine(failed == 0 ? "✔ drives OK – " + n + " assertions" : "✖ drives: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the danger drive with the hidden crossings: dotnet SimCore.Tests.dll --only-hidden
            if (Array.IndexOf(args, "--only-hidden") >= 0)
            {
                HiddenDrive(root);
                Console.WriteLine(failed == 0 ? "✔ hidden crossings OK – " + n + " assertions" : "✖ hidden crossings: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the danger drive with the children by the road: dotnet SimCore.Tests.dll --only-children
            if (Array.IndexOf(args, "--only-children") >= 0)
            {
                ChildrenDrive(root);
                Console.WriteLine(failed == 0 ? "✔ children by the road OK – " + n + " assertions" : "✖ children by the road: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the danger drive that mixes them: dotnet SimCore.Tests.dll --only-mixed
            if (Array.IndexOf(args, "--only-mixed") >= 0)
            {
                MixedDrive(root);
                Console.WriteLine(failed == 0 ? "✔ mixed dangers OK – " + n + " assertions" : "✖ mixed dangers: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the danger drive with the standing buses: dotnet SimCore.Tests.dll --only-bus
            if (Array.IndexOf(args, "--only-bus") >= 0)
            {
                BusTraffic(root); BusDrive(root);
                Console.WriteLine(failed == 0 ? "✔ standing buses OK – " + n + " assertions" : "✖ standing buses: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Only the themes after the course: dotnet SimCore.Tests.dll --only-themes
            if (Array.IndexOf(args, "--only-themes") >= 0)
            {
                ThemeLessons(root);
                Console.WriteLine(failed == 0 ? "✔ themes OK – " + n + " assertions" : "✖ themes: " + failed + " of " + n + " assertions failed");
                Environment.Exit(failed == 0 ? 0 : 1);
            }

            // Everything but the towns and the lively lessons, to run beside the three --only- parts at the same time.
            bool noTowns = Array.IndexOf(args, "--no-towns") >= 0;

            // Only the Storgatan grid (lights, give way, turning traffic): dotnet SimCore.Tests.dll --only-storgatan
            bool onlyStorgatan = Array.IndexOf(args, "--only-storgatan") >= 0;
            if (onlyStorgatan) goto storgatan;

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

            // ---- driving lesson (ADR-0014): the instructor, the route tally and the rule tally
            string lessonJson = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/lessons/lesson.roundabout.exit.001.json"));
            var lesson = LessonLoader.Parse(lessonJson, track);
            Ok(lesson.Steps.Count == 2 && lesson.Steps[0].Instruction == Instruction.RoundaboutExit, "lesson: loads its steps");

            LessonRun good = null;
            Bots.Careful(track, 1, onTick: s => { if (good == null) good = new LessonRun(lesson, s); good.Observe(); });
            Ok(good.Done && good.Passed, "lesson: the careful driver passes (score " + good.Score + ")");
            Ok(good.Score == 100 && good.RouteLost == 0 && good.RulesLost == 0, "lesson: and loses no points on either tally");
            var kinds = good.Events.ConvertAll(e => e.Kind);
            Ok(kinds[0] == LessonEventKind.Start && kinds[kinds.Count - 1] == LessonEventKind.Finished, "lesson: starts with a greeting and ends with a verdict");
            int said = good.Events.FindIndex(e => e.Kind == LessonEventKind.Instruction && e.StepId == "take_exit");
            int done = good.Events.FindIndex(e => e.Kind == LessonEventKind.StepDone && e.StepId == "take_exit");
            Ok(said >= 0 && done > said, "lesson: the exit is announced before it is taken");
            var ann = good.Events[said];
            Ok(ann.DistanceM % 10 == 0 && ann.DistanceM >= 30 && ann.DistanceM <= 50, "lesson: announced at a round distance near announce_m (" + ann.DistanceM + " m)");
            Ok(LessonText.Say(ann, "sv") == "Om " + ann.DistanceM + " meter, i rondellen, ta första avfarten.", "lesson: the Swedish wording reads like an instructor");
            Ok(LessonText.Say(new LessonEvent { Kind = LessonEventKind.Instruction, Instruction = Instruction.RoundaboutExit, Exit = 2 }, "en")
               == "At the roundabout, take the second exit.", "lesson: close by, the distance is dropped");

            LessonRun rash = null;
            Bots.Run(track, 1, 55, onTick: s => { if (rash == null) rash = new LessonRun(lesson, s); rash.Observe(); });
            var faults = rash.Events.FindAll(e => e.Kind == LessonEventKind.RuleFault);
            Ok(faults.Exists(e => e.RuleType == "max_speed") && faults.Exists(e => e.RuleType == "must_yield"), "lesson: speeding and failing to give way are both called out");
            Ok(faults.TrueForAll(e => e.RuleType == "collision" || (e.FactId != null && e.FactId.StartsWith("rf."))), "lesson: each call-out links back to its rule fact");
            Ok(rash.RouteLost > 0, "lesson: at 55 km/h the car cannot hold a 12 m ring - it understeers off the route, and the route tally pays too");

            // Too fast on the approach and no look to the left, but slows enough to take the ring: the rules are
            // broken, the route is not. The two tallies have to stay apart, or a wrong turn and a missed give-way
            // become the same kind of error.
            var rudeSim = new Simulation(track, 1); var rf = new Bots.Follower(Bots.RoundaboutPath(track), 8);
            var rude = new LessonRun(lesson, rudeSim); rude.Observe();
            while (!rude.Done && rudeSim.Tick < 5000)
            {
                var c = Bots.Speed(rudeSim.Ego.Speed, (rudeSim.Ego.Pos.X < -24 ? 58 : 24) / 3.6);
                rudeSim.Step(new VehicleInput(c.Throttle, c.Brake, rf.Steer(rudeSim)));
                rude.Observe();
            }
            Ok(rude.Events.Exists(e => e.Kind == LessonEventKind.RuleFault), "lesson: the rude driver is called out (" + rude.RulesLost + " rule points)");
            Ok(rude.RulesLost > 0 && rude.RouteLost == 0, "lesson: the rule tally pays for it, the route tally does not - the route was right");
            Ok(rash.CriticalFault && !rash.Passed, "lesson: a critical fault fails the lesson whatever the score");
            var speedCall = faults.Find(e => e.RuleType == "max_speed");
            Ok(LessonText.Spoken(speedCall, "sv") == "För fort. Här gäller 50 km/h." && LessonText.Say(speedCall, "sv") == "För fort. Här gäller 50 km/h. −" + speedCall.Points + " poäng.", "lesson: the speeding call-out names the limit, and on screen what it cost");

            // Miss the exit: go round the ring past it. The route tally pays; the next step is still judged.
            var ring = track.Lanes["ring"];
            var lost = new List<Vec2>(track.Lanes["approach"].Points);
            for (int deg = 195; deg <= 450; deg += 15) lost.Add(ring.PointAt(deg * Math.PI / 180.0 * ring.Radius));
            var wrongSim = new Simulation(track, 1); var wf = new Bots.Follower(lost, 8);
            var wrong = new LessonRun(lesson, wrongSim); wrong.Observe();
            while (!wrong.Done && wrongSim.Tick < 5000)
            {
                var c = Bots.Speed(wrongSim.Ego.Speed, 20 / 3.6);
                wrongSim.Step(new VehicleInput(c.Throttle, c.Brake, wf.Steer(wrongSim)));
                wrong.Observe();
            }
            var miss = wrong.Events.Find(e => e.Kind == LessonEventKind.StepMissed);
            Ok(miss.StepId == "take_exit" && !miss.TimedOut, "lesson: driving past the exit is a wrong turn, not a timeout");
            Ok(wrong.RouteLost >= lesson.MissedStepPoints && !wrong.Passed, "lesson: a missed exit costs route points and the lesson");
            Ok(LessonText.Say(miss, "sv") == "Det där var fel väg.", "lesson: and the instructor says so");

            LessonRun again = null;
            Bots.Careful(track, 1, onTick: s => { if (again == null) again = new LessonRun(lesson, s); again.Observe(); });
            bool sameLesson = again.Events.Count == good.Events.Count;
            for (int i = 0; sameLesson && i < good.Events.Count; i++)
                sameLesson = again.Events[i].Kind == good.Events[i].Kind && again.Events[i].T == good.Events[i].T && again.Events[i].StepId == good.Events[i].StepId;
            Ok(sameLesson, "lesson: the same drive gives the same lesson, word for word");

            // ---- road network and route planner: the instructor picks the route, the map decides what is legal
            Ok(track.Network != null && track.Network.Junctions.Count == 1, "network: the first track has its roundabout as a junction");
            var planned = RoutePlanner.Plan(track, 7, new PlanOptions { StopAtFinish = false });   // the hand-written lesson ends with finish
            Ok(planned != null && planned.Steps.Count == lesson.Steps.Count, "planner: on a one-exit roundabout it plans the hand-written lesson");
            for (int i = 0; planned != null && i < planned.Steps.Count; i++)
                Ok(planned.Steps[i].Instruction == lesson.Steps[i].Instruction && planned.Steps[i].Exit == lesson.Steps[i].Exit
                   && planned.Steps[i].TargetZone == lesson.Steps[i].TargetZone
                   && string.Join(",", planned.Steps[i].FailZones) == string.Join(",", lesson.Steps[i].FailZones)
                   && planned.Steps[i].AnnounceZone == lesson.Steps[i].AnnounceZone,
                   "planner: step " + (i + 1) + " matches the hand-written one");

            var three = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.roundabout.threeexits.001.json")));
            Ok(three.Network.MovesFrom("west_in").Count == 3, "network: the three-exit roundabout offers three moves from the approach");
            var exitsSeen = new HashSet<int>();
            for (uint sd = 1; sd <= 40; sd++) exitsSeen.Add(RoutePlanner.Plan(three, sd).Steps[0].Exit);
            Ok(exitsSeen.Count == 3, "planner: over forty seeds the instructor asks for every exit");
            var p1 = RoutePlanner.Plan(three, 11); var p2 = RoutePlanner.Plan(three, 11);
            Ok(p1.Steps[0].Exit == p2.Steps[0].Exit && p1.Steps[1].TargetZone == p2.Steps[1].TargetZone, "planner: the same seed plans the same lesson");
            uint seed2 = 1; while (RoutePlanner.Plan(three, seed2).Steps[0].Exit != 2) seed2++;
            var ask2 = RoutePlanner.Plan(three, seed2);
            var fz = new HashSet<string>(ask2.Steps[0].FailZones);
            Ok(fz.SetEquals(new[] { "exit_s", "exit_n", "ring_full_circle" }), "planner: asked for exit 2, the other exits and going all the way round are wrong");
            Ok(ask2.Steps[1].Instruction == Instruction.StopHere && ask2.Steps[1].TargetZone == "fin_e", "planner: and the lesson ends with a stop on the road that exit leads to");
            Ok(LessonText.VoiceProblems(three, ask2).Count == 0, "planner: a planned lesson only asks for lines that have clips");

            string[] exitLanes = { null, "exit_south", "exit_east", "exit_north" };
            for (int ex = 1; ex <= 3; ex++)
            {
                var noStop = new PlanOptions { StopAtFinish = false };   // this is about the exit; the stop is tested on its own
                uint sd = 1; while (RoutePlanner.Plan(three, sd, noStop).Steps[0].Exit != ex) sd++;
                var plan = RoutePlanner.Plan(three, sd, noStop);
                LessonRun run = null;
                Bots.Careful(three, 1, onTick: s => { if (run == null) run = new LessonRun(plan, s); run.Observe(); }, path: Bots.ExitPath(three, ex, exitLanes[ex]), ringKmh: 20);   // under the circulating car's 21.6, or three quarters of a lap ends in its boot
                Ok(run.Passed && run.RouteLost == 0, "planned lesson: taking exit " + ex + " when asked passes (score " + run.Score + ")");
            }
            {
                uint sd = 1; while (RoutePlanner.Plan(three, sd).Steps[0].Exit != 2) sd++;
                var plan = RoutePlanner.Plan(three, sd);
                LessonRun run = null;
                Bots.Careful(three, 1, onTick: s => { if (run == null) run = new LessonRun(plan, s); run.Observe(); }, path: Bots.ExitPath(three, 1, "exit_south"), ringKmh: 20);
                var m = run.Events.Find(e => e.Kind == LessonEventKind.StepMissed);
                Ok(m.StepId == plan.Steps[0].Id && !m.TimedOut, "planned lesson: asked for exit 2, taking exit 1 is a wrong turn");
                Ok(m.NoWayBack && m.Points == 0 && run.RulesLost == 0 && !run.Passed, "planned lesson: it costs no points, but with no way back there the lesson is not passed");
            }
            {
                // Drives past the finish zone of the track on the way to exit 2... no: the end zone must not stop a lesson.
                uint sd = 1; while (RoutePlanner.Plan(three, sd).Steps[0].Exit != 3) sd++;
                var plan = RoutePlanner.Plan(three, sd);
                var sim3 = new Simulation(three, 1); var run = new LessonRun(plan, sim3);
                Ok(!sim3.StopAtEndZone, "lesson: the instructor, not the track's end zone, decides when the drive is over");
            }

            // ---- the first block of the town: every route the instructor can plan must be drivable and passable
            var town = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json")));
            Ok(town.Network.Junctions.Count == 4, "town: three junctions and a roundabout");
            Ok(town.Signs.FindAll(g => g.Type != "c31").TrueForAll(g => g.FactId.StartsWith("rf.") && g.HasLine) && town.Signs.FindAll(g => g.Type != "c31").Count == 2, "town: two priority signs, each citing its rule fact and with its line on the road");
            var lim40 = town.Signs.Find(g => g.Id == "c31_40_b_east"); var lim50 = town.Signs.Find(g => g.Id == "c31_50_c_east");
            Ok(lim40 != null && lim40.Kmh == 40 && lim50 != null && lim50.Kmh == 50, "town: speed-limit signs show the limit their rule enforces (40, 50)");
            Ok(town.Signs.FindAll(g => g.Type == "c31").TrueForAll(g => g.FactId == "rf.trafikregler.vagmarken.c31-hastighetsbegransning"), "town: speed-limit signs cite the C31 fact");
            var longOpt = new PlanOptions { MinJunctions = 3 };
            int full = 0;
            for (uint sd = 1; sd <= 20; sd++) if (RoutePlanner.Plan(town, sd, longOpt).Steps.Count >= 4) full++;
            Ok(full == 20, "town: asked for three decisions, the planner finds them for every seed (" + full + "/20)");

            var finishes = new HashSet<string>(); int drives = 0, passes = 0; var failedSeeds = new List<string>();
            int past40 = 0, told40 = 0, told40AtSign = 0, past50 = 0, told50 = 0, repeats = 0;
            for (uint sd = 1; sd <= 60; sd++)
            {
                var plan = RoutePlanner.Plan(town, sd, sd % 2 == 0 ? longOpt : null);
                var tsim = new Simulation(town, 1); var trun = new LessonRun(plan, tsim); trun.Observe();
                double maxX = -1e9; var limitAtX = new List<KeyValuePair<double, double>>();
                Bots.Polite(tsim, Bots.TownPath(plan), s =>
                {
                    if (trun.Done) return;
                    int before = trun.Events.Count; trun.Observe();
                    for (int k = before; k < trun.Events.Count; k++)
                        if (trun.Events[k].Kind == LessonEventKind.SpeedLimit) limitAtX.Add(new KeyValuePair<double, double>(trun.Events[k].Kmh, s.Ego.Pos.X));
                    if (Math.Abs(s.Ego.Pos.Y) < 4) maxX = Math.Max(maxX, s.Ego.Pos.X);
                }, 9000, plan.Steps[plan.Steps.Count - 1].TargetZone);
                if (maxX > 102) { past40++; var e40 = limitAtX.Find(x => x.Key == 40); if (e40.Key == 40) { told40++; if (e40.Value >= 100 && e40.Value <= 103) told40AtSign++; } }
                if (maxX > 192) { past50++; if (limitAtX.Exists(x => x.Key == 50)) told50++; }
                for (int k = 1; k < limitAtX.Count; k++) if (limitAtX[k].Key == limitAtX[k - 1].Key) repeats++;
                drives++;
                if (trun.Passed && trun.RouteLost == 0 && trun.RulesLost == 0) { passes++; finishes.Add(plan.Steps[plan.Steps.Count - 1].TargetZone); }
                else failedSeeds.Add(sd + ":" + string.Join(">", plan.Steps.ConvertAll(x => x.TargetZone)) + " score " + trun.Score
                    + " [" + string.Join(",", trun.Events.FindAll(e => e.Kind == LessonEventKind.RuleFault || e.Kind == LessonEventKind.StepMissed).ConvertAll(e => e.Kind + ":" + (e.RuleId ?? e.StepId))) + "]");
            }
            Ok(passes == drives, "town: a polite driver passes every planned lesson (" + passes + "/" + drives + ") " + string.Join(" | ", failedSeeds));
            Ok(finishes.Count == 9, "town: and between them the lessons end at every one of the nine finishes (" + finishes.Count + ")");
            Ok(past40 > 0 && told40 == past40, "limits: every lesson that drives past the 40 sign hears the limit (" + told40 + "/" + past40 + ")");
            Ok(told40AtSign == told40, "limits: and hears it as it passes the sign - not earlier, inside junction B (" + told40AtSign + "/" + told40 + ")");
            Ok(past50 > 0 && told50 == past50, "limits: back to 50 after junction C is announced too (" + told50 + "/" + past50 + ")");
            Ok(repeats == 0, "limits: the same limit is never announced twice in a row");
            {
                var e = new LessonEvent { Kind = LessonEventKind.SpeedLimit, Kmh = 40 };
                Ok(LessonText.Say(e, "sv") == "Här gäller 40 km/h." && LessonText.Key(e) == "limit-40", "limits: the instructor says 'Här gäller 40 km/h.' from clip limit-40");
                Ok(LessonText.Priority(new LessonEvent { Kind = LessonEventKind.Instruction }) > LessonText.Priority(new LessonEvent { Kind = LessonEventKind.StepDone })
                   && LessonText.Priority(new LessonEvent { Kind = LessonEventKind.Instruction }) > LessonText.Priority(new LessonEvent { Kind = LessonEventKind.SpeedLimit })
                   && LessonText.Priority(new LessonEvent { Kind = LessonEventKind.Finished }) == LessonText.Priority(new LessonEvent { Kind = LessonEventKind.Instruction }),
                   "voice: a direction outranks 'Bra.' and a limit, so it is never queued behind them");
                Ok(LessonText.Channel(new LessonEvent { Kind = LessonEventKind.Instruction }) == LineChannel.Direction
                   && LessonText.Channel(new LessonEvent { Kind = LessonEventKind.StepDone }) == LineChannel.Remark
                   && LessonText.Channel(new LessonEvent { Kind = LessonEventKind.RuleFault }) == LineChannel.Remark
                   && LessonText.Channel(new LessonEvent { Kind = LessonEventKind.SpeedLimit }) == LineChannel.Remark
                   && LessonText.Channel(new LessonEvent { Kind = LessonEventKind.Finished }) == LineChannel.Direction,
                   "screen: directions and remarks go to separate places, so a remark never covers a direction");
                Ok(LessonText.Tone(new LessonEvent { Kind = LessonEventKind.StepDone }) == LineTone.Good
                   && LessonText.Tone(new LessonEvent { Kind = LessonEventKind.RuleFault }) == LineTone.Bad
                   && LessonText.Tone(new LessonEvent { Kind = LessonEventKind.StepMissed }) == LineTone.Bad
                   && LessonText.Tone(new LessonEvent { Kind = LessonEventKind.SpeedLimit }) == LineTone.Info,
                   "screen: remarks are coloured good, bad or information");
                Ok(LessonText.Phrases("sv").ContainsKey("limit-120") && LessonText.Phrases("en")["limit-30"] == "The speed limit here is 30 km/h.", "limits: every spoken limit has a line in both languages");
                // A driver who keeps 50 past the 40 sign is faulted, citing the sign's fact.
                var fast = new Simulation(town, 1);
                fast.Ego.Pos = new Vec2(90, 0); fast.Ego.Heading = 0; fast.Ego.Speed = 50 / 3.6;
                for (int k = 0; k < 200 && !fast.Done; k++) fast.Step(Bots.Speed(fast.Ego.Speed, 50 / 3.6));
                Ok(fast.Faults.Exists(f => f.RuleId == "speed_e2" && f.FactId == "rf.trafikregler.vagmarken.c31-hastighetsbegransning"), "limits: 50 past the 40 sign is a speeding fault citing C31");
            }
            {
                string townJson = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json"));
                foreach (var mut in new[] {
                    new KeyValuePair<string, string>("\"rule\": \"speed_e2\"", "\"rule\": \"yield_a_right\""),
                    new KeyValuePair<string, string>("\"rule\": \"speed_e2\"", "\"rule\": \"nope\""),
                    new KeyValuePair<string, string>("\"rule\": \"speed_e2\",", "") })
                {
                    bool threw = false;
                    try { TrackLoader.Parse(townJson.Replace(mut.Key, mut.Value)); } catch (TrackFormatException) { threw = true; }
                    Ok(threw, "limits: loader rejects a c31 sign with rule " + (mut.Value == "" ? "missing" : mut.Value));
                }
            }

            // The spoken distance is to the junction, not to the zone past it.
            {
                var plan = RoutePlanner.Plan(town, 3, longOpt);
                var tsim = new Simulation(town, 1); var trun = new LessonRun(plan, tsim); trun.Observe();
                Bots.Polite(tsim, Bots.TownPath(plan), s => trun.Observe());
                var first = trun.Events.Find(e => e.Kind == LessonEventKind.Instruction);
                Ok(first.DistanceM >= 50 && first.DistanceM <= 60, "town: the first direction is given about 60 m before the junction (" + first.DistanceM + " m)");
                Ok(LessonText.VoiceProblems(town, plan).Count == 0, "town: planned lessons only ask for lines with clips");
            }

            // Högerregeln: straight on in front of the car from the right is a critical fault...
            {
                var plan = RoutePlanner.Plan(town, 1, longOpt);
                var tsim = new Simulation(town, 1); var trun = new LessonRun(plan, tsim); trun.Observe();
                var f = new Bots.Follower(Bots.TownPath(plan).Points, 6);
                while (!trun.Done && tsim.Tick < 9000)
                {
                    var c = Bots.Speed(tsim.Ego.Speed, (tsim.Ego.Pos.X < -60 ? 40 : 20) / 3.6);
                    tsim.Step(new VehicleInput(c.Throttle, c.Brake, f.Steer(tsim))); trun.Observe();
                }
                var hf = trun.Events.Find(e => e.Kind == LessonEventKind.RuleFault && e.RuleId == "yield_a_right");
                Ok(hf.FactId == "rf.trafikregler.foretrade.hogerregel", "town: driving across in front of the car from the right is a högerregel fault");
                Ok(!trun.Passed, "town: and fails the lesson");
            }
            // ...but turning right, away from its path, is not: the rule must not fire on a move that does not cross it.
            {
                var noStop = new PlanOptions { StopAtFinish = false };   // about högerregeln, not the stop
                uint sd = 1; while (RoutePlanner.Plan(town, sd, noStop).Steps[0].TargetZone != "a_right") sd++;
                var plan = RoutePlanner.Plan(town, sd, noStop);
                var tsim = new Simulation(town, 1);
                // Wait, standing, for the second green at the first crossing: the lead car is long gone by then.
                // (Not a Tick jump: careful NPCs carry state and must live through the wait.)
                while (tsim.Time < 44.0) tsim.Step(new VehicleInput(0, 1, 0));
                var trun = new LessonRun(plan, tsim); trun.Observe();
                var path = Bots.TownPath(plan); var f = new Bots.Follower(path.Points, 6);
                while (!trun.Done && tsim.Tick < 9000)
                {
                    double tk = path.Kmh[f.Progress];
                    var c = Bots.Speed(tsim.Ego.Speed, (tsim.Ego.Pos.X < -110 ? 40 : Math.Min(tk, 15)) / 3.6);
                    tsim.Step(new VehicleInput(c.Throttle, c.Brake, f.Steer(tsim))); trun.Observe();
                }
                Ok(!trun.Events.Exists(e => e.RuleId == "yield_a_right"), "town: turning right away from the car's path is not a högerregel fault");
                Ok(trun.Passed, "town: and that lesson passes (score " + trun.Score + ") " + string.Join(",", tsim.Faults.ConvertAll(x => x.RuleId + "@" + x.T.ToString("0.0"))));
            }

            // Väjningsplikt (B1) at junction B: the car comes from the LEFT, where högerregeln would not make you wait.
            // That difference is the lesson, so it is tested directly: put the ego just short of B as that car arrives.
            {
                var sim = new Simulation(town, 1);
                var bNpc = town.Npcs.Find(n => n.Id == "npc_b_from_left");
                double arrives = bNpc.SpawnT + (80 - 0) / (bNpc.SpeedKmh / 3.6);           // reaches y = 0
                sim.Tick = (int)Math.Round((arrives - 1.9) / Simulation.Dt);
                sim.Ego = new VehicleState { Pos = new Vec2(70, 0), Heading = 0, Speed = 8 };
                for (int i = 0; i < 300 && !sim.Done; i++) sim.Step(new VehicleInput(0.3, 0, 0));
                var bf = sim.Faults.Find(x => x.RuleId == "yield_b_sign");
                Ok(bf.FactId == "rf.trafikregler.vagmarken.b1-vajningsplikt", "signs: at the B1 sign, driving on in front of a car from the left is a väjningsplikt fault");
            }
            // Stopplikt at C: rolling through is a fault even with nobody coming; a full stop first is not.
            {
                var sim = new Simulation(town, 1);
                sim.Ego = new VehicleState { Pos = new Vec2(150, 0), Heading = 0, Speed = 7 };
                for (int i = 0; i < 400 && !sim.Done; i++) sim.Step(Bots.Speed(sim.Ego.Speed, 25 / 3.6));
                Ok(sim.Faults.Exists(x => x.RuleId == "stop_c" && x.FactId == "rf.trafikregler.foretrade.stopplikt"), "signs: rolling through the stop line is a stopplikt fault");
                var calm = new Simulation(town, 1);
                calm.Ego = new VehicleState { Pos = new Vec2(150, 0), Heading = 0, Speed = 7 };
                bool haltedAtLine = false;
                for (int i = 0; i < 1200 && !calm.Done; i++)
                {
                    bool inStop = town.Zones["c_stop"].Contains(calm.Ego.Pos);
                    if (inStop && calm.Ego.Speed <= Simulation.StopSpeed) haltedAtLine = true;
                    calm.Step(inStop && !haltedAtLine ? new VehicleInput(0, 0.7, 0) : Bots.Speed(calm.Ego.Speed, (haltedAtLine ? 20 : 12) / 3.6));
                }
                Ok(haltedAtLine && !calm.Faults.Exists(x => x.RuleId == "stop_c"), "signs: a full stop inside the zone, then on, is not a fault");
                var ev = new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = "must_stop" };
                Ok(LessonText.Say(ev, "sv") == "Du har stopplikt här. Stanna helt vid linjen.", "signs: the instructor names the stop sign");
            }

            string threeJson = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.roundabout.threeexits.001.json"));
            foreach (var (mut, why) in new (Func<string, string>, string)[] {
                (j => j.Replace("\"lane\": \"exit_south\"", "\"lane\": \"nowhere\""), "a road on a lane that does not exist"),
                (j => j.Replace("\"to\": \"north_out\"", "\"to\": \"nowhere\""), "a move to a road that does not exist"),
                (j => j.Replace("\"zone\": \"exit_n\"", "\"zone\": \"nowhere\""), "a move proven by a zone that does not exist"),
                (j => j.Replace("\"exit\": 3", "\"exit\": 2"), "two moves announced the same way"),
                (j => j.Replace("\"kind\": \"roundabout\"", "\"kind\": \"junction\""), "numbered exits on a plain junction"),
                (j => j.Replace("\"start_road\": \"west_in\"", "\"start_road\": \"nowhere\""), "a start road that does not exist") })
            {
                bool threw = false;
                try { TrackLoader.Parse(mut(threeJson)); } catch (TrackFormatException) { threw = true; }
                Ok(threw, "network loader rejects " + why);
            }

            // ---- the voice: a closed set of recorded lines, kept in step with the code
            var phraseFile = Path.Combine(root, "packages/sim-contracts/voice/phrases.json");
            var sb = new System.Text.StringBuilder();
            sb.Append("{\n  \"schema\": \"drivesim.voice/1\",\n  \"note\": \"Generated by SimCore.Tests --write-voice from LessonText.Phrases and the lesson intros in course.json. One clip per key: apps/unity/Assets/DriveSim/Voice/Resources/voice/<lang>/<key>.mp3, made by scripts/generate-voice.js.\",\n  \"languages\": {");
            string[] langs = { "sv", "en" };
            var intros = Course.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/course/course.json")), ScenarioList.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/scenarios/scenarios.json"))));
            for (int li = 0; li < langs.Length; li++)
            {
                sb.Append(li == 0 ? "\n" : ",\n").Append("    \"").Append(langs[li]).Append("\": {");
                bool first = true;
                var lines = LessonText.Phrases(langs[li]);
                foreach (var kv in intros.IntroPhrases(langs[li])) lines.Add(kv.Key, kv.Value);
                foreach (var kv in lines)
                {
                    sb.Append(first ? "\n" : ",\n").Append("      ").Append(Json.Write(kv.Key)).Append(": ").Append(Json.Write(kv.Value));
                    first = false;
                }
                sb.Append("\n    }");
            }
            sb.Append("\n  }\n}\n");
            string phrasesNow = sb.ToString();
            if (Array.IndexOf(args, "--write-voice") >= 0) { Directory.CreateDirectory(Path.GetDirectoryName(phraseFile)); File.WriteAllText(phraseFile, phrasesNow); }
            Ok(File.Exists(phraseFile) && File.ReadAllText(phraseFile) == phrasesNow,
               "voice: packages/sim-contracts/voice/phrases.json matches LessonText and course.json (rerun SimCore.Tests with --write-voice)");
            var svPhrases = LessonText.Phrases("sv");
            Ok(svPhrases.Count == LessonText.Phrases("en").Count, "voice: Swedish and English have the same set of lines");
            Ok(svPhrases["ins-roundabout_exit-1-d40"] == "Om 40 meter, i rondellen, ta första avfarten.", "voice: keys name the line they hold");
            foreach (var kv in svPhrases) Ok(!System.Text.RegularExpressions.Regex.IsMatch(kv.Value, "poäng"), "voice: the score is shown, never spoken (" + kv.Key + ")");
            var heard = new List<LessonRun> { good, rash, wrong, rude };
            foreach (var run in heard)
                foreach (var e in run.Events)
                    Ok(svPhrases.ContainsKey(LessonText.Key(e)), "voice: every line a lesson actually said has a clip (" + LessonText.Key(e) + ")");
            foreach (var tf in Directory.GetFiles(Path.Combine(root, "packages/sim-contracts/tracks"), "*.json"))
            {
                var tr = TrackLoader.Parse(File.ReadAllText(tf));
                Ok(LessonText.VoiceProblems(tr, null).Count == 0, "voice: " + Path.GetFileName(tf) + " only uses spoken speed limits");
                foreach (var lf in Directory.GetFiles(Path.Combine(root, "packages/sim-contracts/lessons"), "*.json"))
                {
                    string lj = File.ReadAllText(lf);
                    if (!lj.Contains("\"" + tr.Id + "\"")) continue;
                    var problems = LessonText.VoiceProblems(tr, LessonLoader.Parse(lj, tr));
                    Ok(problems.Count == 0, "voice: " + Path.GetFileName(lf) + " asks only for lines that exist " + string.Join("; ", problems));
                }
            }

            foreach (var (mut, why) in new (Func<string, string>, string)[] {
                (j => j.Replace("\"exit_zone\"", "\"nowhere\""), "a step on a zone the map does not have"),
                (j => j.Replace("track.roundabout.yield.001", "track.other.001"), "a lesson for a different track"),
                (j => j.Replace("\"finish\",\n      \"announce_m\"", "\"follow_road\",\n      \"announce_m\""), "a lesson that never finishes"),
                (j => j.Replace("roundabout_exit", "teleport"), "an unknown instruction"),
                (j => j.Replace("\"exit\": 1", "\"exit\": 0"), "exit number 0"),
                (j => j.Replace("\"min_score\": 75", "\"min_score\": 101"), "a pass mark over 100") })
            {
                bool threw = false;
                try { LessonLoader.Parse(mut(lessonJson), track); } catch (LessonFormatException) { threw = true; }
                Ok(threw, "lesson loader rejects " + why);
            }

            // ---- "stanna vid vägkanten": the planned lesson ends with a full stop inside the finish zone
            {
                var plan = RoutePlanner.Plan(town, 5);
                var last = plan.Steps[plan.Steps.Count - 1];
                Ok(last.Instruction == Instruction.StopHere, "stop: a planned lesson ends with stop_here");
                // A driver who stops in the zone passes...
                var a = new Simulation(town, 1); var ra = new LessonRun(plan, a); ra.Observe();
                Bots.Polite(a, Bots.TownPath(plan), s => { if (!ra.Done) ra.Observe(); }, 9000, last.TargetZone);
                Ok(ra.Passed && ra.Events.Exists(e => e.Kind == LessonEventKind.StepDone && e.StepId == last.Id), "stop: stopping inside the finish zone completes the lesson (score " + ra.Score + ")");
                var stopSaid = ra.Events.Find(e => e.Kind == LessonEventKind.Instruction && e.Instruction == Instruction.StopHere);
                Ok(LessonText.Say(stopSaid, "sv").EndsWith("stanna vid vägkanten.") || LessonText.Say(stopSaid, "sv") == "Stanna vid vägkanten.", "stop: the instructor says 'stanna vid vägkanten' (" + LessonText.Say(stopSaid, "sv") + ")");
                // ...one who rolls through it does not, and is told why.
                var b = new Simulation(town, 1); var rb = new LessonRun(plan, b); rb.Observe();
                Bots.Polite(b, Bots.TownPath(plan), s => { if (!rb.Done) rb.Observe(); });
                var stopMiss = rb.Events.Find(e => e.Kind == LessonEventKind.StepMissed && e.StepId == last.Id);
                Ok(stopMiss.NotStopped && !rb.Passed && rb.RouteLost == plan.MissedStepPoints, "stop: rolling through the finish zone is a stopMiss, not a pass");
                Ok(LessonText.Say(stopMiss, "sv") == "Du stannade inte där jag sa." && LessonText.Key(stopMiss) == "missed-no_stop", "stop: and the instructor says 'Du stannade inte där jag sa.'");
                // Slowing to a crawl is not a stop.
                var c = new Simulation(town, 1); var rc = new LessonRun(plan, c); rc.Observe();
                Bots.Polite(c, Bots.TownPath(plan), s => { if (!rc.Done) rc.Observe(); }, 9000, null);
                Ok(!rc.Events.Exists(e => e.Kind == LessonEventKind.StepDone && e.StepId == last.Id), "stop: driving through at speed never counts as stopped");
                {
                    string lj = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/lessons/lesson.roundabout.exit.001.json"));
                    bool threw = false;
                    try { LessonLoader.Parse(lj.Replace("\"instruction\": \"roundabout_exit\"", "\"instruction\": \"stop_here\""), track); } catch (LessonFormatException) { threw = true; }
                    Ok(threw, "stop: loader rejects stop_here anywhere but the last step");
                }
                string lj2 = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/lessons/lesson.roundabout.exit.001.json"));
                bool ok2 = true;
                try { LessonLoader.Parse(lj2.Replace("\"instruction\": \"finish\"", "\"instruction\": \"stop_here\""), track); } catch (LessonFormatException) { ok2 = false; }
                Ok(ok2, "stop: loader accepts stop_here as the last step");
            }

            // ---- pedestrian crossings (TrF 3 kap. 61 §): give way to people on the crossing or about to step onto it
            {
                Ok(town.Crossings.Count >= 2 && town.Pedestrians.FindAll(q => q.Id.StartsWith("ped_")).Count >= 5 && town.Pedestrians.FindAll(q => q.Id.StartsWith("walk_")).Count >= 3,
                   "crossings: the town has two zebras, several people using them and people strolling on the pavements");
                var ped = town.Pedestrians.Find(q => q.Id == "ped_mid");
                Ok(!Simulation.PedestrianAt(ped, 5.9).Active, "crossings: nobody walks before their start time");
                var midWalk = Simulation.PedestrianAt(ped, ped.SpawnT + ped.WalkS / 2);
                Ok(midWalk.Active && Math.Abs(midWalk.Pos.Y) < 0.01 && Math.Abs(midWalk.Pos.X + 45) < 1e-9, "crossings: half way through the walk they are in the middle of the road");
                var waiting = Simulation.PedestrianAt(ped, ped.SpawnT + ped.WalkS + 2);
                Ok(!waiting.Active && Math.Abs(waiting.Pos.Y - 6) < 1e-9, "crossings: then they wait at the far kerb, off the road");
                var back = Simulation.PedestrianAt(ped, ped.SpawnT + ped.PeriodS + 1);
                Ok(back.Active && back.Pos.Y < 6 && back.Pos.Y > 4, "crossings: and next time they walk back the other way");

                // A driver who keeps going while someone is crossing: faulted, citing the crossing fact, as critical.
                Func<bool, Simulation> approach = polite =>
                {
                    var sm = new Simulation(town, 1);
                    sm.Tick = (int)Math.Round((ped.SpawnT + 3.0) / Simulation.Dt);
                    sm.Ego.Pos = new Vec2(-62, 0); sm.Ego.Heading = 0; sm.Ego.Speed = 30 / 3.6;
                    var rp = new Bots.RoutePath().To(new Vec2(-62, 0), 30).To(new Vec2(-20, 0), 30);
                    if (polite) Bots.Polite(sm, rp, null, sm.Tick + 1500);
                    else for (int k = 0; k < 300 && !sm.Done; k++) sm.Step(Bots.Speed(sm.Ego.Speed, 30 / 3.6));
                    return sm;
                };
                var rudeX = approach(false);
                var pf = rudeX.Faults.Find(x => x.RuleId == "yield_ped_mid");
                Ok(pf.RuleId == "yield_ped_mid" && pf.FactId == "rf.trafikregler.overgangsstalle.obevakat" && pf.Severity == Severity.Critical,
                   "crossings: driving onto the crossing while someone is on it is a critical fault citing TrF 3:61");
                var kindX = approach(true);
                Ok(!kindX.Faults.Exists(x => x.RuleId == "yield_ped_mid") && kindX.Collisions == 0 && kindX.Ego.Pos.X > -40,
                   "crossings: a driver who waits for the pedestrian has no fault, no collision, and does get across");
                {
                    // Hitting someone ends the lesson on the spot, not passed (Kirill, 2026-12-10).
                    var hplan = RoutePlanner.Plan(town, 3);
                    var hs = new Simulation(town, 1);
                    var hr = new LessonRun(hplan, hs); hr.Observe();
                    hs.Tick = (int)Math.Round((ped.SpawnT + 3.0) / Simulation.Dt);
                    hs.Ego.Pos = new Vec2(-62, 0); hs.Ego.Heading = 0; hs.Ego.Speed = 30 / 3.6;
                    for (int k = 0; k < 400 && !hr.Done; k++) { hs.Step(Bots.Speed(hs.Ego.Speed, 30 / 3.6)); hr.Observe(); }
                    var fin = hr.Events.Find(x => x.Kind == LessonEventKind.Finished);
                    Ok(hs.Faults.Exists(x => x.RuleId == Simulation.HitPedestrian), "crossings: driving through a person is a hit, not just a yield fault");
                    Ok(hr.Done && !hr.Passed && fin.HitPedestrian && hs.Ego.Pos.X < -30, "crossings: and the lesson ends right there, not passed");
                    Ok(LessonText.Say(fin, "sv").StartsWith("Du körde på en gående. Lektionen avbryts och är inte godkänd.") && LessonText.Key(fin) == "finish-hit_pedestrian",
                       "crossings: the instructor says the lesson stops and why");
                }
                var e = new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = "must_yield_pedestrian" };
                Ok(LessonText.Say(e, "sv") == "Du måste släppa fram gående vid övergångsstället." && LessonText.Key(e) == "fault-must_yield_pedestrian",
                   "crossings: the instructor says why");

                string tj = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json"));
                foreach (var mut in new[] {
                    new KeyValuePair<string, string>("\"walk_zone\": \"xw_mid_walk\"", "\"walk_zone\": \"nowhere\""),
                    new KeyValuePair<string, string>("\"period_s\": 30", "\"period_s\": 5"),
                    new KeyValuePair<string, string>("\"width\": 4", "\"width\": 12"),
                    new KeyValuePair<string, string>("\"speed_kmh\": 4.5", "\"speed_kmh\": 40") })
                {
                    bool threw = false;
                    try { TrackLoader.Parse(tj.Replace(mut.Key, mut.Value)); } catch (TrackFormatException) { threw = true; }
                    Ok(threw, "crossings: loader rejects " + mut.Value);
                }
            }

            // ---- traffic signals (VMF 3 kap. 5-6 §§)
            {
                var sig = town.Signals.Find(x => x.Id == "sig_w");
                Ok(sig != null && sig.At(0) == SignalLight.Red && sig.At(12.5) == SignalLight.RedYellow && sig.At(14) == SignalLight.Green
                   && sig.At(28) == SignalLight.Yellow && sig.At(30.6) == SignalLight.Red,
                   "signals: the cycle runs red, red+yellow, green, yellow, red, as the law orders it");
                Func<double, double, double, Simulation> drive = (startT, frontToLine, kmh) =>
                {
                    var sm = new Simulation(town, 1);
                    sm.Tick = (int)Math.Round(startT / Simulation.Dt);
                    sm.Ego.Pos = new Vec2(-123 - frontToLine - 3.6, 0); sm.Ego.Heading = 0; sm.Ego.Speed = kmh / 3.6;
                    for (int k = 0; k < 160 && !sm.Done; k++) sm.Step(Bots.Speed(sm.Ego.Speed, kmh / 3.6));
                    return sm;
                };
                Func<Simulation, Fault> sf = sm => sm.Faults.Find(x => x.RuleId == "signal_w");
                var red = drive(1, 10, 30);
                Ok(sf(red).RuleId == "signal_w" && sf(red).Severity == Severity.Critical && sf(red).FactId == "rf.trafikregler.trafiksignal.rott-gult",
                   "signals: driving over the stop line on red is critical, citing VMF 3:6");
                Ok(sf(drive(15, 10, 40)).RuleId == null, "signals: on green there is nothing to judge");
                Ok(sf(drive(27.4, 15, 50)).RuleId == null, "signals: too close to stop when it turned yellow - going on is right");
                var late = drive(27.4, 40, 50);
                Ok(sf(late).RuleId == "signal_w" && sf(late).Severity == Severity.Major, "signals: far enough to stop when it turned yellow, but went on - a major fault");
                var e = new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = "must_stop_at_signal" };
                Ok(LessonText.Say(e, "sv") == "Stanna vid stopplinjen när det är rött, och vid gult om du hinner." && LessonText.Key(e) == "fault-must_stop_at_signal",
                   "signals: the instructor says what the light meant");
                string tj = File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json"));
                foreach (var mut in new[] {
                    new KeyValuePair<string, string>("\"yellow_s\": 3", "\"yellow_s\": 2"),
                    new KeyValuePair<string, string>("\"signal\": \"sig_w\"", "\"signal\": \"nope\""),
                    new KeyValuePair<string, string>("\"yellow_severity\": \"major\"", "\"yellow_severity\": \"huge\"") })
                {
                    bool threw = false;
                    try { TrackLoader.Parse(tj.Replace(mut.Key, mut.Value)); } catch (TrackFormatException) { threw = true; }
                    Ok(threw, "signals: loader rejects " + mut.Value);
                }
            }

            // ---- careful NPC drivers: keep distance, stop at red, wait for people on crossings
            {
                var cs = new Simulation(town, 1);
                int lead = Array.FindIndex(cs.Npcs, q => q.Id == "npc_lead"), bE = Array.FindIndex(cs.Npcs, q => q.Id == "npc_b_east");
                var bLane = town.Lanes["b_east_south"]; var xz = town.Zones["xw_b"]; var xwalk = town.Zones["xw_b_walk"];
                bool ranRed = false, enteredOnPerson = false, bPassed = false, leadWaited = false, leadGone = false, wasIn = false;
                double lastLeadFront = -1e9;
                while (cs.Time < 150)
                {
                    cs.Step(new VehicleInput(0, 1, 0));   // the learner stands still at the start
                    var L = cs.Npcs[lead];
                    if (L.Active)
                    {
                        double front = L.Pos.X + 3.6;
                        if (lastLeadFront < -123 && front >= -123 && L.Pos.Y > -1 && cs.Lights[0] != SignalLight.Green && cs.Lights[0] != SignalLight.Yellow) ranRed = true;
                        if (cs.Lights[0] == SignalLight.Red && L.Speed < 0.05 && front < -123 && front > -126) leadWaited = true;
                        lastLeadFront = front;
                    }
                    else if (cs.Time > 20) leadGone = true;
                    var B = cs.Npcs[bE];
                    if (B.Active)
                    {
                        Vec2 bf = bLane.PointAt(Math.Min(B.S + 3.6, bLane.Length));
                        bool inNow = xz.Contains(bf);
                        if (inNow && !wasIn)
                            for (int k = 0; k < cs.Pedestrians.Length; k++) if (cs.Pedestrians[k].Active && xwalk.Contains(cs.Pedestrians[k].Pos)) enteredOnPerson = true;
                        wasIn = inNow;
                        if (B.Pos.X > 140) bPassed = true;
                    }
                }
                Ok(leadWaited && !ranRed, "careful NPCs: the car ahead of the learner waits at the red light and never runs it");
                Ok(leadGone, "careful NPCs: and drives on when it turns green");
                Ok(!enteredOnPerson && bPassed, "careful NPCs: a car on the 40 stretch never drives onto the crossing while someone is on it, and does get past");
                bool threw = false;
                try { TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json")).Replace("\"drive\": \"careful\"", "\"drive\": \"reckless\"")); } catch (TrackFormatException) { threw = true; }
                Ok(threw, "careful NPCs: loader rejects an unknown driving style");
            }

            // ---- touch controls (Controls.cs): the maths behind the on-screen wheel, tilt and blinkers
            // ---- brake pedal (Kirill, 2026-12-15: "I get a hard-brake warning every lesson")
            {
                const double dt = 1.0 / 60;
                var bp = new BrakePedal(); double peak = 0;
                for (int k = 0; k < 600; k++) peak = Math.Max(peak, bp.Step(1, false, dt));
                Near(peak, BrakePedal.Comfort, 1e-9, "brake: a held button settles at the comfort level, never full");
                var bp2 = new BrakePedal(); for (int k = 0; k < 6; k++) bp2.Step(1, false, dt);
                Ok(bp2.Pressure > 0 && bp2.Pressure < BrakePedal.Comfort * 0.3, "brake: it is pressed in, not slammed");
                // the point of it: a full stop from 50 km/h with the button held is not a harsh brake, on the grippiest road allowed
                var bpParams = new VehicleParams(); var st = new VehicleState { Speed = 50 / 3.6 }; var bp3 = new BrakePedal(); double minA = 0;
                for (int k = 0; k < 1200 && st.Speed > 0; k++)
                {
                    double v0 = st.Speed; st = VehicleModel.Step(st, new VehicleInput(0, bp3.Step(1, false, dt), 0), 1.0, dt, bpParams);
                    minA = Math.Min(minA, (st.Speed - v0) / dt);
                }
                Ok(st.Speed == 0 && minA > -4.5, "brake: holding the button stops the car from 50 km/h without a harsh brake (min " + minA.ToString("F2", CultureInfo.InvariantCulture) + " m/s2)");
                // double tap and hold: emergency, full brake at once
                var bp4 = new BrakePedal(); for (int k = 0; k < 5; k++) bp4.Step(1, false, dt); for (int k = 0; k < 6; k++) bp4.Step(0, false, dt);
                bp4.Step(1, false, dt);
                Ok(bp4.Emergency && bp4.Pressure == 1, "brake: a double tap held down is a full emergency brake");
                var bp5 = new BrakePedal(); for (int k = 0; k < 5; k++) bp5.Step(1, false, dt); for (int k = 0; k < 40; k++) bp5.Step(0, false, dt);
                bp5.Step(1, false, dt);
                Ok(!bp5.Emergency && bp5.Pressure < BrakePedal.Comfort, "brake: a second press after a pause is normal braking again");
                var bp6 = new BrakePedal(); bp6.Step(0, true, dt);
                Ok(bp6.Pressure == 1, "brake: the emergency key brakes fully at once");
                var bp7 = new BrakePedal(); for (int k = 0; k < 120; k++) bp7.Step(0.2, false, dt);
                Near(bp7.Pressure, 0.2, 1e-9, "brake: a light analogue press passes through");
                var bp8 = new BrakePedal(); for (int k = 0; k < 120; k++) bp8.Step(1, false, dt); for (int k = 0; k < 12; k++) bp8.Step(0, false, dt);
                Ok(bp8.Pressure == 0, "brake: letting go releases the pedal within a fraction of a second");
                Ok(new BrakePedal().Step(double.NaN, false, dt) == 0, "brake: NaN input is no brake");
            }
            Near(InputShaping.WheelSteer(0), 0, 1e-12, "wheel: centred is straight");
            Near(InputShaping.WheelSteer(60), 0.5, 1e-12, "wheel: half way counter-clockwise is half left");
            Near(InputShaping.WheelSteer(-500), -1, 1e-12, "wheel: past full lock clamps to full right");
            Near(InputShaping.WheelSteer(double.NaN), 0, 0, "wheel: NaN steers straight");
            Near(InputShaping.TiltSteer(0.03), 0, 0, "tilt: inside the dead zone is straight");
            Near(InputShaping.TiltSteer(InputShaping.TiltDeadZoneG + 1e-9), 0, 1e-6, "tilt: starts from zero at the dead zone edge, no jump");
            Near(InputShaping.TiltSteer(0.9), -1, 1e-12, "tilt: right edge down steers full right");
            Near(InputShaping.TiltSteer(-0.9), 1, 1e-12, "tilt: left edge down steers full left");
            Ok(InputShaping.TiltSteer(0.2) < 0 && InputShaping.TiltSteer(0.2) > -1, "tilt: partial tilt is partial steer");
            Near(InputShaping.DeltaDeg(1, 0, 0, 1), 90, 1e-9, "wheel: a quarter turn counter-clockwise is +90");
            Near(InputShaping.DeltaDeg(-1, 0.01, -1, -0.01), 1.146, 0.01, "wheel: crossing the back of the circle stays small, no 360 jump");
            {
                double sum = 0;
                double px = 1, py = 0;
                for (int k = 1; k <= 8; k++)   // finger goes round 1.5 turns clockwise in 45° steps
                {
                    double a = -k * 67.5 * Math.PI / 180;
                    sum += InputShaping.DeltaDeg(px, py, Math.Cos(a), Math.Sin(a));
                    px = Math.Cos(a); py = Math.Sin(a);
                }
                Near(sum, -540, 1e-6, "wheel: summed deltas follow a thumb past 180 degrees");
            }
            {
                var b = new Blinker();
                b.Press(Indicator.Left);
                Ok(b.State == Indicator.Left, "blinker: left stalk switches left on");
                b.Observe(-0.8); b.Observe(0);
                Ok(b.State == Indicator.Left, "blinker: steering the other way does not cancel it");
                b.Observe(0.2); b.Observe(0.05);
                Ok(b.State == Indicator.Left, "blinker: a small wiggle does not cancel it");
                b.Observe(0.6); b.Observe(0.3);
                Ok(b.State == Indicator.Left, "blinker: still on mid-turn");
                b.Observe(0.05);
                Ok(b.State == Indicator.Off, "blinker: cancels when the wheel comes back after the turn");
                b.Press(Indicator.Right); b.Press(Indicator.Left);
                Ok(b.State == Indicator.Left, "blinker: the other stalk switches over");
                b.Observe(0.9);
                b.Press(Indicator.Left);
                Ok(b.State == Indicator.Off, "blinker: the same stalk again switches it off");
                b.Press(Indicator.Left); b.Observe(0.0);
                Ok(b.State == Indicator.Left, "blinker: pressing again starts unarmed, an earlier turn does not cancel it");
                b.Observe(double.NaN);
                Ok(b.State == Indicator.Left, "blinker: NaN input is ignored");
                b = new Blinker(); b.Press(Indicator.Right);
                b.Observe(-1, 0); b.Observe(0, -0.05); b.Observe(-1, -0.05); b.Observe(0, -0.1);
                Ok(b.State == Indicator.Right, "blinker: taps on the steering button to stay in the lane do not cancel it");
                b.Observe(1, 0.4); b.Observe(-1, 0); b.Observe(-1, -0.2);
                Ok(b.State == Indicator.Right, "blinker: on through the turn");
                b.Observe(0, -0.4, 0.4); b.Observe(-1, -0.5, 0.1); b.Observe(0, -0.8, 0.5);
                Ok(b.State == Indicator.Right, "blinker: letting go between two taps in the middle of the turn does not cancel it");
                b.Observe(0, -1.5, 0.3);
                Ok(b.State == Indicator.Off, "blinker: off when the car has turned and the wheel comes back, counted from where it pointed furthest away");
            }
            storgatan:
            // ---- Storgatan: a grid of two-way streets - lights, give way, a school street, oncoming and turning traffic
            if (!noTowns)
            {
                string sgPath = Path.Combine(root, "packages/sim-contracts/tracks/track.town.storgatan.001.json");
                string sgJson = File.ReadAllText(sgPath);
                var sg = TrackLoader.Parse(sgJson);
                Func<double, double, double, string> egoAt = (x, y, h) => sgJson.Replace("\"ego\": {\n    \"pos\": [\n      -395.0,\n      -2.25\n    ],\n    \"heading_deg\": 0,",
                    "\"ego\": {\n    \"pos\": [\n      " + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\n      " + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n    ],\n    \"heading_deg\": " + h.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",");
                Ok(egoAt(0, 0, 0) != sgJson, "storgatan: test setup can move the learner's start");
                Ok(sg.Carriageways.FindAll(c => !c.Line.IsRing).TrueForAll(c => c.Centre == CentreLine.Dashed && c.Width == 9) && sg.Carriageways.FindAll(c => c.Line.IsRing).Count == 2,
                   "storgatan: two-way streets 9 m wide, dashed down the middle, and two roundabouts (" + sg.Carriageways.Count + " pieces)");
                Ok(sg.Network.Junctions.Count == 18 && sg.Network.Junctions.FindAll(x => x.Kind == "roundabout").Count == 2 && sg.Network.Roads.Count >= 60, "storgatan: a bigger grid - 18 junctions, 2 of them roundabouts, " + sg.Network.Roads.Count + " road stretches");
                var thirty = new HashSet<string> { "speed_skolgatan", "speed_lindvagen", "speed_bjorkvagen" };
                bool forty = sg.Rules.TrueForAll(r => r.Type != "max_speed" || (thirty.Contains(r.Zone) ? r.Kmh == 30 : r.Kmh == 40));
                Ok(forty && sg.Rules.Exists(r => r.Type == "max_speed" && r.Kmh == 30), "storgatan: 40 km/h in town (signed, C31), 30 on the school street and the two residential streets");
                Ok(sg.Signs.Exists(x => x.Type == "c31" && x.RuleId == "speed_storgatan" && x.Kmh == 40) && sg.Signs.FindAll(x => x.Type == "b1").Count >= 20 && sg.Bumps.Count >= 4, "storgatan: a 40 sign where the lesson starts, B1 at every give-way approach (" + sg.Signs.FindAll(x => x.Type == "b1").Count + "), speed bumps (" + sg.Bumps.Count + ")");
                {
                    int rejected = 0;
                    var muts = new[] { new[] { "\"width\": 9.0", "\"width\": 3.0" }, new[] { "\"centre_line\": \"dashed\"", "\"centre_line\": \"wavy\"" },
                                       new[] { "\"carriageways\"", "\"carriageways_gone\"" }, new[] { "\"heading_tol_deg\": 45", "\"heading_tol_deg\": 120" } };
                    foreach (var mt in muts)
                    {
                        int at = sgJson.IndexOf(mt[0]);
                        try { TrackLoader.Parse(sgJson.Substring(0, at) + mt[1] + sgJson.Substring(at + mt[0].Length)); } catch (TrackFormatException) { rejected++; }
                    }
                    Ok(rejected == 4, "storgatan: the loader rejects a 3 m street, an unknown centre line, keep_right with no carriageway, a 120° heading window (" + rejected + "/4)");
                }
                bool clash = false; double allRed = 0;
                var sigE = sg.Signals.Find(x => x.Id == "sig_j1_e"); var sigN = sg.Signals.Find(x => x.Id == "sig_j1_n");
                for (double tt = 0; tt < 34; tt += 0.05)
                {
                    bool ew = sigE.At(tt) == SignalLight.Green || sigE.At(tt) == SignalLight.Yellow, ns = sigN.At(tt) == SignalLight.Green || sigN.At(tt) == SignalLight.Yellow;
                    if (ew && ns) clash = true; if (!ew && !ns) allRed += 0.05;
                }
                Ok(sg.Signals.Count == 4 && !clash && allRed >= 2.0, "storgatan: the lights never give crossing directions green together, with all-red between (" + allRed.ToString("0.0") + " s)");
                var stg = sg.Carriageways.Find(c => c.Id == "storgatan_2"); double lft; Vec2 tg;   // Storgatan between the two roundabouts
                Ok(stg.Offset(new Vec2(0, -2.25), out lft, out tg) && Math.Abs(lft + 2.25) < 1e-9 && !stg.Offset(new Vec2(0, 6), out lft, out tg), "keep_right: the eastbound lane is 2.25 m right of Storgatan's middle; the pavement is not on it");

                // Routes vary: many different walks through the grid, every junction used, ending all over town.
                var routes = new HashSet<string>(); var junctionsUsed = new HashSet<string>(); var ends = new HashSet<string>();
                var opts = new PlanOptions { MinJunctions = 3, Junctions = 5, AvoidEarlyDeadEnds = true };
                for (uint sd = 1; sd <= 200; sd++)
                {
                    var plan = RoutePlanner.Plan(sg, sd * 2654435761u, opts);   // spread seeds, as the game's random ones are
                    routes.Add(string.Join(">", plan.Steps.ConvertAll(x => x.TargetZone)));
                    foreach (var x in plan.Steps) if (x.TargetZone.Contains("_to_")) junctionsUsed.Add(x.TargetZone.Substring(0, x.TargetZone.IndexOf("_to_")));
                    ends.Add(plan.Steps[plan.Steps.Count - 1].TargetZone);
                }
                Ok(routes.Count >= 60 && junctionsUsed.Count >= 16 && ends.Count >= 20, "storgatan: lessons vary - " + routes.Count + " different routes in 200, " + junctionsUsed.Count + " of 18 junctions used, " + ends.Count + " different places to stop");

                // A polite driver passes every planned lesson; other road users never drive into each other.
                int sgDrives = 0, sgPasses = 0; var fails = new List<string>();
                double npcGap = double.MaxValue; string npcGapAt = "";
                for (uint sd = 1; sd <= 30; sd++)
                {
                    var plan = RoutePlanner.Plan(sg, sd, opts);
                    var s = new Simulation(sg, 1); var run = new LessonRun(plan, s); run.Observe();
                    var npath = Bots.NetworkPath(sg, plan);
                    Bots.Polite(s, npath, x =>
                    {
                        if (!run.Done) run.Observe();
                        if (x.Tick % 5 == 0) for (int a = 0; a < x.Npcs.Length; a++) for (int b = a + 1; b < x.Npcs.Length; b++)
                        {
                            if (!x.Npcs[a].Active || !x.Npcs[b].Active || x.NpcSpecOf(a).Lane == x.NpcSpecOf(b).Lane) continue;
                            double d = Vec2.Distance(x.Npcs[a].Pos, x.Npcs[b].Pos);
                            if (d < npcGap) { npcGap = d; npcGapAt = sg.Npcs[a].Id + "/" + sg.Npcs[b].Id + "@" + x.Time.ToString("0.0") + " seed " + sd; }
                        }
                    }, 30000, plan.Steps[plan.Steps.Count - 1].TargetZone, npath.LastLeg);
                    sgDrives++;
                    if (run.Passed && run.RouteLost == 0 && run.RulesLost == 0) sgPasses++;
                    else fails.Add(sd + ":" + string.Join(">", plan.Steps.ConvertAll(x => x.TargetZone)) + " score " + run.Score + " t=" + s.Time.ToString("0") + " at " + s.Ego.Pos.X.ToString("0.0") + "," + s.Ego.Pos.Y.ToString("0.0") + " v " + s.Ego.Speed.ToString("0.0") + " ["
                        + string.Join(",", run.Events.FindAll(e => e.Kind == LessonEventKind.RuleFault || e.Kind == LessonEventKind.StepMissed).ConvertAll(e => e.Kind + ":" + (e.RuleId ?? e.StepId))) + "]");
                }
                Ok(sgPasses == sgDrives, "storgatan: a polite driver passes every planned lesson (" + sgPasses + "/" + sgDrives + ") " + string.Join(" | ", fails));
                Ok(npcGap > Simulation.CollisionDist, "storgatan: no two other road users ever drive into each other (closest " + npcGap.ToString("0.0") + " m, " + npcGapAt + ")");
                Ok(LessonText.VoiceProblems(sg, RoutePlanner.Plan(sg, 1)).Count == 0, "storgatan: lessons only ask for lines with clips");

                // Free will (2026-12-22): a car that comes back may take another of its ways, differently per run.
                {
                    Func<uint, string> ways = seed =>
                    {
                        var s = new Simulation(sg, seed); s.StopAtEndZone = false; var used = new List<string>();
                        while (s.Time < 590) { s.Step(new VehicleInput(0, 1, 0)); for (int k = 0; k < s.Npcs.Length; k++) if (s.Npcs[k].Active && sg.Npcs[k].Alts.Count > 0) { string w = sg.Npcs[k].Id + ">" + s.NpcSpecOf(k).Lane; if (!used.Contains(w)) used.Add(w); } }
                        return string.Join(",", used);
                    };
                    string w1 = ways(3), w2 = ways(3), w3 = ways(4);
                    int other = 0; foreach (var w in w1.Split(',')) { var p = w.Split('>'); if (sg.Npcs.Find(q => q.Id == p[0]).Lane != p[1]) other++; }
                    Ok(other >= 10 && w1 == w2 && w1 != w3, "storgatan: returning cars choose other ways (" + other + " other ways taken in 10 min), the same seed replays them, another seed differs");
                }

                // keep_right: two trips into the oncoming lane are two faults; hugging the middle is fine.
                {
                    var s = new Simulation(sg, 1); s.StopAtEndZone = false;
                    Bots.Polite(s, new Bots.RoutePath().To(new Vec2(-395, -2.25), 30).To(new Vec2(-375, 2.25), 30).To(new Vec2(-350, 2.25), 30)
                        .To(new Vec2(-340, -2.25), 30).To(new Vec2(-330, -2.25), 30).To(new Vec2(-320, 2.25), 30).To(new Vec2(-295, 2.25), 30), null, 3000);
                    var kr = s.Faults.FindAll(f => f.RuleId == "keep_right");
                    Ok(kr.Count == 2 && kr[0].FactId == "rf.trafikregler.korfalt.hoger" && kr[0].Severity == Severity.Major, "keep_right: two trips into the oncoming lane are two major faults, citing the keep-right fact (" + kr.Count + ")");
                    var e = new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = "keep_right" };
                    Ok(LessonText.Say(e, "sv") == "Håll till höger. Du körde på fel sida av vägen." && LessonText.Key(e) == "fault-keep_right", "keep_right: the instructor says so, from clip fault-keep_right");
                    var h = new Simulation(sg, 1); h.StopAtEndZone = false;
                    Bots.Polite(h, new Bots.RoutePath().To(new Vec2(-395, -0.6), 30).To(new Vec2(-290, -0.6), 30), null, 3000);
                    Ok(!h.Faults.Exists(f => f.RuleId == "keep_right"), "keep_right: close to the middle but on the right side is fine");
                }

                // Straight on along Storgatan through J3 (where Storgatan has priority), at many moments: never a
                // give-way fault - the rules for the other approaches lie on the same ground but point other ways.
                {
                    var tr = TrackLoader.Parse(egoAt(110, -2.25, 0)); int faultRuns = 0; var seen = new HashSet<string>();
                    for (double hold = 0; hold <= 120; hold += 3)
                    {
                        var x = new Simulation(tr, 1); x.StopAtEndZone = false;
                        while (x.Ego.Pos.X < 200 && x.Time < hold + 30)
                        {
                            bool go = x.Time >= hold; var c = Bots.Speed(x.Ego.Speed, go ? 35 / 3.6 : 0);
                            x.Step(new VehicleInput(c.Throttle, go ? c.Brake : 1, 0));
                        }
                        var bad = x.Faults.FindAll(f => f.RuleId.StartsWith("yield_") && !f.RuleId.StartsWith("yield_ped"));
                        if (bad.Count > 0) { faultRuns++; foreach (var f in bad) seen.Add(f.RuleId); }
                    }
                    Ok(faultRuns == 0, "heading: driving straight on a priority road is never judged as turning or giving way (" + string.Join(",", seen) + ")");
                }

                // B1: straight out of Parkvägen across Storgatan without looking is a fault, at some moment.
                {
                    var tr = TrackLoader.Parse(egoAt(167.75, 60, 270)); int b1 = 0; string fact = null;
                    for (double hold = 0; hold <= 90; hold += 3)
                    {
                        var x = new Simulation(tr, 1); x.StopAtEndZone = false;
                        while (x.Ego.Pos.Y > -40 && x.Time < hold + 30)
                        {
                            bool go = x.Time >= hold; var c = Bots.Speed(x.Ego.Speed, go ? 30 / 3.6 : 0);
                            x.Step(new VehicleInput(c.Throttle, go ? c.Brake : 1, 0));
                        }
                        int fi = x.Faults.FindIndex(q => q.RuleId.StartsWith("yield_j3_270_"));
                        if (fi >= 0) { b1++; fact = x.Faults[fi].FactId; }
                    }
                    Ok(b1 > 0 && fact == "rf.trafikregler.vagmarken.b1-vajningsplikt", "B1: crossing Storgatan from Parkvägen in front of traffic is a fault citing B1 Väjningsplikt (" + b1 + " of 31 runs)");
                }

                // The learner waits at each B1 line in turn: traffic with right of way - including cars turning left
                // across - must not stand waiting for the learner, who is waiting for them (Kirill, 2026-12-11).
                {
                    double longest = 0; string who = ""; int approaches = 0;
                    foreach (var r in sg.Rules)
                    {
                        if (r.Zone == null || !r.Zone.StartsWith("giveway_") || !r.Id.EndsWith("_e") && !r.Id.EndsWith("_n")) continue;   // once per approach
                        string jid = r.Zone.Substring(8, r.Zone.LastIndexOf('_') - 8); double ang = r.HeadingDeg * Math.PI / 180;
                        Vec2 c = sg.Zones[jid + "_at"].Mid, d = new Vec2(Math.Cos(ang), Math.Sin(ang)), rt = new Vec2(d.Y, -d.X);
                        Vec2 at = c + d * (-(4.5 + 0.7) - 4.0) + rt * 2.25;
                        string js = egoAt(at.X, at.Y, r.HeadingDeg);
                        var tr = TrackLoader.Parse(js); var x = new Simulation(tr, 1); x.StopAtEndZone = false; approaches++;
                        var still = new double[x.Npcs.Length];
                        while (x.Time < 160)
                        {
                            x.Step(new VehicleInput(0, 1, 0));
                            for (int k = 0; k < x.Npcs.Length; k++)
                            {
                                var n = x.Npcs[k];
                                // Right of way here: on the crossing street, not on the learner's own.
                                Lane ln = tr.Lanes[x.NpcSpecOf(k).Lane]; Vec2 nd = ln.PointAt(n.S + 0.5) - ln.PointAt(n.S);
                                bool crossing = Math.Abs(nd.X * d.X + nd.Y * d.Y) < 0.3 * nd.Length;
                                bool near = n.Active && crossing && Vec2.Distance(n.Pos, c) < 16 && n.Speed < 0.1;
                                still[k] = near ? still[k] + Simulation.Dt : 0;
                                if (still[k] > longest) { longest = still[k]; who = tr.Npcs[k].Id + " at " + jid; }
                            }
                        }
                    }
                    Ok(approaches >= 10 && longest < 6, "give way: at every B1 line (" + approaches + "), traffic with right of way does not stand waiting for the learner waiting there (longest " + longest.ToString("0.0") + " s, " + who + ")");
                }

                // Left turn at the lights across an oncoming car: a fault (TrF 3 kap. 24 §).
                {
                    var s = new Simulation(TrackLoader.Parse(egoAt(-200, -2.25, 0)), 1); s.StopAtEndZone = false;
                    var go = new Bots.RoutePath().To(new Vec2(-200, -2.25), 40).To(new Vec2(-106, -2.25), 40);
                    var turn = new Bots.RoutePath().To(new Vec2(-108, -2.25), 20).To(new Vec2(-104.75, -2.25), 20).Arc(new Vec2(-104.75, 4.75), 7, -90, 0, 20).To(new Vec2(-97.75, 60), 25);
                    var f = new Bots.Follower(go.Points, 6); bool turned = false;
                    var sigEb = sg.Signals.Find(x => x.Id == "sig_j1_e"); int sigIdx = sg.Signals.IndexOf(sigEb);
                    while (s.Time < 590 && !turned)   // under the track's 600 s timeout, after which time stops
                    {
                        bool green = s.Lights[sigIdx] == SignalLight.Green && sigEb.At(s.Time + 5) == SignalLight.Green;
                        int onc = -1;
                        for (int k = 0; k < s.Npcs.Length; k++)
                        {
                            if (!s.Npcs[k].Active || s.Npcs[k].Speed < 8 || s.Npcs[k].Pos.X < -90 || s.Npcs[k].Pos.X > -55 || Math.Abs(s.Npcs[k].Pos.Y - 2.25) > 0.3) continue;
                            var ln = sg.Lanes[s.NpcSpecOf(k).Lane]; double sk = ln.ProjectS(s.Npcs[k].Pos);
                            // Heading west, towards the junction, and due where the learner will cross its lane (x = -98.2) in
                            // 2-4 s, the time it takes to pull away and get there, at speed (8 m/s+): a slow car would
                            // already be past, and no conflict (2026-12-22, once traffic timings started to vary).
                            double eta = (s.Npcs[k].Pos.X + 98.2) / s.Npcs[k].Speed;
                            if (ln.PointAt(sk + 1).X < s.Npcs[k].Pos.X && eta > 2.0 && eta < 4.0) onc = k;
                        }
                        bool leadThere = s.Npcs[0].Active && s.Npcs[0].Pos.Y > -12 && s.Npcs[0].Pos.X < -95 && s.Npcs[0].Pos.X > s.Ego.Pos.X;   // ahead of us, about to turn
                        if (leadThere) { var hc = Bots.Speed(s.Ego.Speed, s.Ego.Pos.X > -135 ? 0 : 8); s.Step(new VehicleInput(hc.Throttle, s.Ego.Pos.X > -135 ? 1 : hc.Brake, f.Steer(s))); continue; }
                        if (s.Ego.Pos.X > -114 && green && onc >= 0) turned = true;
                        // Slow to 3 m/s for the last 22 m: from 8 m/s it could not always stop short of a red line.
                        else { var c = Bots.Speed(s.Ego.Speed, s.Ego.Pos.X > -113 ? 0 : s.Ego.Pos.X > -135 ? 3 : 8); s.Step(new VehicleInput(c.Throttle, s.Ego.Pos.X > -112.5 ? 1 : c.Brake, f.Steer(s))); }
                    }
                    var ft = new Bots.Follower(turn.Points, 6);
                    for (int k = 0; turned && k < 400; k++) { var c = Bots.Speed(s.Ego.Speed, 20 / 3.6); s.Step(new VehicleInput(c.Throttle, c.Brake, ft.Steer(s))); }
                    Ok(turned && s.Faults.Exists(x => x.RuleId == "yield_left_j1_0" && x.FactId == "rf.trafikregler.svangning.forvissa"), "left turn: cutting across an oncoming car at the lights is a fault, citing TrF 3 kap. 24 § (" + string.Join(",", s.Faults.ConvertAll(x => x.RuleId + "@" + x.T.ToString("0.0"))) + " turned=" + turned + " t=" + s.Time.ToString("0.0") + ")");
                }
                {
                    // Westbound cars wait at their own stop line, never inside the crossroads at the other direction's.
                    var s = new Simulation(sg, 1); s.StopAtEndZone = false; bool stuckInside = false; int waitedAtOwn = 0;
                    while (s.Time < 150)
                    {
                        s.Step(new VehicleInput(0, 1, 0));
                        for (int k = 0; k < s.Npcs.Length; k++)
                        {
                            if (!s.Npcs[k].Active || s.Npcs[k].Speed >= 0.1 || Math.Abs(s.Npcs[k].Pos.Y - 2.25) > 0.3) continue;
                            if (s.Npcs[k].Pos.X < -95.5 && s.Npcs[k].Pos.X > -104) stuckInside = true;
                            if (s.Npcs[k].Pos.X > -95.5 && s.Npcs[k].Pos.X < -86) waitedAtOwn++;
                        }
                    }
                    Ok(!stuckInside && waitedAtOwn > 0, "signals: oncoming cars wait at their own line, not inside the crossroads");
                }

                // NPCs that turn: slow for the corner, blink on the right side, and a left turner waits for the learner.
                {
                    var turners = new List<int>();
                    for (int k = 0; k < sg.Npcs.Count; k++) if (sg.Lanes[sg.Npcs[k].Lane].Length > 0 && sg.Npcs[k].Lane.StartsWith("r_") && sgJson.Contains("\"id\": \"" + sg.Npcs[k].Lane + "\"") && sg.Lanes[sg.Npcs[k].Lane].PointAt(0).X != sg.Lanes[sg.Npcs[k].Lane].PointAt(sg.Lanes[sg.Npcs[k].Lane].Length).X && sg.Lanes[sg.Npcs[k].Lane].PointAt(0).Y != sg.Lanes[sg.Npcs[k].Lane].PointAt(sg.Lanes[sg.Npcs[k].Lane].Length).Y) turners.Add(k);
                    Ok(turners.Count >= 15, "npc turns: plenty of cars that turn somewhere (" + turners.Count + ")");
                    // Routes that never pass a roundabout (where indicators go both ways in turn): one side only.
                    var onlyRight = new HashSet<string> { "r_ky_so" }; var onlyLeft = new HashSet<string> { "r_ny_e", "r_so_e" };
                    var ts = new Simulation(sg, 1); ts.StopAtEndZone = false;
                    double fastestInCorner = 0; var blinked = new HashSet<string>(); bool wrongBlink = false;
                    while (ts.Time < 200)
                    {
                        ts.Step(new VehicleInput(0, 1, 0));
                        foreach (int k in turners)
                        {
                            var n = ts.Npcs[k]; if (!n.Active) continue;
                            var ln = sg.Lanes[ts.NpcSpecOf(k).Lane];
                            double ta0 = Math.Atan2((ln.PointAt(n.S + 1) - ln.PointAt(n.S)).Y, (ln.PointAt(n.S + 1) - ln.PointAt(n.S)).X);
                            double ta1 = Math.Atan2((ln.PointAt(n.S + 2) - ln.PointAt(n.S + 1)).Y, (ln.PointAt(n.S + 2) - ln.PointAt(n.S + 1)).X);
                            double dh = Math.Abs(ta1 - ta0); if (dh > Math.PI) dh = 2 * Math.PI - dh;
                            if (dh > 0.05 && n.S + 2 < ln.Length) fastestInCorner = Math.Max(fastestInCorner, n.Speed * 3.6);
                            if (n.Turn != Indicator.Off) blinked.Add(ts.NpcSpecOf(k).Lane);
                            string lane = ts.NpcSpecOf(k).Lane;
                            if ((n.Turn == Indicator.Left && onlyRight.Contains(lane)) || (n.Turn == Indicator.Right && onlyLeft.Contains(lane))) wrongBlink = true;
                        }
                    }
                    Ok(fastestInCorner > 5 && fastestInCorner < 22, "npc turns: careful cars take a corner at walking-to-cycling pace (" + fastestInCorner.ToString("0") + " km/h at most)");
                    Ok(!wrongBlink && blinked.Count >= 6, "npc turns: they blink, and on the side they turn to (" + blinked.Count + " routes blinked)");

                    // The learner drives straight through J3 at 35 km/h at many moments: a car turning left from the
                    // oncoming lane never cuts across close in front, and sometimes visibly waits.
                    var tr = TrackLoader.Parse(egoAt(0, -2.25, 0));
                    double closest = double.MaxValue; int waitedForLearner = 0, runs = 0;
                    for (double hold = 0; hold <= 150; hold += 1.5)
                    {
                        var x = new Simulation(tr, 1); x.StopAtEndZone = false; runs++; bool sawWait = false;
                        while (x.Ego.Pos.X < 200 && x.Time < hold + 45)
                        {
                            bool go = x.Time >= hold; var c = Bots.Speed(x.Ego.Speed, go ? 35 / 3.6 : 0);
                            x.Step(new VehicleInput(c.Throttle, go ? c.Brake : 1, 0));
                            if (!go) continue;
                            for (int k = 0; k < x.Npcs.Length; k++)
                            {
                                if (!x.Npcs[k].Active || x.NpcSpecOf(k).Lane != "r_st_j3") continue;
                                if (x.Npcs[k].Speed > 1.0 && x.Npcs[k].Pos.Y < 1.7 && x.Npcs[k].Pos.X > x.Ego.Pos.X + 3.6) closest = Math.Min(closest, Vec2.Distance(x.Npcs[k].Pos, x.Ego.Pos + new Vec2(1.35, 0)));
                                if (x.Npcs[k].Speed < 0.2 && x.Npcs[k].Pos.X > 166 && x.Npcs[k].Pos.X < 180 && x.Ego.Pos.X < 172 && x.Ego.Pos.X > 100) sawWait = true;
                            }
                        }
                        if (sawWait) waitedForLearner++;
                    }
                    Ok(closest > 6.0, "npc turns: a left-turning car never drives across close in front of a learner going straight on (closest while turning in front " + closest.ToString("0.0") + " m, " + runs + " runs)");
                    Ok(waitedForLearner > 0, "npc turns: and sometimes it visibly waits mid-junction for the learner (" + waitedForLearner + " runs)");
                }
            }
            if (onlyStorgatan) { Console.WriteLine(failed == 0 ? "✔ storgatan OK – " + n + " assertions" : "✖ storgatan: " + failed + " of " + n + " assertions failed"); Environment.Exit(failed == 0 ? 0 : 1); }

            // ---- Reverse gear (2026-12-11)
            {
                var rvp = new VehicleParams(); double dtv = Simulation.Dt;
                var st = new VehicleState { Pos = new Vec2(0, 0), Heading = 0 };
                for (int k = 0; k < 500; k++) st = VehicleModel.Step(st, new VehicleInput(1, 0, 0, true), 0.8, dtv, rvp);
                Ok(st.Speed < -4.0 && st.Speed >= -rvp.ReverseMaxSpeed - 0.05 && st.Pos.X < -20, "reverse: from standstill the car backs up, capped near 15 km/h (" + (st.Speed * 3.6).ToString("0.0") + " km/h, x " + st.Pos.X.ToString("0") + ")");
                var br = st;
                for (int k = 0; k < 200; k++) br = VehicleModel.Step(br, new VehicleInput(0, 1, 0, true), 0.8, dtv, rvp);
                Ok(br.Speed == 0, "reverse: braking while backing stops the car and does not send it forwards");
                var fw = new VehicleState { Pos = new Vec2(0, 0), Heading = 0, Speed = 10 };
                var fw1 = VehicleModel.Step(fw, new VehicleInput(1, 0, 0, true), 0.8, dtv, rvp);
                Ok(fw1.Speed < 10 && fw1.Speed > 9.9, "reverse: selecting R while rolling forwards does not pull backwards (the car only coasts)");
                for (int k = 0; k < 400; k++) fw1 = VehicleModel.Step(fw1, new VehicleInput(0, 1, 0, true), 0.8, dtv, rvp);
                var fw2 = fw1; for (int k = 0; k < 100; k++) fw2 = VehicleModel.Step(fw2, new VehicleInput(1, 0, 0, true), 0.8, dtv, rvp);
                Ok(fw1.Speed == 0 && fw2.Speed < -1, "reverse: once stopped, the same gear backs up");
                var dr = st; for (int k = 0; k < 50; k++) dr = VehicleModel.Step(dr, new VehicleInput(1, 0, 0, false), 0.8, dtv, rvp);
                Ok(dr.Speed < -3, "reverse: drive gear while still rolling backwards does not pull forwards either");
                var tl = new VehicleState { Pos = new Vec2(0, 0), Heading = 0 };
                for (int k = 0; k < 300; k++) tl = VehicleModel.Step(tl, new VehicleInput(1, 0, 1, true), 0.8, dtv, rvp);
                Ok(tl.Heading < -0.3, "reverse: wheel turned left while backing turns the car's nose to the right, as in a real car");
                // Forwards is bit-for-bit what it was: same inputs, same state, with or without the reverse code path.
                var ra1 = new VehicleState { Pos = new Vec2(0, 0) }; var ra2 = ra1;
                for (int k = 0; k < 600; k++)
                {
                    var inp = new VehicleInput(k % 90 < 50 ? 1 : 0, k % 90 >= 70 ? 0.6 : 0, Math.Sin(k * 0.03));
                    ra1 = VehicleModel.Step(ra1, inp, 0.8, dtv, rvp); ra2 = VehicleModel.Step(ra2, new VehicleInput(inp.Throttle, inp.Brake, inp.Steer, false), 0.8, dtv, rvp);
                }
                Ok(ra1.Pos.X == ra2.Pos.X && ra1.Speed == ra2.Speed && ra1.Speed >= 0, "reverse: driving forwards is unchanged and never goes below 0 km/h");
                // The input log records a gear change, so a replay reproduces a reversing manoeuvre.
                var trk = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json")));
                var rs = new Simulation(trk, 7);
                for (int k = 0; k < 300; k++) rs.Step(new VehicleInput(k < 100 ? 1 : 0, k >= 100 && k < 200 ? 1 : 0, 0));
                for (int k = 0; k < 200; k++) rs.Step(new VehicleInput(0.7, 0, 0.4, true));
                var rp = Replay.Run(trk, 7, rs.Recorder.Frames, rs.Tick);
                Ok(rp.StateHash == rs.StateHash && rs.Ego.Speed < -1, "reverse: a run with reversing replays to the same state");
            }

            Ok(Enum.IsDefined(typeof(ControlScheme), 0) && (int)ControlScheme.Tilt == 2, "controls: saved scheme numbers are stable (append only)");

            Obstacles(root);
            CrashTests(root);
            FeedbackTests(root);
            SummaryTests(root);
            HudSizeTests();
            InstructorBrakeTests(root);
            InstructorCarBrakeTests(root);
            EngineTests();
            CarSoundTests();
            GameFileTests(root);
            InstructorSteeringTests(root);
            if (!noTowns) { SignallingTests(root); RerouteTests(root); PracticeAreaTests(root); CourseTests(root); LivelyLessons(root); PeopleRoundTheBlocks(root, "helastan", 1500); PeopleRoundTheBlocks(root, "storgatan", 200); }
            ScenarioTests(root); if (!noTowns) { ImpairedDriveTests(root); DarkDrive(root); FogDrive(root); HiddenDrive(root); ChildrenDrive(root); BusTraffic(root); BusDrive(root); MixedDrive(root); ThemeLessons(root); }
            if (!noTowns) { HelaStan(root); Turning(root); }

            Console.WriteLine(failed == 0
                ? "✔ SimCore OK – " + n + " assertions (json, rng parity with JS, track loader, vehicle vs catalog stopping distances, rules, scoring, determinism, replay, lessons)"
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
