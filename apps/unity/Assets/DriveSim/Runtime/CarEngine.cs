// The one engine under the bonnet (SimCore Engine): the dashboard shows it (DriverCockpit) and the loudspeaker plays it
// (CarSound), so what is heard and what the rev counter says are always the same.
using System;
using DriveSim.Sim;

namespace DriveSim.Game
{
    public static class CarEngine
    {
        // As long as the game runs: started again for the next lesson it is still warm.
        public static readonly Engine Engine = new Engine();
        static double lastTime = -1;

        /// <summary>Brings the engine up to the time since the start button was pressed. Safe to call from several places in one
        /// frame. True when the revs did not run there but jumped: the engine is off, or nobody had asked for a while.</summary>
        public static bool Follow(TrackRunner runner)
        {
            var sim = runner.Sim; var ego = sim.Ego; double t = runner.EngineSeconds;
            if (t < 0) { Engine.Start(); lastTime = -1; return true; }          // off: nothing turns
            double gas = runner.Controls == null || sim.Braking != BrakeReason.None ? 0 : runner.Controls.Current.Throttle;
            bool reverse = runner.Controls != null && runner.Controls.Reverse;
            if (lastTime < 0 || t < lastTime) { lastTime = 0; Engine.Start(); }  // the start button is pressed
            bool jump = t - lastTime > 1.5;
            if (jump) Engine.Settle(ego.Speed, gas, reverse, t - lastTime); else Engine.Step(ego.Speed, gas, reverse, Math.Max(0, t - lastTime));
            lastTime = t;
            return jump;
        }
    }
}
