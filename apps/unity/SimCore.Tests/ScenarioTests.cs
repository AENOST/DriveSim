// Guided driving scenarios (Scenarios.cs, ADR-0016): the same fixture as packages/core/src/scenarios.js, the Unity
// copy of scenarios.json loads, and every ready scenario's track plans a lesson within its decision range.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void ScenarioTests(string root)
        {
            // ---- the shared fixture
            var fx = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/fixtures/scenario-status.json"))), "fixture");
            var byId = new Dictionary<string, Scenario>();
            foreach (var o in Json.Arr(Json.Get(fx, "scenarios", "fixture"), "scenarios"))
            {
                var d = Json.Obj(o, "scenario");
                var s = new Scenario { Id = Json.Str(d["id"], "id"), Area = Json.Str(d["area"], "area"), Ready = Json.Str(d["status"], "status") == "ready" };
                object after; if (d.TryGetValue("after", out after)) s.After = Json.Str(after, "after");
                byId[s.Id] = s;
            }
            int cases = 0; string wrong = "";
            foreach (var o in Json.Arr(Json.Get(fx, "cases", "fixture"), "cases"))
            {
                var c = Json.Obj(o, "case");
                object levels = c["levels"], progress = c["progress"];
                var passed = ScenarioRules.PassedLevels(levels == null ? null : Json.Write(levels));
                var prog = CourseProgress.Parse(progress == null ? null : Json.Write(progress));
                var got = ScenarioRules.Status(byId[Json.Str(c["scenario"], "scenario")], passed, prog).ToString().ToLowerInvariant();
                string expect = Json.Str(c["expect"], "expect");
                if (got != expect) wrong += " [" + Json.Str(c["name"], "name") + ": " + got + " != " + expect + "]";
                cases++;
            }
            Ok(wrong == "" && cases >= 15, "scenarios: all " + cases + " fixture cases match the JS rules" + wrong);

            // ---- CanStart is checked by the game itself
            var tr = byId["sc.trafikregler.korsningar"];
            Ok(!ScenarioRules.CanStart(tr, ScenarioRules.PassedLevels("{}")), "scenarios: a locked scenario cannot start");
            Ok(ScenarioRules.CanStart(tr, ScenarioRules.PassedLevels("{\"rm.trafikregler.exam\":{\"best\":85,\"passed\":true,\"attempts\":1}}")), "scenarios: an unlocked one can");
            Ok(!ScenarioRules.CanStart(byId["sc.miljo.sparsam-korning"], ScenarioRules.PassedLevels("{\"rm.miljo.exam\":{\"passed\":true}}")), "scenarios: a planned one never can");
            Ok(ScenarioRules.PassedLevels("not json").Count == 0 && ScenarioRules.PassedLevels("[1,2]").Count == 0, "scenarios: a broken levels record unlocks nothing");

            // ---- the game's copy loads, and every ready scenario's track plans a lesson in range
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            string copy = File.ReadAllText(Path.Combine(sa, "scenarios/scenarios.json"));
            Ok(copy == File.ReadAllText(Path.Combine(root, "packages/sim-contracts/scenarios/scenarios.json")), "scenarios: the Unity copy matches sim-contracts");
            var list = ScenarioList.Parse(copy);
            Ok(list.ForArea("trafikregler").Count == 2 && list.ForArea("trafiksakerhet").Count == 3 && list.ForArea("fordon").Count == 0, "scenarios: trafikregler has two, trafiksakerhet three, fordon none");
            string broken = ""; int ready = 0;
            foreach (var s in list.All)
            {
                if (!s.Ready) continue;
                ready++;
                try
                {
                    var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", s.TrackFile)));
                    if (t.Network == null) { broken += " " + s.Id + ":no network"; continue; }
                    for (uint sd = 1; sd <= 5; sd++)
                    {
                        var plan = RoutePlanner.Plan(t, sd, new PlanOptions { MinJunctions = s.MinDecisions, Junctions = s.MaxDecisions, AvoidEarlyDeadEnds = true });
                        int moves = plan.Steps.FindAll(x => x.Id != "finish").Count;
                        if (moves < 1 || moves > s.MaxDecisions) broken += " " + s.Id + ":seed" + sd + " has " + moves + " decisions";
                    }
                }
                catch (Exception e) { broken += " " + s.Id + ":" + e.Message; }
            }
            Ok(ready >= 1 && broken == "", "scenarios: every ready scenario's track loads and plans a lesson in range" + broken);

            bool threw = false;
            try { ScenarioList.Parse("{\"schema\":\"drivesim.scenarios/2\",\"scenarios\":[]}"); } catch (CourseFormatException) { threw = true; }
            Ok(threw, "scenarios: refuses a wrong schema");
        }
    }
}
